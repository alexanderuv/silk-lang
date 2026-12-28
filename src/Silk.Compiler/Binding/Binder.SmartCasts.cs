using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Smart casts (section 7.3): a value that cannot change is read as one of the type that tests have proved for it. What
/// is proved at a position is in its <see cref="BindingContext.SmartCasts"/>.
/// </summary>
internal sealed partial class Binder
{
    // What holds after each condition bound so far that tests such a value or is a literal. It is kept by the syntax, so that a test still counts
    // where another part of the condition has an error.
    private readonly Dictionary<SyntaxNode, ConditionOutcomes> _conditionOutcomes = [];

    // The arguments that each call bound so far proves something for, until it is recorded how the call ends.
    private readonly Dictionary<SyntaxNode, List<TestedArgument>> _testedArguments = [];

    // What the locals hold that the subjects of a 'when' are stored in, where that cannot change: a test of the one is a test of the other.
    private readonly Dictionary<VariableSymbol, StableValue> _subjectValues = [];

    // The reads bound so far of values whose types are not known, each with the declared type.
    private readonly List<BoundExpression> _unknownReads = [];

    // The calls and members bound so far that have an error and may be meant to test a value for null: those of a function or member that
    // does not exist, or that is static but used on a value, and 'x.Equals(null)' where 'x' may be null.
    private readonly HashSet<Expression> _mistakenNullTests = [];

    // The comparisons bound so far of a value that may be null, or whose type is not known because it may have been tested, and the members such as
    // 'x.HasValue' that are meant as one. A name in them that does not exist is not that of the tested value.
    private readonly HashSet<Expression> _testsOfKnownValues = [];

    // The errors about a use of something that does not exist, or that is static but used on a value.
    private static readonly FrozenSet<DiagnosticDescriptor> ErrorsOfMissing =
    [
        DiagnosticDescriptors.Binder.UndefinedFunction,
        DiagnosticDescriptors.Binder.UnknownMember,
        DiagnosticDescriptors.Binder.UnknownMemberOfHidingValue,
        DiagnosticDescriptors.Binder.MemberIsStatic,
        DiagnosticDescriptors.Binder.StaticMemberOfHidingValue,
    ];

    // The operand of the closest '!', or comparison with 'true' or 'false', that is being bound, if an odd number of them in a row,
    // without those that leave it as it is, such as '== true', negates it.
    private Expression? _negated;

    // The '||' whose right operand runs where another one, which is its left operand or a part of that, is false.
    private readonly Dictionary<BinaryExpression, BinaryExpression> _followingOrs = [];

    // How many types have been proved so far, which gives each its place among those of the value.
    private int _provedTypes = ProvedType.TestedOnOnePath;

    /// <summary>
    /// Gets the context of code that runs only where <paramref name="condition"/>, bound in <paramref name="context"/>, was
    /// <paramref name="outcome"/>.
    /// </summary>
    private BindingContext After(SyntaxNode condition, bool outcome, BindingContext context)
        => _conditionOutcomes.TryGetValue(condition is Expression expression ? WithoutParentheses(expression) : condition, out var outcomes)
            ? context with { SmartCasts = outcome ? outcomes.WhenTrue : outcomes.WhenFalse }
            : After(condition, context);

    /// <summary>
    /// Records that <paramref name="literal"/>, a <c>true</c> or <c>false</c> in <paramref name="context"/>, never has another value than
    /// <paramref name="value"/> (rule 6.7.1).
    /// </summary>
    private void RecordLiteral(LiteralExpression literal, bool value, BindingContext context)
    {
        var (always, never) = (context.SmartCasts, context.SmartCasts.WithLiteralsAgainst(context.SmartCasts.LiteralsAgainst + 1));
        _conditionOutcomes[literal] = value ? new(always, never) : new(never, always);
    }

    /// <summary>
    /// Records that <paramref name="negation"/>, the <c>!</c> of <paramref name="operand"/>, proves the opposite.
    /// </summary>
    private void RecordNegation(UnaryExpression negation, Expression operand)
    {
        if (_conditionOutcomes.TryGetValue(WithoutParentheses(operand), out var outcomes))
            _conditionOutcomes[negation] = new(outcomes.WhenFalse, outcomes.WhenTrue);
    }

    /// <summary>
    /// Binds the operands of <c>&amp;&amp;</c> or <c>||</c>. The right one runs only if the left one does not decide the result,
    /// and what the left one proves then holds in it. An operand with an error counts as one without where the other one may be null,
    /// if it has read values whose types are not known: they report nothing, so the error of the other one is the only one here. Outside a
    /// condition, where the left one is no <c>Bool</c>, an error that the right one has even if the left one is not null is reported instead of
    /// that of the operator.
    /// </summary>
    private (BoundExpression Left, BoundExpression Right) BindLogicalOperands(BinaryExpression syntax, BindingContext context, ExpressionUse use)
    {
        var isAnd = syntax.Operator.Kind == BinaryOperatorKind.And;
        if (!isAnd)
            RecordFollowingOr(syntax);

        var operandUse = use.IsCondition ? ExpressionUse.Condition
            : use.IsUnclear || IsLogical(syntax.Left) || IsLogical(syntax.Right) ? ExpressionUse.Unclear
            : isAnd ? ExpressionUse.Condition : ExpressionUse.Value;
        var readsBefore = _unknownReads.Count;
        var left = BindExpression(syntax.Left, context, operandUse);
        var isLeftTestForNull = IsTestForNull(syntax, left, isLeft: true);
        RecordRejectedCondition(syntax.Left, left, context, isLeftTestForNull);
        var afterLeft = After(syntax.Left, isAnd, context);
        var readsInLeft = _unknownReads.Count;
        (BoundExpression Value, bool MayHaveErrors)? ofPresent = left.Type is NullableTypeSymbol && left.Type != TypeSymbol.Null && _trialDepth == 0
            ? BindWherePresent(syntax.Right, syntax.Left, left, operandUse, context)
            : null;

        // Only where the type of the left one would not be known does the right one need to be bound as if that were not null.
        var isBoundWherePresent = !use.IsCondition && (isAnd || isLeftTestForNull) && ofPresent is { MayHaveErrors: true };
        var count = _diagnostics.Count;
        var right = BindExpression(syntax.Right, isBoundWherePresent ? WherePresent(syntax.Left, left, context) : afterLeft, operandUse);

        if (isBoundWherePresent && !isAnd)
            _diagnostics.Remove(_diagnostics.Skip(count).Where(diagnostic => IsWarningAboutLeft(diagnostic, syntax)).ToHashSet());
        var isRightRejected = !use.IsCondition && left.Type != TypeSymbol.Bool && left.Type != TypeSymbol.Error && _diagnostics.HasErrorsAfter(count);
        RecordRejectedCondition(syntax.Right, right, afterLeft, isTestForNull: IsTestForNull(syntax, right, isLeft: false));

        // One result needs both operands, and either of them is enough for the other.
        var both = After(syntax.Right, isAnd, afterLeft).SmartCasts;
        var either = Join(After(syntax.Left, !isAnd, context).SmartCasts, After(syntax.Right, !isAnd, afterLeft).SmartCasts);
        _conditionOutcomes[syntax] = isAnd ? new(both, either) : new(either, both);

        if (isRightRejected)
            return (left, new BoundErrorExpression(syntax.Right));

        return (right.Type is NullableTypeSymbol && left.Type == TypeSymbol.Error && readsInLeft > readsBefore ? WithoutError(syntax.Left, _unknownReads[readsInLeft - 1]) : left,
            left.Type is NullableTypeSymbol && right.Type == TypeSymbol.Error && _unknownReads.Count > readsInLeft
                ? ofPresent is var (value, _) && value.Type != TypeSymbol.Error ? value : WithoutError(syntax.Right, _unknownReads[^1])
                : right);

        // The type of anything but the value itself is not known either, but is meant to be a 'Bool'.
        static BoundExpression WithoutError(Expression operand, BoundExpression lastRead)
            => lastRead.Syntax == WithoutParentheses(operand) ? lastRead : new BoundLiteralExpression(operand, ConstantValue.Create(true));
    }

    /// <summary>
    /// Records for each operand of <paramref name="syntax"/>, a <c>||</c>, that is one too, the closest <c>||</c> whose right operand runs
    /// where it is false.
    /// </summary>
    private void RecordFollowingOr(BinaryExpression syntax)
    {
        if (WithoutParentheses(syntax.Left) is BinaryExpression { Operator.Kind: BinaryOperatorKind.Or } left)
            _followingOrs[left] = syntax;
        if (WithoutParentheses(syntax.Right) is BinaryExpression { Operator.Kind: BinaryOperatorKind.Or } right && _followingOrs.TryGetValue(syntax, out var following))
            _followingOrs[right] = following;
    }

    /// <summary>
    /// Gets whether <paramref name="operand"/>, the left or the right one of <paramref name="syntax"/>, may be null and is meant to be tested
    /// for that: the operand of a <c>||</c> that runs where the test is false uses the value.
    /// </summary>
    private bool IsTestForNull(BinaryExpression syntax, BoundExpression operand, bool isLeft)
    {
        if (syntax.Operator.Kind != BinaryOperatorKind.Or || !IsUsedAsNullTest(operand))
            return false;

        var value = WithoutParentheses(isLeft ? syntax.Left : syntax.Right);
        for (var next = isLeft ? syntax : _followingOrs.GetValueOrDefault(syntax); next is not null; next = _followingOrs.GetValueOrDefault(next))
        {
            if (Uses(next.Right, value))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether <paramref name="code"/> has an expression that is written like <paramref name="value"/>.
    /// </summary>
    private bool Uses(SyntaxNode code, Expression value)
    {
        Stack<SyntaxNode> rest = new([code]);
        while (rest.TryPop(out var part))
        {
            if (part is Expression expression && IsWrittenLike(expression, value))
                return true;

            foreach (var child in part.Children)
                rest.Push(child);
        }

        return false;
    }

    /// <summary>
    /// Gets whether two expressions are written alike. Parentheses, and spaces and a <c>self.</c> before a name, make no difference.
    /// </summary>
    private bool IsWrittenLike(Expression left, Expression right)
    {
        while (true)
        {
            (left, right) = (WithoutParentheses(left), WithoutParentheses(right));
            if (NameOf(left) is not { } name || NameOf(right) is not { } other)
                return left.GetType() == right.GetType() && left.Span.Length == right.Span.Length && _source.GetText(left.Span) == _source.GetText(right.Span);
            if (name != other)
                return false;
            if (OwnerOf(left) is not { } owner || OwnerOf(right) is not { } otherOwner)
                return OwnerOf(left) == OwnerOf(right);

            (left, right) = (owner, otherOwner);
        }

        static (string Name, bool IsSafe)? NameOf(Expression expression) => expression switch
        {
            IdentifierExpression identifier => (identifier.Name, false),
            MemberAccessExpression member => (member.Name, member.IsSafeNavigation),
            _ => null,
        };

        static Expression? OwnerOf(Expression expression)
            => expression is MemberAccessExpression { Target: var target } && WithoutParentheses(target) is not SelfExpression ? target : null;
    }

    /// <summary>
    /// Records what <paramref name="syntax"/>, an equality of <paramref name="left"/> and <paramref name="right"/>, proves: one of them
    /// is <c>null</c>, so that the result says whether the other one is, or never null, so that the other one is not either where they are
    /// equal. The operands have the errors after <paramref name="count"/> diagnostics.
    /// </summary>
    private void RecordComparison(BinaryExpression syntax, BoundExpression left, BoundExpression right, int count, BindingContext context)
    {
        // What a trial binding found may not hold in this one.
        _conditionOutcomes.Remove(syntax);
        _testsOfKnownValues.Remove(syntax);
        var isEqual = syntax.Operator.Kind is BinaryOperatorKind.Equals or BinaryOperatorKind.ReferenceEquals;
        var (first, second) = (EndsOf(syntax.Left, context), EndsOf(syntax.Right, After(syntax.Left, context)));
        if (left.Type != TypeSymbol.Null && right.Type != TypeSymbol.Null)
        {
            // Only values that are not null are equal to one that never is.
            var next = ExcludesNull(left) ? second.WhenPresent : second.End;
            var whenEqual = ExcludesNull(right) ? ThenOperand(first.WhenPresent, syntax.Right, next, context) : Then(first.End, next, context);
            var otherwise = EndOfParts(syntax, context);

            if (IsKnownToBeTested(syntax.Left, left) || IsKnownToBeTested(syntax.Right, right))
                _testsOfKnownValues.Add(syntax);

            // An operand with an error of its own may be meant to be null, as 'nil' is.
            if (right.Type == TypeSymbol.Error && left.Type is NullableTypeSymbol && _diagnostics.HasErrorsAfter(count, syntax.Right.Span))
                otherwise = WithUnknownType(syntax, syntax.Left, left, Unless(otherwise, ThenOperand(first.WhenPresent, syntax.Right, second.End, context)), context);
            else if (left.Type == TypeSymbol.Error && right.Type is NullableTypeSymbol && _diagnostics.HasErrorsAfter(count, syntax.Left.Span))
                otherwise = WithUnknownType(syntax, syntax.Right, right, Unless(otherwise, Then(first.End, second.WhenPresent, context)), context);
            RecordEquality(syntax, (syntax.Left, left), (syntax.Right, right), isEqual, whenEqual, otherwise, context);
            return;
        }

        var value = left.Type == TypeSymbol.Null ? right : left;
        var present = value.Type.NonNullable;
        var (isNull, isPresent) = value == left
            ? (ThenOperand(first.WhenNull, syntax.Right, second.End, context), ThenOperand(first.WhenPresent, syntax.Right, second.End, context))
            : (Then(first.End, second.WhenNull, context), Then(first.End, second.WhenPresent, context));
        RecordTest(
            syntax, value == left ? syntax.Left : syntax.Right, value, isEqual ? null : present, isEqual ? present : null,
            isEqual ? isNull : isPresent, isEqual ? isPresent : isNull, context);

        // What only holds if there is a value may hold too.
        static PathEnd Unless(PathEnd end, PathEnd present) => end with { SmartCasts = Uncertain(present.SmartCasts, end.SmartCasts) };
    }

    /// <summary>
    /// Records what <paramref name="syntax"/>, an equality or a value condition of a <c>when</c>, proves for its operands, neither of which
    /// is the literal <c>null</c>. Null equals only null, whatever <c>Equals</c> does (rule 5.5.4), so where they are equal, one that may be
    /// null is not if the type of the other one has no <c>?</c> (rule 7.12.1). They end in <paramref name="whenEqual"/> there, and in
    /// <paramref name="otherwise"/> where they are not. The subject of a <c>when</c> is on the left, without a syntax. The condition is true
    /// where the operands are equal if it <paramref name="isEqual"/>.
    /// </summary>
    private void RecordEquality(
        SyntaxNode syntax, (Expression? Syntax, BoundExpression Value) left, (Expression Syntax, BoundExpression Value) right, bool isEqual,
        PathEnd whenEqual, PathEnd otherwise, BindingContext context)
    {
        var (ifTrue, ifFalse) = isEqual ? (whenEqual, otherwise) : (otherwise, whenEqual);
        var testsLeft = left.Value.Type is NullableTypeSymbol;
        if (testsLeft == right.Value.Type is NullableTypeSymbol)
        {
            RecordOutcomes(syntax, ifTrue, ifFalse);
            return;
        }

        // An operand with an error may have been meant to be never null.
        var ((tested, value), other) = testsLeft ? (left, right.Value) : ((right.Syntax, right.Value), left.Value);
        var present = other.Type == TypeSymbol.Error ? TypeSymbol.Error : value.Type.NonNullable;
        RecordTest(
            syntax, tested, value, isEqual ? present : null, isEqual ? null : present, ifTrue, ifFalse, context, runsAfterRead: testsLeft ? right.Syntax : null);
    }

    /// <summary>
    /// Gets how <paramref name="end"/>, one of <paramref name="syntax"/> in <paramref name="context"/>, is if that is meant to test
    /// <paramref name="value"/>, which <paramref name="tested"/> is bound to and which may be null, but has an error, which has been
    /// reported: the type of the value is then not known, so that its uses report nothing more.
    /// </summary>
    private PathEnd WithUnknownType(SyntaxNode syntax, Expression? tested, BoundExpression value, PathEnd end, BindingContext context)
        => FindTested(syntax, tested, value, After(end, context)) is { } found ? end with { SmartCasts = Proved(found, TypeSymbol.Error, isTested: false) } : end;

    /// <summary>
    /// Gets whether <paramref name="value"/> is a literal or of a value type without <c>?</c>, which not even .NET code can make null, so
    /// that the arguments of a safe call that equals it have run (rule 6.7.1). One with an error may have been meant to be either.
    /// </summary>
    private static bool ExcludesNull(BoundExpression value)
        => value is BoundLiteralExpression || value.Type == TypeSymbol.Error || value.Type is { IsValueType: true } and not NullableTypeSymbol;

    /// <summary>
    /// Records what holds after the condition <paramref name="syntax"/>, unless that does not depend on its result.
    /// </summary>
    private void RecordOutcomes(SyntaxNode syntax, PathEnd whenTrue, PathEnd whenFalse)
    {
        if (whenTrue.SmartCasts != whenFalse.SmartCasts)
            _conditionOutcomes[syntax] = new(whenTrue.SmartCasts, whenFalse.SmartCasts);
        else
            _conditionOutcomes.Remove(syntax);
    }

    /// <summary>
    /// Records what <paramref name="syntax"/>, a test of <paramref name="value"/> with <c>is</c>, or <c>!is</c> if it
    /// <paramref name="isNegated"/>, for <paramref name="type"/>, which <paramref name="typeSyntax"/> names, proves. A test for
    /// a type that is not known, or that the value never has, has been reported. The type of the value is then not known
    /// either, so that its uses report nothing more.
    /// </summary>
    private void RecordTypeTest(SyntaxNode syntax, BoundExpression value, bool isNegated, TypeSyntax typeSyntax, TypeSymbol type, BindingContext context)
    {
        // Null is of every nullable type, so a value that is not of one is not null.
        var takesNull = TakesNull(typeSyntax);
        var otherwise = takesNull ? value.Type.NonNullable : null;
        var tested = (syntax as IsExpression)?.Expression;
        var ends = EndsOfTested(syntax, tested, value, context);
        var (hasType, hasNot) = takesNull ? (ends.End, ends.WhenPresent) : (ends.WhenPresent, ends.End);
        RecordTest(
            syntax, tested, value, isNegated ? otherwise : type, isNegated ? type : otherwise,
            isNegated ? hasNot : hasType, isNegated ? hasType : hasNot, context, named: type);
    }

    /// <summary>
    /// Gets whether a test for <paramref name="type"/> or a cast to it takes null.
    /// </summary>
    internal static bool TakesNull(TypeSyntax type) => WithoutParentheses(type) is NullableTypeSyntax;

    /// <summary>
    /// Records what holds after the condition <paramref name="syntax"/>, bound to <paramref name="value"/> in <paramref name="context"/>, if
    /// that may be null, which has been reported: null is meant to be ruled out first, so only what holds for other values counts.
    /// The condition is meant to be true for these, or for null if it <paramref name="isTestForNull"/>.
    /// </summary>
    private void RecordRejectedCondition(Expression syntax, BoundExpression value, BindingContext context, bool isTestForNull = false)
    {
        syntax = WithoutParentheses(syntax);
        if (IsBrokenOff(syntax))
        {
            var end = EndOf(syntax, context);
            _conditionOutcomes.Remove(syntax);
            RecordEnd(syntax, MayLeave(syntax, end with { SmartCasts = WithUnknownTest(end.SmartCasts, syntax) }, context), context);
            return;
        }

        // The operands of a logical operator have recorded this themselves.
        if (value.Type == TypeSymbol.Error && !IsLogical(syntax) && RecordUnknownOutcomes(syntax, syntax, context))
            return;

        var ends = EndsOf(syntax, context);
        var present = ends.WhenPresent.SmartCasts;
        var tested = present;
        if (value.Type is NullableTypeSymbol)
            tested = WithUnknownType(syntax, syntax, value, ends.WhenPresent, context).SmartCasts;
        else if (value.Type != TypeSymbol.Error || _conditionOutcomes.ContainsKey(syntax))
            return;

        if (ends.Differ || tested != present)
            _conditionOutcomes[syntax] = isTestForNull ? new(present, tested) : new(tested, present);
    }

    /// <summary>
    /// Gets whether the parser did not understand <paramref name="condition"/>, or the end of it is missing, so that the <c>{</c> after it
    /// begins a lambda.
    /// </summary>
    private static bool IsBrokenOff(Expression condition) => condition switch
    {
        ErrorExpression or LambdaExpression => true,
        BinaryExpression { Right: var right } => IsBrokenOff(right),
        UnaryExpression { Operand: var operand } => IsBrokenOff(operand),
        _ => false,
    };

    /// <summary>
    /// Records that what <paramref name="condition"/> in <paramref name="context"/> proves is not known if <paramref name="tested"/>, the
    /// condition itself or the subject of its <c>when</c>, has an error that hides what is tested.
    /// </summary>
    /// <returns>Whether that is so.</returns>
    private bool RecordUnknownOutcomes(SyntaxNode condition, Expression tested, BindingContext context)
    {
        var (whenTrue, whenFalse) = (After(condition, true, context).SmartCasts, After(condition, false, context).SmartCasts);
        var outcomes = new ConditionOutcomes(AfterUnknownTest(tested, whenTrue, context), AfterUnknownTest(tested, whenFalse, context));
        if (outcomes == new ConditionOutcomes(whenTrue, whenFalse))
            return false;

        _conditionOutcomes[condition] = outcomes;
        return true;
    }

    /// <summary>
    /// Gets what is proved after <paramref name="test"/>, code with an error bound in <paramref name="context"/> that is meant to test a value for null
    /// and otherwise proves <paramref name="smartCasts"/>. The types of the values that it is known to test are then not known, and if a name in it
    /// that does not exist may be that of the value, those of all values that may be null are not.
    /// </summary>
    private SmartCasts AfterUnknownTest(Expression test, SmartCasts smartCasts, BindingContext context)
    {
        test = WithoutParentheses(test);
        if (FindMistakenlyTested(test, context) is { Count: > 0 } values)
        {
            return values.Aggregate(new PathEnd(smartCasts, PathEndKind.Continues),
                (end, tested) => WithUnknownType(test, tested.Syntax, tested.Value, end, context)).SmartCasts;
        }

        return MayTestMissingName(test, context) ? WithUnknownTest(smartCasts, test) : smartCasts;
    }

    private static SmartCasts WithUnknownTest(SmartCasts smartCasts, SyntaxNode test) => smartCasts.WithUnknownTests(smartCasts.UnknownTests.Add(test));

    /// <summary>
    /// Gets whether the name of a value in <paramref name="test"/>, bound in <paramref name="context"/>, does not exist, so that it may be
    /// the tested one. It is not if the test compares it with a value that may be null, or passes one to a method of it. Of a call, only
    /// what it is on and the arguments can be tested, whatever the name of the function is.
    /// </summary>
    private bool MayTestMissingName(Expression test, BindingContext context)
    {
        if (!_diagnostics.HasErrorsAfter(0, test.Span))
            return false;

        HashSet<TextSpan> names = [];
        Stack<SyntaxNode> rest = new([test]);
        while (rest.TryPop(out var part))
        {
            switch (part)
            {
                case Expression known when _testsOfKnownValues.Contains(known):
                    continue;
                // The arguments of a function that does not exist are not bound.
                case CallExpression call when _mistakenNullTests.Contains(call) && call.Arguments.Any(argument => IsMissing(argument.Expression)):
                    return true;
                case CallExpression { Callee: IdentifierExpression or MemberExpression } call:
                    foreach (var argument in call.Arguments)
                        rest.Push(argument);
                    if (call.Callee is MemberAccessExpression { Target: var receiver } && !NamesPassedIn(call.Arguments, context).Any())
                        rest.Push(receiver);
                    continue;
                case IdentifierExpression identifier:
                    names.Add(identifier.Identifier.Span);
                    break;
                case MemberExpression member:
                    names.Add(member.MemberName.Span);
                    break;
            }

            foreach (var child in part.Children)
                rest.Push(child);
        }

        return _diagnostics.Any(diagnostic => names.Contains(diagnostic.Span)
            && (diagnostic.Descriptor == DiagnosticDescriptors.Binder.UndefinedIdentifier || ErrorsOfMissing.Contains(diagnostic.Descriptor)));

        bool IsMissing(Expression argument) => WithoutParentheses(argument) switch
        {
            IdentifierExpression name => IsUndefined(name, context),
            MemberAccessExpression member => BindNameQuietly(member, context).Type == TypeSymbol.Error,
            _ => false,
        };
    }

    /// <summary>
    /// Finds the values that may be null and are passed to one of the <see cref="_mistakenNullTests"/>, or that it is used on, if that is
    /// <paramref name="condition"/>, bound in <paramref name="context"/>, or an operand of a <c>??</c> or an equality in it. What the test
    /// is meant to prove is not known, unless it is recorded.
    /// </summary>
    private List<(Expression Syntax, BoundExpression Value)> FindMistakenlyTested(Expression condition, BindingContext context)
    {
        List<(Expression, BoundExpression)> values = [];
        Stack<Expression> rest = new([condition]);
        while (rest.TryPop(out var part))
        {
            part = WithoutParentheses(part);
            switch (part)
            {
                case CallExpression or MemberAccessExpression when _mistakenNullTests.Contains(part) && !(part == condition && _conditionOutcomes.ContainsKey(part)):
                    var call = part as CallExpression;
                    foreach (var argument in call?.Arguments ?? [])
                        Add(argument.Expression);
                    if ((call?.Callee ?? part) is MemberAccessExpression { Target: var target })
                        Add(target);
                    break;
                case BinaryExpression { Operator.Kind: var kind } binary when kind == BinaryOperatorKind.NullCoalescing || IsEquality(kind):
                    rest.Push(binary.Left);
                    rest.Push(binary.Right);
                    break;
            }
        }

        return values;

        // The arguments of a call of something that does not exist are not bound, and nothing is reported about them.
        void Add(Expression syntax)
        {
            if (WithoutParentheses(syntax) is not (IdentifierExpression or MemberAccessExpression))
                return;

            // The call has an error of its own, so it is not silent because of what it reads.
            var value = BindNameQuietly(syntax, context);
            if (value.Type is NullableTypeSymbol)
                values.Add((syntax, value));
        }
    }

    /// <summary>
    /// Binds <paramref name="syntax"/>, a name or a member, only to know its type, and reports nothing.
    /// </summary>
    private BoundExpression BindNameQuietly(Expression syntax, BindingContext context)
    {
        BoundExpression? value = null;
        _ = WithoutReports(() => (value = BindExpression(syntax, context)).Type != TypeSymbol.Error);
        return value!;
    }

    /// <summary>
    /// Gets whether <paramref name="binds"/>, which binds code that is also bound elsewhere, returns <see langword="true"/> and has no
    /// error. Nothing is reported.
    /// </summary>
    private bool WithoutReports(Func<bool> binds)
    {
        var (diagnostics, reads) = (_diagnostics, _unknownReads.Count);
        (_diagnostics, _trialDepth) = (new DiagnosticBag(), _trialDepth + 1);
        var result = binds() && !_diagnostics.HasErrors;
        (_diagnostics, _trialDepth) = (diagnostics, _trialDepth - 1);
        _unknownReads.RemoveRange(reads, _unknownReads.Count - reads);
        return result;
    }

    /// <summary>
    /// Gets whether an error after the first <paramref name="count"/> diagnostics says that what <paramref name="use"/>, a call or a
    /// member, names does not exist, or that it is static but used on a value.
    /// </summary>
    private bool IsReportedAsMissing(Expression use, int count)
    {
        var name = (use is CallExpression { Callee: var callee } ? callee : use) switch
        {
            IdentifierExpression identifier => identifier.Identifier.Span,
            MemberExpression member => member.MemberName.Span,
            _ => default,
        };
        return _diagnostics.Skip(count).Any(diagnostic => diagnostic.Span == name && ErrorsOfMissing.Contains(diagnostic.Descriptor));
    }

    /// <summary>
    /// Records that <paramref name="syntax"/>, an <c>x.HasValue</c> or <c>x.Equals(null)</c> of <paramref name="receiver"/>, to which
    /// <paramref name="tested"/> is bound in <paramref name="context"/>, proves what <c>x != null</c> does, or <c>x == null</c> if it
    /// <paramref name="isTestForNull"/>. It is meant as that, and a note at its error, the first after <paramref name="count"/> diagnostics, says so.
    /// </summary>
    private void RecordMistakenTest(int count, Expression syntax, Expression tested, BoundExpression receiver, bool isTestForNull, BindingContext context)
    {
        foreach (var note in NotesOnNullTest(tested, isTestForNull != (syntax == _negated)))
            _diagnostics.AddNoteToErrorAfter(count, note);

        _testsOfKnownValues.Add(syntax);
        var ends = EndsOf(tested, context);
        var present = receiver.Type.NonNullable;
        if (isTestForNull)
            RecordTest(syntax, tested, receiver, whenTrue: null, whenFalse: present, ends.WhenNull, ends.WhenPresent, context);
        else
            RecordTest(syntax, tested, receiver, whenTrue: present, whenFalse: null, ends.WhenPresent, ends.WhenNull, context);
        ForgetUnusedTest(syntax, context);
    }

    /// <summary>
    /// Records that <paramref name="syntax"/>, a test of <paramref name="value"/>, which <paramref name="tested"/> is bound to
    /// unless it is the subject of a <c>when</c>, proves one type for the value if it is true and another if it is false, or
    /// nothing where the type is <see langword="null"/>. Only a value that cannot change keeps what is proved for it (rules 7.12
    /// to 7.15). For any other, the test is kept as an <see cref="UnusedTest"/>. The operands have run, and what they prove
    /// holds as well: that of <paramref name="endIfTrue"/> or <paramref name="endIfFalse"/>. The type that the test is for is
    /// <paramref name="named"/>, if it is one with <c>is</c>. If <paramref name="runsAfterRead"/>, code that runs after the value is
    /// read, changes it, the test says nothing about the value that it has then.
    /// </summary>
    private void RecordTest(
        SyntaxNode syntax, Expression? tested, BoundExpression value, TypeSymbol? whenTrue, TypeSymbol? whenFalse,
        PathEnd endIfTrue, PathEnd endIfFalse, BindingContext context, TypeSymbol? named = null, Expression? runsAfterRead = null)
    {
        if (Find(endIfTrue) is not { } ifTrue || Find(endIfFalse) is not { } ifFalse)
        {
            RecordOutcomes(syntax, endIfTrue, endIfFalse);
            return;
        }

        _conditionOutcomes[syntax] = new(Proved(ifTrue, whenTrue, isTested: whenTrue == named), Proved(ifFalse, whenFalse, isTested: whenFalse == named));

        TestedValue? Find(PathEnd end)
            => FindTested(syntax, tested, value, After(end, context)) is not { } found ? null
                : named == TypeSymbol.Error || IsChanged(found) ? found with { Unused = null }
                : found;

        bool IsChanged(TestedValue found)
            => runsAfterRead is not null && found.Unused is var (changeable, _) && changeable.HasPart(FindChangesIn(runsAfterRead, onlyUnbound: false).ContainsKey);
    }

    /// <summary>
    /// Records that <paramref name="syntax"/>, an <c>x!!</c> or <c>x as T</c>, proves <paramref name="type"/> for
    /// <paramref name="value"/>, which <paramref name="asserted"/> is bound to, once it completes (rule 7.12.1).
    /// </summary>
    private void RecordAssertion(Expression syntax, Expression asserted, BoundExpression value, TypeSymbol type, BindingContext context)
    {
        var end = EndOfParts(syntax, context);
        RecordTest(syntax, asserted, value, type, type, end, end, context);
    }

    /// <summary>
    /// Gets how <paramref name="syntax"/>, a call bound in <paramref name="context"/>, ends where it has run, after its parts, which end
    /// in <paramref name="end"/>, and records what it proves for its arguments if it is a condition (rule 10.1.1).
    /// </summary>
    private PathEnd EndOfCall(SyntaxNode syntax, PathEnd end, BindingContext context)
    {
        if (!_testedArguments.Remove(syntax, out var arguments) || !ProvesArguments(syntax, context))
            return end;

        var always = AfterResults(end, CallResults.Any);

        // The result of a safe call is no condition, because it may be null.
        if (PartsOfSafeCall(syntax) is null)
            _conditionOutcomes[syntax] = new(AfterResults(always, CallResults.True).SmartCasts, AfterResults(always, CallResults.False).SmartCasts);
        return always;

        PathEnd AfterResults(PathEnd before, CallResults results)
            => arguments.Where(argument => argument.NotNullAfter == results).Aggregate(before, (known, argument) =>
            {
                known = AfterPresent(syntax, argument.Syntax, known, context);
                return FindTested(syntax, argument.Syntax, argument.Value, context with { SmartCasts = known.SmartCasts }) is { } tested
                    ? known with { SmartCasts = Proved(tested, argument.Value.Type.NonNullable, isTested: false) }
                    : known;
            });
    }

    /// <summary>
    /// Gets how <paramref name="syntax"/>, a call or a condition of a <c>when</c> bound in <paramref name="context"/>, ends where
    /// <paramref name="operand"/>, an argument of the call or the value of the condition, was not null, so that the arguments of a safe
    /// call in it have run (rule 6.7.1). Whatever the operand is, it ends in <paramref name="end"/>.
    /// </summary>
    private PathEnd AfterPresent(SyntaxNode syntax, Expression operand, PathEnd end, BindingContext context)
    {
        var ends = EndsOf(operand, context);
        if (!ends.Differ)
            return end;

        // Later arguments of a call may have changed what it tests.
        var present = WithoutTestsOfChangedIn(syntax, ends.WhenPresent.SmartCasts, onlyUnbound: false);
        return new(Both(end.SmartCasts, present, ends.End.SmartCasts), Last(end.Kind, ends.WhenPresent.Kind));
    }

    /// <summary>
    /// Gets whether <paramref name="call"/> in <paramref name="context"/> proves what its function says about the arguments. While an
    /// overload is chosen, it is not known which type has the <c>.Create</c> of an argument <c>.Create(s)</c>, nor what that proves.
    /// If it proved something afterwards, an error that only the choice found would not be reported (#791).
    /// </summary>
    private static bool ProvesArguments(SyntaxNode call, BindingContext context)
        => !(call is CallExpression { Callee: ImplicitMemberExpression } && context.IsInArgument);

    /// <summary>
    /// Gets the <see cref="BoundCallExpression.ProvedParameters"/> of <paramref name="call"/>, whose arguments have just been bound in
    /// <paramref name="context"/>, for the flow analysis.
    /// </summary>
    private Dictionary<int, CallResults>? FindProvedParameters(SyntaxNode call, BindingContext context)
        => ProvesArguments(call, context) && _testedArguments.TryGetValue(call, out var arguments)
            ? arguments.ToDictionary(static argument => argument.Parameter, static argument => argument.NotNullAfter) : null;

    /// <summary>
    /// Gets whether <paramref name="value"/> is <c>null</c>, cast or not. That a method says that it is not null tells nothing about other code.
    /// </summary>
    private static bool IsNullLiteral(Expression value) => WithoutParentheses(value) switch
    {
        LiteralExpression { Kind: LiteralKind.Null } => true,
        AsExpression { Expression: var cast } => IsNullLiteral(cast),
        _ => false,
    };

    /// <summary>
    /// Finds what is known at <paramref name="context"/> about <paramref name="value"/>, which <paramref name="tested"/> is bound
    /// to unless it is the subject of a <c>when</c>, and which <paramref name="syntax"/> tests, or returns <see langword="null"/> if
    /// a test of it says nothing.
    /// </summary>
    private TestedValue? FindTested(SyntaxNode syntax, Expression? tested, BoundExpression value, BindingContext context)
    {
        // The subject of a 'when' is both: its local cannot change, and what the local was read from may.
        var stable = FindTestedValue(tested, value, context);
        var declared = FindConvertedAccess(value) is { } access ? MadeNullable(WithoutSmartCast(access).Type) : WithoutSmartCast(value).Type;
        var unused = !IsNotNullAssertion(tested) && value.Type != TypeSymbol.Error
            && FindChangeableValue(value, context) is var (changeable, reason) && reason is not null
                ? (changeable, new UnusedTest(default, syntax, WithoutParentheses(tested ?? (Expression)value.Syntax!), reason, context.CanDeclareLocal))
                : ((ChangeableValue, UnusedTest)?)null;
        if (stable is null && unused is null)
            return null;

        ImmutableArray<ProvedType> types = stable is not null && context.SmartCasts.TypesOf(stable) is { IsEmpty: false } proved ? proved : [new(declared, ProvedType.Declared)];
        return new(context.SmartCasts, stable, types, value.Type.NonNullable, unused);
    }

    private static bool IsNotNullAssertion(Expression? tested) => tested is not null && WithoutParentheses(tested) is UnaryExpression { Kind: UnaryOperatorKind.NotNull };

    /// <summary>
    /// Gets what is proved after a test that proves <paramref name="type"/> for <paramref name="value"/>, or nothing if it is
    /// <see langword="null"/>. If the type <paramref name="isTested"/>, it is then the one tested last, also if it was proved before. An
    /// assertion adds a type, but takes no use of the value from those that it had. A struct that is not nullable converts to all
    /// of its types by being boxed, so nothing is proved for it.
    /// </summary>
    private SmartCasts Proved(TestedValue value, TypeSymbol? type, bool isTested)
    {
        var types = value.Types;
        if (type is null || Contains(types, TypeSymbol.Error) || type != TypeSymbol.Error && types[0].Type is { IsValueType: true } and not NullableTypeSymbol)
            return value.Before;

        var smartCasts = value.Value is { } stable ? WithProof(stable) : value.Before;
        if (value.Unused is not var (changeable, test) || type == TypeSymbol.Error)
            return smartCasts;

        // Where earlier tests give the value the type, the test proves only that there is a value.
        var ofTest = !isTested && type == value.Type ? types[0].Type.NonNullable : type;
        return smartCasts.With(changeable, types[0].Type, test with { Proved = new(ofTest, isTested ? ++_provedTypes : -++_provedTypes) });

        SmartCasts WithProof(StableValue stable)
        {
            var known = types.FirstOrDefault(proved => proved.Type == type);
            if (known.Type is null)
                return value.Before.With(stable, types.Add(new(type, isTested ? ++_provedTypes : -++_provedTypes)));

            return isTested && known.Order < types.Max(static proved => proved.Order)
                ? value.Before.With(stable, types.Replace(known, known with { Order = ++_provedTypes }))
                : value.Before;
        }
    }

    private static bool Contains(ImmutableArray<ProvedType> types, TypeSymbol type) => types.Any(proved => proved.Type == type);

    /// <summary>
    /// Finds the value that a test of <paramref name="value"/>, which <paramref name="tested"/> is bound to, says something about, or
    /// returns <see langword="null"/> if it is none that keeps what is proved for it. A test of <c>x!!</c> is none of <c>x</c> (rule 7.12.1).
    /// </summary>
    private StableValue? FindTestedValue(Expression? tested, BoundExpression value, BindingContext context)
        => IsNotNullAssertion(tested) ? null : FindStableValue(WithoutSmartCast(value), context);

    /// <summary>
    /// Finds the value that <paramref name="read"/> reads, or returns <see langword="null"/> if another read may give another
    /// one (rule 7.12).
    /// </summary>
    private StableValue? FindStableValue(BoundExpression read, BindingContext context) => read switch
    {
        BoundVariableExpression { Variable: { IsMutable: false } variable } => _subjectValues.GetValueOrDefault(variable) ?? new(variable),
        BoundParameterExpression { Parameter: { ReferenceKind: ReferenceKind.None } parameter } => new(parameter),
        // Nothing can replace a struct before the property that an initializer is for has its value.
        BoundSelfExpression => context is { EnclosingType: StructSymbol } and ({ Function.IsMutating: true } or { IsConstruction: true, InitializerOf: null }) ? null : StableValue.Self,
        BoundCallExpression { Function: AccessorSymbol { Property: var property }, Receiver: var owner } => FindStableProperty(property, owner, context),
        BoundFieldExpression { Field: BackingFieldSymbol { Property: var property }, Receiver: var owner } => FindStableProperty(property, owner, context),
        _ => null,
    };

    /// <summary>
    /// Finds what <see cref="FindStableValue"/> does for <paramref name="property"/> of <paramref name="owner"/>: only a stored
    /// <c>let</c> that nothing else computes is always the same, unless the struct that it belongs to can be replaced
    /// (see <see cref="FindReplaceableStruct"/>). One of another assembly is no <see cref="PropertySymbol"/>.
    /// </summary>
    private StableValue? FindStableProperty(PropertySymbol property, BoundExpression? owner, BindingContext context)
        => !IsStable(property) ? null
            : owner is null ? new(property)
            : FindReplaceableStruct(property, owner) is not null ? null
            : FindStableValue(WithoutAssertion(owner), context) is { } stable ? new(property, stable)
            : null;

    /// <summary>
    /// Finds the struct that <paramref name="property"/> belongs to if <paramref name="owner"/> is an object that holds it, a value of
    /// a reference type that a test narrows to the struct, and a member can replace it there (rule 7.12). Otherwise, returns
    /// <see langword="null"/>: nothing replaces a struct in a variable or property that cannot change.
    /// </summary>
    private static StructSymbol? FindReplaceableStruct(ValueSymbol property, BoundExpression owner)
        => property is PropertySymbol { DeclaringType: StructSymbol type } && !WithoutAssertion(owner).Type.IsValueType && type.CanBeReplacedInObject ? type : null;

    /// <summary>
    /// Gets the read that <paramref name="value"/> is, or that it is a smart cast, an <c>!!</c> or an <c>as</c> of: these give the same object.
    /// </summary>
    private static BoundExpression WithoutAssertion(BoundExpression value) => value switch
    {
        BoundNotNullExpression { Operand: var operand } => WithoutAssertion(operand),
        BoundCastExpression { Kind: CastKind.Known or CastKind.Checked or CastKind.InPlace, Operand: var operand } => WithoutAssertion(operand),
        // These are the copy that an 'as' makes of a struct, and a value that is made nullable for an '!!'.
        BoundBlockExpression { Syntax: AsExpression, Statements: [], Value: { } copy } => WithoutAssertion(copy),
        BoundConversionExpression { Operand: var operand, Type: var type } when operand.Type.NonNullable == type.NonNullable => WithoutAssertion(operand),
        // What a member runs on that a smart-cast value of a struct has as the object (see 'OnObject').
        BoundConversionExpression { Syntax: not AsExpression, Operand: { Type.IsValueType: true } operand, Type.IsValueType: false } => WithoutAssertion(operand),
        _ => value,
    };

    /// <summary>
    /// Gets whether <paramref name="property"/> always has the same value in one object or struct.
    /// </summary>
    private static bool IsStable(PropertySymbol property)
        => property is { IsMutable: false, HasBackingField: true, HasCustomAccessor: false, IsOverride: false, CanBeOverridden: false, DeclaringType: not InterfaceSymbol };

    /// <summary>
    /// Gets whether a value that has all of <paramref name="types"/> has <paramref name="type"/> too. One of a type that is not
    /// known may have any.
    /// </summary>
    private bool Proves(ImmutableArray<ProvedType> types, TypeSymbol type)
        => Contains(types, type)
            || Contains(types, TypeSymbol.Error)
            || type != TypeSymbol.Error
                && (type is NullableTypeSymbol || types.Any(static known => known.Type is not NullableTypeSymbol))
                && types.Any(known => DerivesFrom(known.Type, type));

    /// <summary>
    /// Gets whether every value of <paramref name="type"/> has <paramref name="supertype"/>, whether they may be null or not.
    /// </summary>
    private bool DerivesFrom(TypeSymbol type, TypeSymbol supertype)
        => _core.IsSubtype(type.NonNullable, supertype.NonNullable) || MayDeriveFrom(type.NonNullable, supertype.NonNullable);

    /// <summary>
    /// Gets what is proved where the code that proved <paramref name="left"/> or the code that proved <paramref name="right"/>
    /// ran: the types that a test on one path names, or that the value has if it is not null, as far as both prove them (rule 7.12.1).
    /// If the type is not known on one of the paths, it is not known after them, unless nothing is proved for the value on the other.
    /// A test for a type on one of the paths does not make it the one tested last. A path that a literal rules out never arrives. Any value may
    /// have been tested only if that is so on both paths.
    /// </summary>
    private SmartCasts Join(SmartCasts left, SmartCasts right)
    {
        if (left == right)
            return left;
        if (left.LiteralsAgainst != right.LiteralsAgainst)
            return left.LiteralsAgainst < right.LiteralsAgainst ? left : right;

        var joined = left.WithUnknown(right.UnknownNames)
            .WithUnknownTests(left.UnknownTests.IsEmpty || right.UnknownTests.IsEmpty ? SmartCasts.None.UnknownTests : left.UnknownTests.Union(right.UnknownTests));
        foreach (var value in left.UnknownTests.IsEmpty ? left.Values : left.Values.Union(right.Values))
        {
            var (types, others) = (TypesOn(left, value, right), TypesOn(right, value, left));
            if (types.IsEmpty || types == others)
                continue;

            joined = joined.With(value, Join(types, others));
        }

        return joined.WithUnusedTests(JoinTests(left.UnusedTests, right.UnusedTests));

        static ImmutableArray<ProvedType> TypesOn(SmartCasts path, StableValue value, SmartCasts other)
        {
            var types = path.TypesOf(value);
            if (!MayBeTested(value, path) || MayBeTested(value, other))
                return types;

            // Only the other path has a test that is known. Where nothing is proved, the type that the value is declared with is not recorded either.
            var known = types.IsEmpty ? [other.TypesOf(value)[0]] : types;
            return known.All(static proved => proved.Type is NullableTypeSymbol) ? known.Add(new(TypeSymbol.Error, ProvedType.Declared)) : types;
        }
    }

    /// <summary>
    /// Gets which of <paramref name="types"/> and <paramref name="others"/>, those that a value has on two paths, it has where they meet.
    /// </summary>
    private ImmutableArray<ProvedType> Join(ImmutableArray<ProvedType> types, ImmutableArray<ProvedType> others)
    {
        var present = types[0].Type.NonNullable;
        return
        [
            .. types.Concat(others).Select(static proved => proved.Type).Append(present)
                .Distinct()
                .Where(type => type == TypeSymbol.Error || Proves(types, type) && Proves(others, type))
                .Select(type => new ProvedType(type, type == present && !Contains(types, type) ? ProvedType.Declared : OrderAfter(type, types, others))),
        ];

        // The '?' makes no difference: a path that proves 'T' has tested for 'T?' as well.
        static int OrderAfter(TypeSymbol type, ImmutableArray<ProvedType> types, ImmutableArray<ProvedType> others)
            => (OrderIn(types, type), OrderIn(others, type)) switch
            {
                (int first, int second) => Math.Min(first, second),
                var (first, second) => Math.Min((first ?? second)!.Value, ProvedType.TestedOnOnePath),
            };

        static int? OrderIn(ImmutableArray<ProvedType> types, TypeSymbol type)
            => types.Where(proved => proved.Type.NonNullable == type.NonNullable).Max(static proved => (int?)proved.Order);
    }

    /// <summary>
    /// Gets what is proved after two parts that both ran, each after what proved <paramref name="before"/>: everything that
    /// either of them proves.
    /// </summary>
    private static SmartCasts Both(SmartCasts left, SmartCasts right, SmartCasts before)
        => left == before ? right
            : right == before ? left
            : right.Values.Aggregate(left.WithUnknown(right.UnknownNames).WithUnknownTests(left.UnknownTests.Union(right.UnknownTests)), (both, value) => both.With(value, [.. left.TypesOf(value).Concat(right.TypesOf(value))
                .GroupBy(static proved => proved.Type, static (_, same) => same.MaxBy(static proved => proved.Order))]))
                .WithUnusedTests(TestsAfterBoth(left.UnusedTests, right.UnusedTests, before.UnusedTests))
                .WithLiteralsAgainst(Math.Max(left.LiteralsAgainst, right.LiteralsAgainst));

    /// <summary>
    /// Returns <paramref name="read"/> as a value of the type that is proved for what it reads, if that cannot change.
    /// </summary>
    private BoundExpression SmartCast(SyntaxNode syntax, BoundExpression read, BindingContext context)
    {
        if (context.SmartCasts == SmartCasts.None || FindStableValue(read, context) is not { } value)
            return read;

        var types = SmartCastTypes(value, read.Type, context);
        if (types[0] != TypeSymbol.Error || read.Type == TypeSymbol.Error)
            return AsOneOf(types, syntax, read, isAssumedPresent: read.Type is NullableTypeSymbol && types[0] is not NullableTypeSymbol
                && context.SmartCasts.TypesOf(value).All(static proved => proved.Type is NullableTypeSymbol));

        _unknownReads.Add(read);
        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Gets whether one of the <see cref="SmartCasts.UnknownTests"/> among <paramref name="smartCasts"/> may have tested <paramref name="value"/>.
    /// None has tested a variable that is declared after it.
    /// </summary>
    private static bool MayBeTested(StableValue value, SmartCasts smartCasts)
    {
        if (smartCasts.UnknownTests.IsEmpty)
            return false;

        while (value.Owner is { } owner)
            value = owner;
        return value.Symbol is not VariableSymbol { Position: var position } || smartCasts.UnknownTests.Any(test => test.Span.Start > position);
    }

    private static bool IsAssumedPresent(BoundExpression value) => value is BoundCastExpression { IsAssumedPresent: true };

    /// <summary>
    /// Gets whether <paramref name="value"/> may give one that <see cref="IsAssumedPresent"/>, so that it is not known whether it may be null.
    /// </summary>
    private bool MayGiveAssumedPresent(BoundExpression value) => ResultsOf(value).Any(IsAssumedPresent);

    /// <summary>
    /// Gets whether <paramref name="value"/>, which <paramref name="tested"/> is bound to, is one that a test of it is known to be about: it may
    /// be null, or its type is not certain because an earlier test had an error.
    /// </summary>
    private bool IsKnownToBeTested(Expression tested, BoundExpression value)
        => value.Type is NullableTypeSymbol || IsAssumedPresent(value) || _unknownReads.Exists(read => read.Syntax == WithoutParentheses(tested));

    /// <summary>
    /// Removes the warnings after <paramref name="count"/> diagnostics that say that a value in <paramref name="context"/> is never null, if
    /// one of the <see cref="SmartCasts.UnknownTests"/> leads there: that is not certain.
    /// </summary>
    private void ForgetNullWarnings(int count, BindingContext context)
    {
        if (!context.SmartCasts.UnknownTests.IsEmpty)
        {
            _diagnostics.Remove(_diagnostics.Skip(count).Where(static warning => warning.Descriptor == DiagnosticDescriptors.Binder.UnneededNullOperator
                || warning.Descriptor == DiagnosticDescriptors.Binder.NullComparisonAlwaysSame).ToHashSet());
        }
    }

    /// <summary>
    /// Returns <paramref name="read"/> as a value that has all of <paramref name="types"/>, which have no <c>?</c> only because of an unknown
    /// test if it <paramref name="isAssumedPresent"/>.
    /// </summary>
    private static BoundExpression AsOneOf(ImmutableArray<TypeSymbol> types, SyntaxNode syntax, BoundExpression read, bool isAssumedPresent = false)
        => types is [var only] && only == read.Type ? read
            : new BoundCastExpression(syntax, read, types[0]) { OtherTypes = [.. types.Skip(1).Select(static type => type.NonNullable)], IsAssumedPresent = isAssumedPresent };

    /// <summary>
    /// Gets the type that a use of <paramref name="value"/> gives it: the first of its <see cref="SmartCastTypes"/>.
    /// </summary>
    private TypeSymbol SmartCastType(StableValue value, TypeSymbol declared, BindingContext context) => SmartCastTypes(value, declared, context)[0];

    /// <summary>
    /// Gets the types that <paramref name="value"/>, declared with <paramref name="declared"/>, has at <paramref name="context"/>,
    /// in their <see cref="ProvedType.Order"/>, but first the first one that no other derives from (rule 7.12.2). They have no
    /// <c>?</c> if one of them has none, or if one of the <see cref="SmartCasts.UnknownTests"/> may have tested the value: nothing is then
    /// reported about null. The only one is the error type if code with an error has tested the value itself.
    /// </summary>
    private ImmutableArray<TypeSymbol> SmartCastTypes(StableValue value, TypeSymbol declared, BindingContext context)
    {
        var proved = context.SmartCasts.TypesOf(value);
        if (value.Symbol is { Name: var name } && context.SmartCasts.UnknownNames.Contains(name) || Contains(proved, TypeSymbol.Error))
            return [TypeSymbol.Error];

        var types = TypesInOrder(declared, proved);
        return MayBeTested(value, context.SmartCasts) ? [.. types.Select(static type => type.NonNullable)] : types;
    }

    /// <summary>
    /// Gets <see cref="SmartCastTypes"/> for a value for which <paramref name="proved"/> are recorded, none of which is the error type.
    /// </summary>
    private ImmutableArray<TypeSymbol> TypesInOrder(TypeSymbol declared, ImmutableArray<ProvedType> proved)
    {
        // What may still be a null of a value type can only be tested for that.
        var mayBeNull = proved.All(static known => known.Type is NullableTypeSymbol);
        if (proved.IsEmpty || declared.IsValueType && mayBeNull)
            return [declared];

        // Of several tested on one path only, the last one comes first too.
        List<TypeSymbol> types = [.. proved.Reverse().OrderByDescending(static known => known.Order).Select(static known => known.Type.NonNullable).Distinct()];

        // Nothing derives from a value type.
        var main = declared.IsValueType ? declared.NonNullable : types.Find(type => !types.Exists(other => DerivesFrom(other, type) && !DerivesFrom(type, other)));
        if (main is not null)
        {
            types.Remove(main);
            types.Insert(0, main);
        }

        return mayBeNull ? [.. types.Select(MadeNullable)] : [.. types];
    }

    /// <summary>
    /// Gets the read itself, with its declared type, that <paramref name="value"/> is a smart cast of, or
    /// <paramref name="value"/> if it is none.
    /// </summary>
    private static BoundExpression WithoutSmartCast(BoundExpression value) => value is BoundCastExpression { Kind: CastKind.Known } cast ? cast.Operand : value;

    /// <summary>
    /// Gets <paramref name="value"/>, and if it is a smart cast, or an <c>!!</c> of one, also the value that is cast as one of each
    /// other type that it has. It has the members of all of them (rule 7.12.2), and one that its class has only for an
    /// interface (rule 4.10.6) can be used only through that.
    /// </summary>
    private static IEnumerable<BoundExpression> AsEachType(BoundExpression value) => value switch
    {
        BoundCastExpression { Kind: CastKind.Known, OtherTypes.IsEmpty: false } cast => cast.OtherTypes.Select(type => CastTo(cast, type)).Prepend(value),
        BoundNotNullExpression { Operand: BoundCastExpression { Kind: CastKind.Known, OtherTypes.IsEmpty: false } cast } check
            => cast.OtherTypes.Select(type => (BoundExpression)new BoundNotNullExpression(check.Syntax, CastTo(cast, type))).Prepend(value),
        _ => [value],
    };

    /// <summary>
    /// Gets those of <see cref="AsEachType"/> whose type the one of <paramref name="value"/> does not derive from, and that itself.
    /// </summary>
    private IEnumerable<BoundExpression> AsEachUnrelatedType(BoundExpression value)
        => AsEachType(value).Where(typed => typed == value || !DerivesFrom(value.Type, typed.Type));

    /// <summary>
    /// Gets <paramref name="value"/> as one of the first type it has that converts to <paramref name="target"/>, or itself if there is none.
    /// </summary>
    private BoundExpression AsConvertible(BoundExpression value, TypeSymbol target)
        => value is BoundCastExpression or BoundNotNullExpression
            ? AsEachType(value).FirstOrDefault(typed => IsImplicitConversion(typed.Type, target)) ?? value
            : value;

    /// <summary>
    /// Gets what <paramref name="cast"/>, a smart cast, reads as one of <paramref name="type"/>, another type that it has.
    /// </summary>
    private static BoundExpression CastTo(BoundCastExpression cast, TypeSymbol type)
    {
        var target = cast.Type is NullableTypeSymbol ? MadeNullable(type) : type;
        return cast.Operand.Type.IsValueType ? new BoundConversionExpression(cast, target)
            : new BoundCastExpression(cast.Syntax, cast.Operand, target) { OtherTypes = cast.OtherTypes.Replace(type, cast.Type.NonNullable) };
    }

    /// <summary>
    /// Returns <paramref name="copy"/>, a local with the value of <paramref name="value"/>, with the other types that this has.
    /// </summary>
    private static BoundExpression WithTypesOf(BoundExpression value, BoundExpression copy)
        => AsEachType(value).Skip(1).Select(static typed => typed.Type.NonNullable).ToImmutableArray() is { IsEmpty: false } types
            ? new BoundCastExpression(copy.Syntax!, copy, copy.Type) { OtherTypes = types }
            : copy;

    /// <summary>
    /// Returns <paramref name="value"/> as one of the first type it has with a member <paramref name="name"/> that the use can
    /// mean: a method if it <paramref name="isCall"/>, and otherwise a property or field. If there is none, any member of the name counts.
    /// </summary>
    private BoundExpression WithMember(BoundExpression value, string name, Scope scope, bool isCall = false)
    {
        if (value is not (BoundCastExpression or BoundNotNullExpression))
            return value;

        BoundExpression? withOther = null;
        foreach (var typed in AsEachType(value))
        {
            var type = NamedTypeOf(typed.Type.NonNullable);
            var hasMember = HasMemberOfObject(type, name, scope);

            // One that the type may have from a supertype that is not known has been reported.
            if (hasMember ? HasMethodOfObject(type, name, scope) == isCall : MayUseUnknownMember(type, name, isStatic: false, scope))
                return typed;
            if (hasMember)
                withOther ??= typed;
        }

        return withOther ?? value;
    }

    /// <summary>
    /// A value where it is tested.
    /// </summary>
    /// <param name="Before">What is proved before the test.</param>
    /// <param name="Value">The value, or <see langword="null"/> if it may change.</param>
    /// <param name="Types">Its declared type, and those that are proved for it.</param>
    /// <param name="Type">The type that it is used as where it is tested, without the <c>?</c>.</param>
    /// <param name="Unused">The value and the test of it if it may change.</param>
    private readonly record struct TestedValue(
        SmartCasts Before, StableValue? Value, ImmutableArray<ProvedType> Types, TypeSymbol Type, (ChangeableValue Value, UnusedTest Test)? Unused);

    /// <summary>
    /// An argument of a .NET method that says after which results it is not null.
    /// </summary>
    /// <param name="Syntax">The argument, without its <c>&amp;</c>.</param>
    /// <param name="Value">The value or variable, before it is converted to the type of the parameter.</param>
    /// <param name="Parameter">The index of the parameter that it fills.</param>
    /// <param name="NotNullAfter">The <see cref="ParameterSymbol.NotNullAfter"/> of the parameter.</param>
    private readonly record struct TestedArgument(Expression Syntax, BoundExpression Value, int Parameter, CallResults NotNullAfter);

    /// <summary>
    /// What is proved after a condition.
    /// </summary>
    /// <param name="WhenTrue">What is proved where it was true.</param>
    /// <param name="WhenFalse">What is proved where it was false.</param>
    private readonly record struct ConditionOutcomes(SmartCasts WhenTrue, SmartCasts WhenFalse);
}
