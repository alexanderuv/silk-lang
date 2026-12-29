using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Conditionals and loops.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds the condition of <c>if</c>, <c>while</c>, <c>do-while</c> or <c>when</c>,
    /// which must be a <c>Bool</c>: nothing converts to <c>Bool</c> implicitly.
    /// </summary>
    private BoundExpression BindCondition(Expression syntax, BindingContext context)
    {
        var condition = BindExpression(syntax, context, ExpressionUse.Condition);
        RecordRejectedCondition(syntax, condition, context);
        return BindConversion(condition, TypeSymbol.Bool, () =>
        {
            var (needed, actual) = TypeNames.Of(TypeSymbol.Bool, condition.Type);
            var count = _diagnostics.Count;
            _diagnostics.Report(DiagnosticDescriptors.Binder.ConditionMustBeBool, syntax.Span,
                [.. NotesOnNull(condition, actual, TypeSymbol.Bool), .. NotesOnNullTest(condition)], needed, actual);
            MarkCausedByNull(count, condition, TypeSymbol.Bool);
        });
    }

    /// <summary>
    /// Binds an <c>if</c>. Where its value is discarded, <c>else</c> is optional and the
    /// branches need no value. Where it is used, its type is the unification of its
    /// branches (<see cref="UnifyBranches"/>); without <c>else</c> it has no value, which
    /// is only allowed when the then branch has none either.
    /// </summary>
    private FlexibleValue BindIf(IfExpression syntax, BindingContext context, ExpressionUse use)
    {
        var condition = BindCondition(syntax.Condition, context);
        var thenContext = After(syntax.Condition, true, context);
        var then = BindBranch(syntax.ThenBranch, thenContext, use);

        // The nested if of an `else if` is the branch itself, not a block holding it.
        var elseContext = After(syntax.Condition, false, context);
        FlexibleValue? @else = syntax.ElseBranch switch
        {
            null => null,
            IfExpression elseIf => BindElseIf(elseIf, elseContext, use),
            var branch => BindBranch(branch, elseContext, use),
        };
        RecordConditional(syntax, context, EndOf(syntax.Condition, context).Kind, EndsOfBranch(syntax.ThenBranch, then, thenContext),
            syntax.ElseBranch is { } end ? EndsOfBranch(end, @else!, elseContext) : EndsOfMissing(elseContext, isNeeded: use.IsValueUsed && then.Type.HasValue));

        if (!use.IsValueUsed)
            return new FlexibleIf(syntax, condition, then, @else, TypeSymbol.Unit);

        if (@else is null)
        {
            if (!then.Type.HasValue)
                return new FlexibleIf(syntax, condition, then, null, TypeSymbol.Unit);

            _diagnostics.Report(DiagnosticDescriptors.Binder.IfExpressionMissingElse, syntax.IfKeyword.Span);
            return new FlexibleIf(syntax, condition, then, MissingElse(syntax), TypeSymbol.Error);
        }

        var type = UnifyBranches(syntax.IfKeyword.Span, "if", [then, @else], use);
        return new FlexibleIf(syntax, condition, then, @else, type);
    }

    /// <summary>
    /// Creates the <c>else</c> that <paramref name="conditional"/> needs and does not have, which has been reported.
    /// </summary>
    private static SettledValue MissingElse(Expression conditional) => new(new BoundErrorExpression(conditional, BoundErrorKind.MissingElse));

    private FlexibleValue BindElseIf(IfExpression syntax, BindingContext context, ExpressionUse use)
    {
        _nestingDepth++;
        var value = BindIf(syntax, context, use);
        _nestingDepth--;
        return value;
    }

    /// <summary>
    /// Binds a ternary <c>condition ? whenTrue : whenFalse</c> as a conditional with
    /// both branches. Its type is the unification of its branches, as for an
    /// <c>if</c> expression, and only the selected branch is evaluated. A ternary always
    /// has a value, so its branches unify even where the value is discarded.
    /// </summary>
    private FlexibleValue BindTernary(TernaryExpression syntax, BindingContext context, ExpressionUse use)
    {
        var valueUse = use with { IsValueUsed = true };
        var condition = BindCondition(syntax.Condition, context);
        var (trueContext, falseContext) = (After(syntax.Condition, true, context), After(syntax.Condition, false, context));
        var whenTrue = BindBranch(syntax.WhenTrue, trueContext, valueUse);
        var whenFalse = BindBranch(syntax.WhenFalse, falseContext, valueUse);
        RecordConditional(syntax, context, EndOf(syntax.Condition, context).Kind,
            EndsOfBranch(syntax.WhenTrue, whenTrue, trueContext), EndsOfBranch(syntax.WhenFalse, whenFalse, falseContext));
        var type = UnifyBranches(syntax.QuestionToken.Span, "? :", [whenTrue, whenFalse], use);
        return new FlexibleIf(syntax, condition, whenTrue, whenFalse, type);
    }

    /// <summary>
    /// Binds a branch of a conditional: a block, a single expression (such as a
    /// <c>when</c> body), or a statement such as an assignment, which has no value.
    /// A branch whose value is discarded gets a scope of its own.
    /// </summary>
    private FlexibleValue BindBranch(SyntaxNode syntax, BindingContext context, ExpressionUse use) => syntax switch
    {
        Block block => BindBlock(block, context, use),
        Expression expression when use.IsValueUsed => BindFlexible(expression, context, use),
        Expression expression => new FlexibleBlock(expression,
            [new BoundExpressionStatement(expression, BindDiscarded(expression, context.WithBlockScope()))], value: null),
        Statement statement => new FlexibleBlock(statement, [BindStatement(statement, context.WithBlockScope())], value: null),
        _ => throw new UnreachableException($"A branch is a block, an expression or a statement, not '{syntax.GetType().Name}'."),
    };

    /// <summary>
    /// Binds a nested block (a branch or a loop body) in a new scope, so its locals are
    /// not visible after it and may shadow outer ones (rules 6.24–6.26). Where its value
    /// is used and it ends in an expression statement, that expression is its value;
    /// otherwise it has none.
    /// </summary>
    private FlexibleBlock BindBlock(Block block, BindingContext context, ExpressionUse use)
    {
        var scope = context.WithBlockScope();
        var syntaxStatements = block.Statements;
        var valueSyntax = use.IsValueUsed && syntaxStatements is [.., ExpressionStatement { Expression: var trailing }] ? trailing : null;

        var count = valueSyntax is null ? syntaxStatements.Length : syntaxStatements.Length - 1;
        DeclareTypesOf(block, scope);
        if (block is { OpenBrace: null, Statements: [ExpressionStatement { Expression: var reported }, ..] })
            _statementsWithoutBraces.Add(reported);
        (var statements, scope, var end) = BindStatements(syntaxStatements, scope, count);
        var around = _hasLostStatement;
        _hasLostStatement = false;
        var value = valueSyntax switch
        {
            null => null,
            // A statement the parser abandoned is still one where it gives the block's value.
            ErrorExpression error => new SettledValue(new BoundErrorExpression(error, BoundErrorKind.AbandonedStatement)),
            _ => BindFlexible(valueSyntax, scope, use),
        };
        var ends = valueSyntax is null ? ValueEnds.Same(new(scope.SmartCasts, end)) : EndsOf(valueSyntax, scope).After(end);
        if (_hasLostStatement)
            ends = MayLeave(block, ends, scope);
        _hasLostStatement = around;
        RecordEnds(block, ends, context);
        return new FlexibleBlock(block, statements, value);
    }

    /// <summary>
    /// Binds the body of a loop, whose value is discarded.
    /// </summary>
    private BoundBlockStatement BindLoopBody(Block body, BindingContext context)
        => new(body, BindBlock(body, context, ExpressionUse.Discarded).Statements);

    /// <summary>
    /// Finds the type of a conditional expression from its bound branches. Branches of
    /// type <c>Nothing</c> (such as a <c>return</c>) fit any type. Where the use expects a
    /// type, the type is the expected type, and each branch is converted to it when the
    /// conditional settles, so a branch that does not convert is reported at that branch;
    /// an expected type that is not known gives the error type, reporting nothing more.
    /// An operand of a <c>??</c> that may become text takes it only if its branches have no common type.
    /// Otherwise the type is the branches' common type (see <see cref="CommonType"/>), so
    /// only implicit conversions apply: <c>Int</c> and <c>Long</c> give <c>Long</c>, a class and
    /// its base class give the base class, but <c>Int</c> and <c>String</c> are an error, or give
    /// <c>Any</c>, or <c>Any?</c> if one may be null, where the use allows mixed branches. There, a nested conditional without a
    /// common type gives <c>Any</c> as well, whatever the other branches are. Branches without a
    /// value give <c>Unit</c>, and mixing them with values is an error. So is a struct of the
    /// program, which has no text yet, where the use allows mixed branches, unless the type is
    /// that struct, which the use then reports.
    /// </summary>
    /// <param name="keywordSpan">The construct's keyword, where incompatible types are reported.</param>
    /// <param name="construct">The construct's keyword, for diagnostics.</param>
    /// <param name="branches">The bound branches, in order.</param>
    /// <param name="use">How the conditional is used.</param>
    /// <returns>The branches' type, or the error type after reporting why they have none or cannot be used.</returns>
    private TypeSymbol UnifyBranches(
        Text.TextSpan keywordSpan, string construct, IReadOnlyList<FlexibleValue> branches, ExpressionUse use)
    {
        if (branches.Any(b => b.Type == TypeSymbol.Error))
            return TypeSymbol.Error;

        var values = branches.Where(b => b.Type.HasValue).ToList();
        var units = branches.Where(b => b.Type == TypeSymbol.Unit).ToList();

        if (values.Count == 0)
            return units.Count > 0 ? TypeSymbol.Unit : TypeSymbol.Nothing;

        if (units.Count > 0)
        {
            foreach (var unit in units)
            {
                var span = unit is FlexibleBlock { Value: { } value } ? value.Syntax.Span : unit.Syntax.Span;
                _diagnostics.Report(DiagnosticDescriptors.Binder.ExpressionHasNoValue, span, TypeSymbol.Unit.Name);
            }

            return TypeSymbol.Error;
        }

        // An expected type that is not known follows from an error that has been reported, and
        // nothing converts to it or fails to.
        if (use.ExpectedType == TypeSymbol.Error)
            return TypeSymbol.Error;

        if (use is { ExpectedType: { HasValue: true } expectedType, PrefersCommonType: false })
            return expectedType;

        // Nothing gives a type to a 'null' that every branch is.
        if (values.TrueForAll(static v => v.Type == TypeSymbol.Null))
            return TypeSymbol.Null;

        // A nested conditional without a common type has type Any or Any?, and leaves this one without a
        // common type too, even when each of its branches converts to the type of another branch.
        var isMixed = use.AllowsMixedBranches && values.Exists(static v => v.Type.NonNullable == TypeSymbol.Any);
        if (!isMixed && CommonType(values) is { } type)
            return type;

        if (use.AllowsMixedBranches)
            return MayBeNull(values) ? MadeNullable(TypeSymbol.Any) : TypeSymbol.Any;

        if (CommonOtherType(values) is { } other)
            return other;

        if (use.PrefersCommonType && use.ExpectedType is { } unmet)
            return unmet;

        var (first, second) = IncompatibleTypes(values);
        var (firstName, otherName) = TypeNames.Of(first, second);
        _diagnostics.Report(DiagnosticDescriptors.Binder.IncompatibleBranchTypes, keywordSpan, construct, firstName, otherName);
        return TypeSymbol.Error;
    }

    /// <summary>
    /// Finds the type of one of <paramref name="values"/> that every other settles on,
    /// preferring a value that does not end in unsuffixed literals (rule 5.9.2), so a
    /// literal adapts to the other values when it fits, and otherwise keeps its own type,
    /// which the other values convert to. When one may be null, the types are compared without their <c>?</c>, and the common
    /// type has one.
    /// The branches of a conditional, the operands of a <c>??</c> and the bounds of a range unify this way.
    /// </summary>
    /// <returns>The common type, or <see langword="null"/> when there is none.</returns>
    private TypeSymbol? CommonType(IReadOnlyList<FlexibleValue> values)
    {
        var mayBeNull = MayBeNull(values);
        return values
            .Where(static v => v.Type != TypeSymbol.Null)
            .OrderBy(static v => EndsInLiterals(v) ? 1 : 0)
            .Select(v => mayBeNull ? MadeNullable(v.Type) : v.Type)
            .Distinct()
            .FirstOrDefault(t => values.All(v => CanSettle(v, t)));
    }

    /// <summary>
    /// Finds the type that all <paramref name="values"/>, which have no <see cref="CommonType"/>, settle on among the other types
    /// that the smart-cast ones have, the declared ones included: one that derives from the others, or else the first (rule 5.9.2).
    /// </summary>
    private TypeSymbol? CommonOtherType(IReadOnlyList<FlexibleValue> values)
    {
        var mayBeNull = MayBeNull(values);
        List<TypeSymbol> common =
        [
            .. values
                .SelectMany(OtherTypes)
                .Select(type => mayBeNull ? MadeNullable(type) : type)
                .Distinct()
                .Where(type => values.All(value => CanSettle(value, type))),
        ];
        return common.Find(type => common.TrueForAll(other => IsImplicitConversion(type, other))) ?? common.FirstOrDefault();

        static IEnumerable<TypeSymbol> OtherTypes(FlexibleValue value) => value switch
        {
            SettledValue settled => AsEachType(settled.Expression).Skip(1).Select(static typed => typed.Type.NonNullable),
            FlexibleBlock block => block.Value is { } last ? OtherTypes(last) : [],
            PresentValue present => OtherTypes(present.Nullable),
            FlexibleCoalesce { Text: not null } => [],
            _ => Branches(value).SelectMany(OtherTypes),
        };
    }

    private static bool MayBeNull(IReadOnlyList<FlexibleValue> values) => values.Any(static v => v.Type is NullableTypeSymbol);

    /// <summary>
    /// Gets <c>T?</c> for the type <c>T</c>, or <paramref name="type"/> itself if it is nullable or has no values.
    /// </summary>
    private static TypeSymbol MadeNullable(TypeSymbol type)
        => type is NullableTypeSymbol || !type.HasValue ? type : new NullableTypeSymbol(type);

    /// <summary>
    /// Finds two types to name in the error about <paramref name="values"/> that have no common
    /// type (see <see cref="CommonType"/>), in source order. Neither converts to the other: of a
    /// <c>Char</c>, an <c>Int</c> and a <c>Double</c>, these are <c>Char</c> and <c>Double</c>, also
    /// where the first two are the branches of a nested conditional, whose own type is <c>Int</c>.
    /// Whether they may be null makes no difference, and <c>null</c> itself is never one of them.
    /// </summary>
    private (TypeSymbol First, TypeSymbol Other) IncompatibleTypes(IReadOnlyList<FlexibleValue> values)
    {
        // A value that converts to the type of another, whose type does not convert back, is not
        // the one to compare with: the other is closer to what the common type would be.
        values = [.. values.Where(static v => v.Type != TypeSymbol.Null)];
        // Two that each convert to the type of the other are smart casts, which can both have several types.
        var widest = values.FirstOrDefault(v
            => !values.Any(other => CanSettle(v, MadeNullable(other.Type)) && !IsImplicitConversion(other.Type, MadeNullable(v.Type)))) ?? values[0];
        var misfit = values.First(v => !CanSettle(v, MadeNullable(widest.Type)));
        var widestType = TypeThatCannotSettle(widest, misfit.Type);
        var misfitType = TypeThatCannotSettle(misfit, widest.Type);
        return values.First(v => v == widest || v == misfit) == widest ? (widestType, misfitType) : (misfitType, widestType);
    }

    /// <summary>
    /// Gets the type that keeps <paramref name="value"/> from settling on <paramref name="type"/>, nullable or not:
    /// its own type if a branch of that type does not convert, and otherwise the type of the first
    /// nested branch that does not. When everything converts, it is the
    /// value's own type.
    /// </summary>
    private TypeSymbol TypeThatCannotSettle(FlexibleValue value, TypeSymbol type)
    {
        List<TypeSymbol> misfits = [.. TypesThatCannotSettle(value, MadeNullable(type))];
        return misfits.Count == 0 || misfits.Contains(value.Type) ? value.Type : misfits[0];
    }

    /// <summary>
    /// Gets the types of the expressions that <paramref name="value"/> ends in and that do not
    /// convert to <paramref name="type"/>, in source order.
    /// </summary>
    private IEnumerable<TypeSymbol> TypesThatCannotSettle(FlexibleValue value, TypeSymbol type) => value switch
    {
        SettledValue settled => CanConvert(settled.Expression, type) ? [] : [settled.Type],
        FlexibleBlock { Value: { } blockValue } => TypesThatCannotSettle(blockValue, type),
        PresentValue present => TypesThatCannotSettle(present.Nullable, MadeNullable(type)).Select(static misfit => misfit.NonNullable),
        FlexibleCoalesce { Text: { } text } => IsImplicitConversion(text, type) ? [] : [text],
        _ => Branches(value).SelectMany(branch => TypesThatCannotSettle(branch, type)),
    };

    /// <summary>
    /// Gets whether every value <paramref name="value"/> can produce is an unsuffixed
    /// integer literal, whose type adapts to its context, or <c>null</c>, which has no type to prefer.
    /// </summary>
    private static bool EndsInLiterals(FlexibleValue value) => value switch
    {
        _ when IsAdaptableLiteral(value) => true,
        FlexibleBlock { Value: { } blockValue } => EndsInLiterals(blockValue),
        PresentValue present => EndsInLiterals(present.Nullable),
        FlexibleIf or FlexibleWhen or FlexibleTry or FlexibleCoalesce when value.Type.HasValue
            => Branches(value).All(static branch => !branch.Type.HasValue || branch.Type == TypeSymbol.Null || EndsInLiterals(branch)),
        _ => false,
    };

    /// <summary>
    /// Gets whether <paramref name="value"/> is an unsuffixed integer literal, whose type
    /// adapts to its context.
    /// </summary>
    private static bool IsAdaptableLiteral(FlexibleValue value)
        => value is SettledValue { Expression: BoundLiteralExpression { AdaptsToTargetType: true } };

    /// <summary>
    /// Gets whether <paramref name="value"/> can settle on <paramref name="type"/>: each
    /// expression it ends in converts to <paramref name="type"/> implicitly, an unsuffixed
    /// literal when <paramref name="type"/> can represent it, and a <c>??</c> with an operand that becomes text as a <c>String</c>.
    /// </summary>
    private bool CanSettle(FlexibleValue value, TypeSymbol type) => value switch
    {
        SettledValue settled => CanConvert(settled.Expression, type),
        _ when !value.Type.HasValue => value.Type == type || value.Type == TypeSymbol.Nothing,
        FlexibleBlock { Value: { } blockValue } => CanSettle(blockValue, type),
        PresentValue present => CanSettle(present.Nullable, MadeNullable(type)),
        FlexibleCoalesce { Text: { } text } coalesce => IsImplicitConversion(text, type)
            && CanSettle(IsString(coalesce.Left) ? coalesce.Left : coalesce.Right, MadeNullable(TypeSymbol.String)),
        _ => Branches(value).All(branch => CanSettle(branch, type)),
    };

    /// <summary>
    /// Gets the branches of a conditional: those of an <c>if</c> or ternary, the
    /// bodies of a <c>when</c>, the <c>try</c> and <c>catch</c> blocks of a <c>try</c>, or the operands of a <c>??</c>.
    /// </summary>
    private static IEnumerable<FlexibleValue> Branches(FlexibleValue conditional) => conditional switch
    {
        FlexibleIf { Else: { } @else } ifValue => [ifValue.Then, @else],
        FlexibleWhen { Else: { } @else } whenValue => [.. whenValue.Entries.Select(entry => entry.Body), @else],
        FlexibleWhen whenValue => whenValue.Entries.Select(entry => entry.Body),
        FlexibleTry attempt => [attempt.Body, .. attempt.Catches.Select(static clause => clause.Body)],
        FlexibleCoalesce coalesce => [coalesce.Left, coalesce.Right],
        _ => throw new UnreachableException($"'{conditional.GetType().Name}' is not a conditional."),
    };

    /// <summary>
    /// Builds the bound expression of <paramref name="value"/> with its own type.
    /// </summary>
    private BoundExpression Settle(FlexibleValue value) => SettleOn(value, value.Type);

    /// <summary>
    /// Builds the bound expression of <paramref name="value"/> with type
    /// <paramref name="type"/>, which it can settle on, converting each expression it
    /// ends in to <paramref name="type"/>. Something without a value of its own, such
    /// as a branch that returns, keeps its own type. A conditional of a value type that
    /// becomes an object settles on its own type first, because the object remembers it: a
    /// <c>Float</c> branch of a <c>Double</c> conditional is boxed as a <c>Double</c>. A conditional with
    /// a value has the error type if a branch has an error or does not convert.
    /// </summary>
    private BoundExpression SettleOn(FlexibleValue value, TypeSymbol type)
    {
        if (!value.Type.HasValue)
            type = value.Type;

        // No value type converts to a String, which is reported at each branch.
        if (value is FlexibleIf or FlexibleWhen or FlexibleTry or FlexibleCoalesce && value.Type.IsValueType && !type.IsValueType && type.NonNullable != TypeSymbol.String)
            return BindConversion(Settle(value), type);

        BoundExpression bound;
        switch (value)
        {
            case SettledValue settled:
                bound = type.HasValue ? BindConversion(settled.Expression, type) : settled.Expression;
                break;
            case FlexibleBlock block:
                bound = new BoundBlockExpression(block.Syntax, block.Statements, block.Value is null ? null : SettleOn(block.Value, type));
                break;
            case FlexibleIf ifValue:
                var then = SettleOn(ifValue.Then, type);
                var otherwise = ifValue.Else is null ? null : SettleOn(ifValue.Else, type);
                bound = new BoundIfExpression(ifValue.Syntax, ifValue.Condition, then, otherwise, TypeOfConditional([then, otherwise]));
                break;
            case FlexibleWhen whenValue:
                List<BoundWhenEntry> entries = [.. whenValue.Entries.Select(entry => new BoundWhenEntry(entry.Syntax, entry.Conditions, SettleOn(entry.Body, type)))];
                var @else = whenValue.Else is null ? null : SettleOn(whenValue.Else, type);
                bound = new BoundWhenExpression(whenValue.Syntax, whenValue.Subject, whenValue.SubjectVariable, entries, @else,
                    whenValue.IsExhaustive, TypeOfConditional([.. entries.Select(static entry => entry.Body), @else]));
                break;
            case FlexibleTry attempt:
                var body = SettleOn(attempt.Body, type);
                List<BoundCatchClause> catches =
                    [.. attempt.Catches.Select(clause => new BoundCatchClause(clause.Syntax, clause.ExceptionType, clause.Variable, SettleOn(clause.Body, type)))];
                bound = new BoundTryExpression(attempt.Syntax, body, catches, attempt.Finally,
                    TypeOfConditional([body, .. catches.Select(static clause => clause.Body)]));
                break;
            case FlexibleCoalesce coalesce:
                return SettleCoalesce(coalesce, type);
            default:
                throw new UnreachableException($"Unexpected flexible value '{value.GetType().Name}'.");
        }

        if (value is FlexibleIf or FlexibleWhen or FlexibleTry)
            _conditionals[value.Syntax] = bound;
        return bound;

        // A branch that does not convert has been reported. What happens to a value that no entry covers says nothing about the type.
        TypeSymbol TypeOfConditional(IEnumerable<BoundExpression?> branches)
            => type.HasValue && branches.Any(static branch => branch?.Type == TypeSymbol.Error && branch is not BoundErrorExpression { Kind: BoundErrorKind.UnmatchedWhen })
                ? TypeSymbol.Error
                : type;
    }

    /// <summary>
    /// Settles <paramref name="value"/> on <paramref name="targetType"/> when it can, and
    /// converts it to <paramref name="targetType"/> by the rules of
    /// <see cref="BindConversion(BoundExpression, TypeSymbol, Action?)"/>.
    /// </summary>
    private BoundExpression BindConversion(FlexibleValue value, TypeSymbol targetType)
        => BindConversion(targetType.HasValue && CanSettle(value, targetType)
            ? SettleOn(value, targetType)
            : Settle(value), targetType);

    private BoundWhileStatement BindWhileStatement(WhileStatement syntax, BindingContext context)
    {
        var start = context;
        context = InEachRunOf(syntax, context);
        var target = DeclareLoop(syntax.Label, context);
        var condition = BindCondition(syntax.Condition, context);
        var body = BindLoopBody(syntax.Body, After(syntax.Condition, true, context).InLoop(target));
        RecordLoop(syntax, target, EndWhereFalse(syntax.Condition, condition, context), start);
        return new BoundWhileStatement(syntax, target, condition, body);
    }

    /// <summary>
    /// Gets how the condition <paramref name="syntax"/> of a loop, bound in <paramref name="context"/>, ends where it is false,
    /// which a constant <c>true</c> never is.
    /// </summary>
    private PathEnd EndWhereFalse(Expression syntax, BoundExpression condition, BindingContext context)
        => new(After(syntax, false, context).SmartCasts, IsTrue(condition) ? PathEndKind.Leaves : EndOf(syntax, context).Kind);

    private static bool IsTrue(BoundExpression condition) => condition.ConstantValue is { Type: SpecialType.Bool, BooleanValue: true };

    /// <summary>
    /// Creates the jump target of a loop, reporting a label already used by an
    /// enclosing loop.
    /// </summary>
    private LoopTarget DeclareLoop(Token? label, BindingContext context)
    {
        var name = label is { } token ? LabelName(token) : null;
        if (name is not null && context.Loops.Any(loop => loop.Name == name))
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateLoopLabel, label!.Value.Span, name);

        var target = new LoopTarget(name);
        _loopJumps.Add(target, new(context.ExitsBefore));
        return target;
    }

    private static string LabelName(Token label) => label.Value as string ?? "";

    /// <summary>
    /// Gets <paramref name="expression"/> without the parentheses around it.
    /// </summary>
    private static Expression WithoutParentheses(Expression expression)
    {
        while (expression is ParenthesizedExpression parenthesized)
            expression = parenthesized.Expression;
        return expression;
    }

    /// <summary>
    /// Gets how the program writes <paramref name="expression"/>, for a message: without comments and line breaks, except
    /// those in a raw string.
    /// </summary>
    private string TextOf(Expression expression) => TextOf(expression.Span);

    /// <summary>
    /// Gets what <see cref="TextOf(Expression)"/> does for <paramref name="span"/>, which starts and ends with a token.
    /// </summary>
    private string TextOf(TextSpan span)
    {
        var text = _source.GetText(span);
        var line = new StringBuilder();
        Token? last = null;
        foreach (var token in new Lexer.Lexer(SourceText.From(text)).Tokenize())
        {
            if (token.Kind == TokenKind.EndOfFile)
                break;

            // The operator before a member is written against both of its sides.
            if (last?.IsJoinedTo(token) == false && !IsDot(token) && !IsDot(last.Value))
                line.Append(' ');
            line.Append(text.AsSpan(token.Span.Start, token.Span.Length));
            last = token;
        }

        return line.ToString();

        static bool IsDot(Token token) => token.Kind is TokenKind.Dot or TokenKind.QuestionDot;
    }

    private BoundExpression BindBreakExpression(BreakExpression syntax, BindingContext context)
    {
        var target = ResolveJump(syntax, "break", syntax.Label, static jumps => jumps.Breaks, context);
        return target is null ? RejectedJump(syntax, context) : new BoundBreakExpression(syntax, target);
    }

    private BoundExpression BindContinueExpression(ContinueExpression syntax, BindingContext context)
    {
        var target = ResolveJump(syntax, "continue", syntax.Label, static jumps => jumps.Continues, context);
        return target is null ? RejectedJump(syntax, context) : new BoundContinueExpression(syntax, target);
    }

    /// <summary>
    /// Stands for a jump that has been reported. One out of a <c>finally</c> block or with a label that no loop has may be meant to end the
    /// path and to leave any loop, so the code after either is not reported as code that cannot run, nor the end of the function as one
    /// without a value.
    /// </summary>
    private static BoundErrorExpression RejectedJump(Expression syntax, BindingContext context)
        => new(syntax, context.LoopsAroundFinally is null && context.Loops.IsEmpty ? BoundErrorKind.Rejected : BoundErrorKind.AbandonedStatement);

    /// <summary>
    /// Finds the loop a jump targets: the innermost enclosing loop, or the enclosing
    /// loop with the jump's label (rules 6.17–6.20). The path to the jump is added to <paramref name="jumpsOf"/> the loop.
    /// A loop around a <c>finally</c> block that the jump is in cannot be its target (rule 6.22.3).
    /// </summary>
    private LoopTarget? ResolveJump(Expression syntax, string keyword, Token? label, Func<LoopJumps, Dictionary<SyntaxNode, PathEnd>> jumpsOf, BindingContext context)
    {
        if (context.Loops.IsEmpty)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.JumpOutsideLoop, syntax.Span, keyword);
            return null;
        }

        var target = context.Loops.Peek();
        if (label is { } labelToken)
        {
            var name = LabelName(labelToken);
            target = context.Loops.FirstOrDefault(loop => loop.Name == name);
            if (target is null)
                _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownLoopLabel, labelToken.Span, name);
        }

        if (target is not null && context.LoopsAroundFinally?.Contains(target) == true)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.JumpOutOfFinally, syntax.Span, keyword);
            target = null;
        }

        // Any of the loops may be meant by a label that is not known.
        foreach (var loop in target is null ? context.Loops : [])
            RecordJump(syntax, loop, static jumps => jumps.Unknown, PathEndKind.Unknown, context);
        if (target is not null)
            RecordJump(syntax, target, jumpsOf, PathEndKind.Continues, context);

        return target;
    }

    /// <summary>
    /// Binds a <c>for</c> loop. Only ranges can be iterated so far.
    /// </summary>
    private BoundStatement BindForStatement(ForStatement syntax, BindingContext context)
    {
        if (syntax.Destructuring is not null)
        {
            ReportUnsupported(syntax.Destructuring.Span, "Destructuring in a 'for' loop");
            return Reject();
        }

        var name = syntax.Variable.Value as string ?? "";
        if (syntax.BindingKeyword is { } keyword)
            _diagnostics.Report(DiagnosticDescriptors.Binder.LoopVariableKeyword, keyword.Span, keyword.Kind == TokenKind.VarKeyword ? "var" : "let");

        var iterable = WithoutParentheses(syntax.Iterable);
        if (iterable is not (RangeExpression or ErrorExpression))
        {
            if (!ReportCoalescedRange(iterable))
                ReportUnsupported(syntax.Iterable.Span, "A 'for' loop over anything but a range");
            return Reject();
        }

        // The parser already reported a broken iterable. The variable is still known in the body.
        var range = iterable as RangeExpression;
        var (lower, upper, elementType) = range is null
            ? (BindExpression(iterable, context), BindExpression(iterable, context), BindBrokenElementType())
            : BindRangeBounds(range, syntax.VariableType, context);

        // The bounds are evaluated once, before the loop. The body may never run.
        var start = context;
        context = InEachRunOf(syntax, After(iterable, context));

        // The loop variable is scoped to the loop, outside the body's own scope, so
        // the body may shadow it.
        var target = DeclareLoop(syntax.Label, context);
        var variable = new VariableSymbol(name, elementType, isMutable: false, isLoopVariable: true);
        var loopContext = context.WithBlockScope().InLoop(target);
        TryDeclareLocal(syntax.Variable, variable, loopContext);
        var body = BindLoopBody(syntax.Body, loopContext);
        RecordEnd(syntax, new(context.SmartCasts, EndOf(iterable, start).Kind), start);

        return new BoundForRangeStatement(syntax, target, variable, lower, upper, range is { IsInclusive: true }, body);

        // Nothing in the loop is bound.
        BoundExpressionStatement Reject()
        {
            var smartCasts = context.SmartCasts.WithUnknown(NamesAssertedIn(syntax.Iterable, context));
            RecordEnd(syntax, new(WithoutTestsOfChangedIn(syntax, smartCasts), PathEndKind.Continues), context);
            return new BoundExpressionStatement(syntax, new BoundErrorExpression(syntax));
        }

        TypeSymbol BindBrokenElementType()
            => syntax.VariableType is { } annotation && BindType(annotation, context.Scope) is { IsInteger: true } type ? type : TypeSymbol.Error;
    }

    /// <summary>
    /// Binds the bounds of a range and finds its element type: the type of
    /// <paramref name="annotation"/> if given, otherwise the bounds' common type (see
    /// <see cref="RangeElementType"/>). The element type must be an integer.
    /// </summary>
    private (BoundExpression Lower, BoundExpression Upper, TypeSymbol ElementType) BindRangeBounds(
        RangeExpression range, Syntax.Nodes.Types.TypeSyntax? annotation, BindingContext context)
    {
        // The annotation is bound before the bounds, so its diagnostics come first.
        var annotatedType = annotation is null ? null : BindType(annotation, context.Scope);

        // Only an integer annotation is expected of the bounds; any other is reported alone.
        var use = annotatedType switch
        {
            null => ExpressionUse.Value,
            { IsInteger: true } => ExpressionUse.Expecting(annotatedType),
            _ => ExpressionUse.Misplaced,
        };
        var lower = BindFlexible(range.Start, context, use);
        var upper = BindFlexible(range.End, After(range.Start, context), use);
        RecordRange(range, range, context);

        if (annotation is not null && annotatedType is not null)
        {
            if (annotatedType != TypeSymbol.Error && !annotatedType.IsInteger)
            {
                ReportNotAnInteger(annotation.Span, annotatedType);
                return (Settle(lower), Settle(upper), TypeSymbol.Error);
            }

            return (BindConversion(lower, annotatedType), BindConversion(upper, annotatedType), annotatedType);
        }

        var elementType = RangeElementType(range, lower, upper);
        return elementType == TypeSymbol.Error
            ? (Settle(lower), Settle(upper), TypeSymbol.Error)
            : (BindConversion(lower, elementType), BindConversion(upper, elementType), elementType);
    }

    /// <summary>
    /// Finds the element type of a range from its bound bounds, as the branches of an
    /// <c>if</c> unify (see <see cref="CommonType"/>), whichever side each bound is on: a
    /// bound that ends in unsuffixed literals adapts to the other bound when it fits,
    /// and otherwise keeps its own type, which the other bound widens to. Reports
    /// non-integer and incompatible bounds, and returns the error type for them.
    /// </summary>
    private TypeSymbol RangeElementType(RangeExpression range, FlexibleValue lower, FlexibleValue upper)
    {
        // One bad bound is enough to report.
        if (!CheckRangeBound(lower) || !CheckRangeBound(upper))
            return TypeSymbol.Error;

        if (CommonType([lower, upper]) is { } type)
            return type;

        _diagnostics.Report(DiagnosticDescriptors.Binder.IncompatibleRangeBounds, range.Span, lower.Type.Name, upper.Type.Name);
        return TypeSymbol.Error;
    }

    /// <summary>
    /// Reports a range bound that is not an integer. Error-typed bounds were already reported.
    /// </summary>
    private bool CheckRangeBound(FlexibleValue bound)
    {
        if (bound.Type == TypeSymbol.Error)
            return false;
        if (!bound.Type.HasValue)
            return CheckHasValue(Settle(bound));
        if (bound.Type.IsInteger)
            return true;
        if (bound.Type == TypeSymbol.Null)
            return CheckHasOwnType(Settle(bound));

        var count = _diagnostics.Count;
        var value = Settle(bound);
        ReportNotAnInteger(bound.Syntax.Span, bound.Type, bound.Type.NonNullable.IsInteger ? NotesOnNull((value, bound.Type.Name)) : []);
        NoteUnusedTest(count, value, static value => value.Type.IsInteger);
        if (bound.Type.NonNullable.IsInteger)
            MarkCausedByNull(count, value);
        return false;
    }

    /// <summary>
    /// Reports a range whose bounds have <paramref name="type"/>, which no range can have, or, for
    /// a native-sized integer, cannot have yet.
    /// </summary>
    private void ReportNotAnInteger(Text.TextSpan span, TypeSymbol type, ImmutableArray<DiagnosticNote> notes = default)
    {
        if (IsNativeInteger(type))
            ReportUnsupported(span, "A range of 'NInt' or 'NUInt'");
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, span, notes.IsDefault ? [] : notes, type.Name);
    }

    /// <summary>
    /// Ranges are not values yet: they only appear as the iterable of a <c>for</c>
    /// loop and in the <c>in</c> conditions of <c>when</c>.
    /// </summary>
    private BoundExpression BindRangeValue(RangeExpression syntax)
    {
        ReportUnsupported(syntax.Span, "A range used as a value");
        return new BoundErrorExpression(syntax);
    }

    private BoundDoWhileStatement BindDoWhileStatement(DoWhileStatement syntax, BindingContext context)
    {
        var start = context;
        context = InEachRunOf(syntax, context);

        // The body's scope closes before the condition, as for every other block.
        var target = DeclareLoop(syntax.Label, context);
        var body = BindLoopBody(syntax.Body, context.InLoop(target));
        var bodyEnd = WithJumps(EndOf(syntax.Body, context), _loopJumps[target].Continues, target, context);
        var afterBody = After(bodyEnd, context);
        var condition = BindCondition(syntax.Condition, afterBody);
        var end = EndWhereFalse(syntax.Condition, condition, afterBody);
        RecordLoop(syntax, target, end with { Kind = Last(bodyEnd.Kind, end.Kind) }, start);
        return new BoundDoWhileStatement(syntax, target, body, condition);
    }
}
