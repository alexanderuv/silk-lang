using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Binding;

/// <summary>
/// The paths through a body, as far as smart casts need them: what is proved after a statement, where only the
/// paths that do not leave it with a jump arrive.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets the context of code that runs after <paramref name="syntax"/>, bound in <paramref name="context"/>.
    /// </summary>
    private BindingContext After(SyntaxNode syntax, BindingContext context) => After(EndOf(syntax, context), context);

    /// <summary>
    /// Gets the context of code that runs after code in <paramref name="context"/> that ends in <paramref name="end"/>. Code
    /// after a jump never runs, and is bound as if it did.
    /// </summary>
    private static BindingContext After(PathEnd end, BindingContext context)
        => end.Kind == PathEndKind.Leaves ? context with { SmartCasts = end.SmartCasts, ExitsBefore = context.ExitsBefore + 1 }
            : end.SmartCasts == context.SmartCasts ? context
            : context with { SmartCasts = end.SmartCasts };

    /// <summary>
    /// Gets how <paramref name="syntax"/>, bound in <paramref name="context"/>, ends.
    /// </summary>
    private PathEnd EndOf(SyntaxNode syntax, BindingContext context) => EndsOf(syntax, context).End;

    /// <summary>
    /// Gets how <paramref name="syntax"/>, bound in <paramref name="context"/>, ends for each value that it may have, from how its parts
    /// end. What is recorded for it is not looked at.
    /// </summary>
    private ValueEnds EndsOfParts(SyntaxNode syntax, BindingContext context) => syntax switch
    {
        BinaryExpression { Operator.Kind: BinaryOperatorKind.And or BinaryOperatorKind.Or } logical => EndsOfLogical(logical, context),
        UnaryExpression { Kind: UnaryOperatorKind.Not, Operand: var negated } when EndsOf(negated, context) is var ends
            => ValueEnds.Same(ends.End) with { WhenTrue = ends.WhenFalse, WhenFalse = ends.WhenTrue },
        UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var asserted } => ValueEnds.Same(EndsOf(asserted, context).WhenPresent),

        // Where the result of a cast is null, the value that is cast may be anything.
        AsExpression { Expression: var cast, IsSafe: var isSafe, Type: var type } when EndsOf(cast, context) is var ends
            => isSafe || TakesNull(type) ? ValueEnds.Nullable(ends.End, whenNull: ends.End, ends.WhenPresent) : ValueEnds.Same(ends.WhenPresent),
        _ when PartsOfSafeCall(syntax) is var (receiver, skippable) => EndsOfSafeCall(syntax, EndsOf(receiver, context), skippable, context),
        CallExpression => EndsOfCall(syntax, EndOfChildren(syntax, context), context),
        _ => ValueEnds.Same(EndOfChildren(syntax, context)),
    };

    private PathEnd EndOfChildren(SyntaxNode syntax, BindingContext context) => EndOfAll(syntax.Children, new(context.SmartCasts, PathEndKind.Continues), context);

    /// <summary>
    /// Gets how <paramref name="syntax"/>, a <c>&amp;&amp;</c> or <c>||</c>, ends.
    /// </summary>
    private ValueEnds EndsOfLogical(BinaryExpression syntax, BindingContext context)
    {
        var isAnd = syntax.Operator.Kind == BinaryOperatorKind.And;
        var left = EndsOf(syntax.Left, context);
        var beforeRight = After(syntax.Left, isAnd, context);
        var right = EndsOf(syntax.Right, beforeRight);
        var decided = (isAnd ? left.WhenFalse : left.WhenTrue).SmartCasts;

        // An operand that proves nothing by itself changes nothing about the end of the whole.
        var end = right.End.Kind == PathEndKind.Continues && right.End.SmartCasts == beforeRight.SmartCasts ? left.End
            : Join(left.End with { SmartCasts = decided }, right.End with { Kind = Last(left.End.Kind, right.End.Kind) });

        // One result needs both operands, and either of them is enough for the other.
        var (whenTrue, whenFalse) = (right.WhenTrue.SmartCasts, right.WhenFalse.SmartCasts);
        return ValueEnds.Same(end).WithTest(isAnd ? whenTrue : Join(decided, whenTrue), isAnd ? Join(decided, whenFalse) : whenFalse);
    }

    /// <summary>
    /// Gets how <paramref name="parts"/>, bound in <paramref name="context"/> or in one after it, end that run one after the
    /// other, after code that ends in <paramref name="end"/>.
    /// </summary>
    private PathEnd EndOfAll(IEnumerable<SyntaxNode> parts, PathEnd end, BindingContext context)
    {
        foreach (var part in parts)
            end = Then(end, EndOf(part, context), context);
        return end;
    }

    /// <summary>
    /// Gets how two parts end, bound in <paramref name="context"/> or in one after it, of which the one that ends in
    /// <paramref name="next"/> runs after the one that ends in <paramref name="end"/>.
    /// </summary>
    private static PathEnd Then(PathEnd end, PathEnd next, BindingContext context)
    {
        // A part that was bound after the others has kept what they prove.
        var smartCasts = next.Before == end.SmartCasts ? next.SmartCasts : Both(end.SmartCasts, next.SmartCasts, context.SmartCasts);
        return new(smartCasts, Last(end.Kind, next.Kind));
    }

    /// <summary>
    /// Gets how <paramref name="syntax"/>, an operator with an error bound in <paramref name="context"/>, ends. Hardly any but an
    /// equality takes null, so what may be null is meant to be tested first.
    /// </summary>
    private ValueEnds EndsOfRejected(BinaryExpression syntax, BindingContext context)
        => IsEquality(syntax.Operator.Kind) || syntax.Operator.Kind is BinaryOperatorKind.And or BinaryOperatorKind.Or ? EndsOfParts(syntax, context)
            : ValueEnds.Same(Then(EndsOf(syntax.Left, context).WhenPresent, EndsOf(syntax.Right, After(syntax.Left, context)).WhenPresent, context));

    /// <summary>
    /// Gets how <paramref name="syntax"/>, an expression or a branch bound in <paramref name="context"/>, ends for each value that it
    /// may have.
    /// </summary>
    private ValueEnds EndsOf(SyntaxNode syntax, BindingContext context)
    {
        if (syntax is Expression expression)
            syntax = WithoutParentheses(expression);
        if (_body.FindEnds(syntax) is { } known)
            return known;

        var end = new PathEnd(context.SmartCasts, PathEndKind.Continues);
        return syntax switch
        {
            Argument argument => EndsOf(argument.Expression, context),
            InterpolatedStringInterpolation interpolation => EndsOf(interpolation.Expression, context),
            LiteralExpression { Kind: LiteralKind.Null } => ValueEnds.Nullable(end, whenNull: end, whenPresent: end with { Kind = PathEndKind.Leaves }),
            LiteralExpression { Kind: LiteralKind.True } => ValueEnds.Same(end).WithTest(context.SmartCasts, RuledOut()),
            LiteralExpression { Kind: LiteralKind.False } => ValueEnds.Same(end).WithTest(RuledOut(), context.SmartCasts),
            Expression or TypeSyntax or DeclarationStatement => ValueEnds.Same(end),
            _ => EndsOfParts(syntax, context),
        };

        SmartCasts RuledOut() => context.SmartCasts.WithLiteralsAgainst(context.SmartCasts.LiteralsAgainst + 1);
    }

    /// <summary>
    /// Gets how <paramref name="syntax"/>, a safe call or an assignment to one, bound in <paramref name="context"/>, ends. Where its value is
    /// not null, the <paramref name="receiver"/> is not null either, and the <paramref name="skippable"/> parts have run.
    /// </summary>
    private ValueEnds EndsOfSafeCall(SyntaxNode syntax, ValueEnds receiver, IEnumerable<SyntaxNode> skippable, BindingContext context)
    {
        var ran = EndOfAll(skippable, receiver.WhenPresent, context);
        if (syntax is CallExpression)
            ran = EndsOfCall(syntax, ran, context).End;

        // The member may give null too.
        var end = Join(receiver.WhenNull, ran);
        return ValueEnds.Nullable(end, whenNull: end, whenPresent: ran);
    }

    /// <summary>
    /// Gets how the parts of <paramref name="syntax"/>, a test of <paramref name="value"/> bound in <paramref name="context"/>, end for
    /// each value of that, which <paramref name="tested"/> is bound to unless it is the subject of a <c>when</c>.
    /// </summary>
    private ValueEnds EndsOfTested(SyntaxNode syntax, Expression? tested, BoundExpression value, BindingContext context)
    {
        if (tested is not null)
            return EndsOf(tested, context);

        var end = EndOfChildren(syntax, context);
        var subject = EndsOf(value.Syntax!, context);
        if (!subject.DependOnNull)
            return ValueEnds.Same(end);

        // The conditions before this one have run since the subject was evaluated.
        return ValueEnds.Nullable(end, With(subject.WhenNull), With(subject.WhenPresent));

        PathEnd With(PathEnd ofSubject) => end with { SmartCasts = Both(end.SmartCasts, ofSubject.SmartCasts, subject.End.SmartCasts) };
    }

    /// <summary>
    /// Gets the context of code that runs only where <paramref name="syntax"/>, bound in <paramref name="context"/>, is not null.
    /// </summary>
    private BindingContext AfterPresent(Expression syntax, BindingContext context) => After(EndsOf(syntax, context).WhenPresent, context);

    /// <summary>
    /// Records that the path on which <paramref name="target"/>, the receiver of a safe call bound in <paramref name="context"/>, is null
    /// is one of <paramref name="kind"/>: it leaves if the receiver is never null, because the call then always runs.
    /// </summary>
    private void RecordReceiver(Expression target, PathEndKind kind, BindingContext context)
    {
        var ends = EndsOf(target, context);
        _body.RecordEnds(WithoutParentheses(target), ends with { WhenNull = ends.WhenNull with { Kind = kind } });
    }

    /// <summary>
    /// Gets the context of the value that is assigned to <paramref name="target"/>, bound in <paramref name="context"/>. In a
    /// safe call, it is evaluated only after all parts of the target.
    /// </summary>
    private BindingContext AfterTarget(Expression target, BindingContext context)
        => PartsOfSafeCall(target) is var (receiver, arguments)
            ? After(EndOfAll(arguments, EndsOf(receiver, context).WhenPresent, context), context)
            : After(target, context);

    /// <summary>
    /// Records that <paramref name="syntax"/>, bound in <paramref name="context"/>, ends in <paramref name="end"/>.
    /// </summary>
    private void RecordEnd(SyntaxNode syntax, PathEnd end, BindingContext context) => RecordEnds(syntax, ValueEnds.Same(end), context);

    /// <summary>
    /// Records that <paramref name="syntax"/>, bound in <paramref name="context"/>, ends in <paramref name="ends"/>. If it is never null,
    /// the code for null never runs, and everything that it proves holds there too.
    /// </summary>
    private void RecordEnds(SyntaxNode syntax, ValueEnds ends, BindingContext context)
    {
        if (ends.DependOnNull && ends.WhenNull.Kind == PathEndKind.Leaves)
            ends = ends with { WhenNull = ends.WhenNull with { SmartCasts = Both(ends.WhenNull.SmartCasts, ends.End.SmartCasts, SmartCasts.None) } };
        _body.RecordEnds(syntax, ends.Select(end => end with { Before = context.SmartCasts }));
    }

    /// <summary>
    /// Records how <paramref name="syntax"/>, bound in <paramref name="context"/> as a value of <paramref name="type"/>, ends. This is done
    /// for each expression as it is bound, so that the parts of its parts are not looked at again.
    /// </summary>
    private void RecordEnd(Expression syntax, TypeSymbol type, BindingContext context)
    {
        switch (syntax)
        {
            // What is in parentheses, a conditional and a '??' have recorded this themselves.
            case ParenthesizedExpression or IfExpression or TernaryExpression or WhenExpression or TryExpression
                or BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing }:
                return;
            case ReturnExpression or BreakExpression or ContinueExpression or ThrowExpression:
                RecordEnd(syntax, EndOfChildren(syntax, context) with { Kind = PathEndKind.Leaves }, context);
                return;
        }

        // A test and an assertion have recorded what they prove.
        var ends = _body.FindEnds(syntax)
            ?? (type == TypeSymbol.Error && syntax is BinaryExpression binary ? EndsOfRejected(binary, context) : EndsOfParts(syntax, context));
        if (syntax is CallExpression && type == TypeSymbol.Nothing)
            ends = ends.After(PathEndKind.Leaves);

        if (type == TypeSymbol.Error)
        {
            var names = NamesAssertedIn(syntax, context).ToList();
            ends = ends.Select(end => end with { SmartCasts = end.SmartCasts.WithUnknown(names) });

            // It may call a function that never returns. In a trial, a member of the expected type is an error only because that type is
            // not known.
            if (syntax is CallExpression call && !(_body.IsTrial && call.Callee is ImplicitMemberExpression))
                ends = MayLeave(syntax, ends, context);
        }

        if (type == TypeSymbol.Error || ends != ValueEnds.Same(new(context.SmartCasts, PathEndKind.Continues)))
            RecordEnds(syntax, ends, context);
    }

    /// <summary>
    /// Gets how <paramref name="syntax"/>, a branch of a conditional or the right operand of a <c>??</c> that is bound in
    /// <paramref name="context"/> to <paramref name="value"/>, ends for each value. One with an error, such as <c>retrun</c>, may have been
    /// meant to leave, but not a member of the expected type, which has none yet while an overload is tried.
    /// </summary>
    private ValueEnds EndsOfBranch(SyntaxNode syntax, FlexibleValue value, BindingContext context)
    {
        while (value is FlexibleBlock { Value: { } inner })
            value = inner;

        // A conditional in it has recorded how its own branches end. A 'when' entry without braces may be a block without a value.
        var ends = EndsOf(syntax, context).WithoutTest();
        var isUnknown = value is SettledValue && value.Type == TypeSymbol.Error && ImplicitMemberOf(value) is null
            || syntax is Expression && value is FlexibleBlock { Statements: [BoundExpressionStatement { Expression: BoundErrorExpression }] };
        return isUnknown ? MayLeave(syntax, ends, context) : ends;
    }

    /// <summary>
    /// Records how <paramref name="range"/>, whose bounds are bound in <paramref name="context"/>, ends.
    /// </summary>
    private void RecordRange(RangeExpression range, BindingContext context) => RecordEnd(range, EndOfChildren(range, context), context);

    /// <summary>
    /// Records that it is not known how <paramref name="syntax"/> in <paramref name="context"/> ends, because
    /// <paramref name="reported"/>, which is all that it consists of, has been reported: it may have been meant to leave.
    /// </summary>
    private void RecordUnknownEnd(Statement syntax, Expression reported, BindingContext context)
        => RecordEnd(syntax, MayLeave(syntax, EndOf(reported, context), context), context);

    /// <summary>
    /// Returns <paramref name="end"/>, that of <paramref name="syntax"/> in <paramref name="context"/>, as one of which it is not
    /// known whether it leaves, by a jump out of the loop around it for example.
    /// </summary>
    private PathEnd MayLeave(SyntaxNode syntax, PathEnd end, BindingContext context)
    {
        if (!context.Loops.IsEmpty)
            _body.RecordJump(new(context.Loops.Peek(), JumpKind.Unknown, syntax), PathEndKind.Unknown, context with { SmartCasts = end.SmartCasts });
        return end with { Kind = Last(end.Kind, PathEndKind.Unknown) };
    }

    /// <summary>
    /// Returns <paramref name="ends"/>, those of <paramref name="syntax"/> in <paramref name="context"/>, as <see cref="MayLeave(SyntaxNode, PathEnd, BindingContext)"/> does.
    /// </summary>
    private ValueEnds MayLeave(SyntaxNode syntax, ValueEnds ends, BindingContext context)
    {
        _ = MayLeave(syntax, ends.End, context);
        return ends.After(PathEndKind.Unknown);
    }

    /// <summary>
    /// Records what <paramref name="syntax"/>, a <c>??</c> in <paramref name="context"/>, proves: its <paramref name="left"/> value
    /// is not null after it if the <paramref name="right"/> one leaves.
    /// </summary>
    private void RecordCoalesce(BinaryExpression syntax, FlexibleValue left, FlexibleValue right, BindingContext context)
    {
        var ofLeft = EndsOf(syntax.Left, context);
        var afterLeft = After(ofLeft.WhenNull, context);
        var other = EndsOfBranch(syntax.Right, right, afterLeft).After(ofLeft.WhenNull.Kind);

        // Unless other code has run, the result is no test, whatever the right operand tests. That is on purpose: only a test of a value
        // itself smart-casts it.
        if (!ofLeft.DependOnNull && other.End.Kind == PathEndKind.Continues && other.End.SmartCasts == afterLeft.SmartCasts)
        {
            RecordEnd(syntax, other.End, context);
            return;
        }

        var present = ofLeft.WhenPresent;
        if (left is SettledValue { Expression: { Type: NullableTypeSymbol } value })
            present = AfterTest(syntax.Left, value, value.Type.NonNullable, present, isTested: false, context);
        var ends = ValueEnds.Nullable(Join(present, other.End), other.WhenNull, Join(present, other.WhenPresent));

        // The result is that of a test on the right only where the left value is null. One on the left is left out on purpose: it is never
        // null, so it needs no '??'.
        if (EndsOf(syntax.Right, afterLeft) is { IsTest: true } test)
            ends = ends.WithTest(JoinPresent(test.WhenTrue.SmartCasts), JoinPresent(test.WhenFalse.SmartCasts));
        RecordEnds(syntax, ends, context);

        SmartCasts JoinPresent(SmartCasts right) => Join(present, other.End with { SmartCasts = right }).SmartCasts;
    }

    /// <summary>
    /// Gets how two parts end that run one after the other.
    /// </summary>
    private static PathEndKind Last(PathEndKind first, PathEndKind second) => (PathEndKind)Math.Max((int)first, (int)second);

    /// <summary>
    /// Records how the conditional <paramref name="syntax"/> ends: where the ends of its <paramref name="branches"/> meet, unless
    /// <paramref name="start"/>, that of its condition or subject in <paramref name="context"/>, is no end that they run after.
    /// </summary>
    private void RecordConditional(Expression syntax, BindingContext context, PathEndKind start, params IEnumerable<ValueEnds> branches)
    {
        var ends = branches.Aggregate(Join);
        RecordEnds(syntax, start == PathEndKind.Continues ? ends : ends.Select(end => end with { Kind = start }), context);
    }

    /// <summary>
    /// Gets how a branch in <paramref name="context"/> ends that the program does not have: it does nothing, unless the
    /// conditional needs it, which has been reported.
    /// </summary>
    private static ValueEnds EndsOfMissing(BindingContext context, bool isNeeded)
        => ValueEnds.Same(new(context.SmartCasts, isNeeded ? PathEndKind.Unknown : PathEndKind.Continues));

    /// <summary>
    /// Records how the loop <paramref name="syntax"/> in <paramref name="context"/> ends: where its condition is false, in
    /// <paramref name="end"/>, and where a <c>break</c> jumps out of <paramref name="target"/>.
    /// </summary>
    private void RecordLoop(Statement syntax, LoopTarget target, PathEnd end, BindingContext context)
        => RecordEnd(syntax, WithJumps(end, JumpKind.Break, target, context), context);

    /// <summary>
    /// Gets how the code begins that runs after <paramref name="end"/> and after each jump of <paramref name="kind"/> in
    /// <paramref name="loop"/>, one in <paramref name="context"/>. If nothing leads there, or only what a literal rules out, code with an
    /// error in the loop may have been meant to.
    /// </summary>
    private PathEnd WithJumps(PathEnd end, JumpKind kind, LoopTarget loop, BindingContext context)
    {
        end = _body.EndsOfJumps(loop, kind).Aggregate(end, Join);
        return end.Kind == PathEndKind.Leaves || end.SmartCasts.LiteralsAgainst > context.SmartCasts.LiteralsAgainst
            ? _body.EndsOfJumps(loop, JumpKind.Unknown).Aggregate(end, Join)
            : end;
    }

    /// <summary>
    /// Gets how the code begins where two alternative paths meet, as far as they do not leave. For two parts that run one after the other,
    /// see <see cref="Then"/>.
    /// </summary>
    private PathEnd Join(PathEnd left, PathEnd right)
    {
        if (left.Kind != right.Kind && (left.Kind == PathEndKind.Leaves || right.Kind == PathEndKind.Leaves))
            return left.Kind == PathEndKind.Leaves ? right : left;

        var joined = Join(left.SmartCasts, right.SmartCasts);
        if (left.Kind == right.Kind)
            return left with { SmartCasts = joined };

        // If a literal rules out the path that continues, it is not known whether any path does.
        var (known, unknown) = left.Kind == PathEndKind.Continues ? (left, right) : (right, left);
        return (known.SmartCasts.LiteralsAgainst > unknown.SmartCasts.LiteralsAgainst ? unknown : known) with { SmartCasts = Uncertain(known.SmartCasts, joined) };
    }

    /// <summary>
    /// Gets how the code after two branches of a conditional begins, for each value of that. Branches are no tests (see <see cref="EndsOfBranch"/>).
    /// </summary>
    private ValueEnds Join(ValueEnds left, ValueEnds right)
        => !left.DependOnNull && !right.DependOnNull ? ValueEnds.Same(Join(left.End, right.End))
            : ValueEnds.Nullable(Join(left.End, right.End), Join(left.WhenNull, right.WhenNull), Join(left.WhenPresent, right.WhenPresent));

    /// <summary>
    /// Gets what is proved on one path where another one, of which it is not known whether it leaves, may arrive too: then only
    /// what is <paramref name="shared"/> holds. The type of a value for which that makes a difference is not known.
    /// </summary>
    private static SmartCasts Uncertain(SmartCasts proved, SmartCasts shared)
        => proved.Values
            .Where(value => proved.TypesOf(value).Any(known => !Contains(shared.TypesOf(value), known.Type)))
            .Aggregate(shared, (casts, value) => casts.With(value, proved.TypesOf(value).Add(new(TypeSymbol.Error, ProvedType.Declared))));

    /// <summary>
    /// Gets the names of the variables and properties about which <paramref name="code"/> proves something once it completes, without
    /// the parts that are bound and have recorded what they prove.
    /// </summary>
    private IEnumerable<string> NamesAssertedIn(SyntaxNode code, BindingContext context)
    {
        List<string> names = [];
        Stack<SyntaxNode> rest = new([code]);
        while (rest.TryPop(out var part))
        {
            if (_body.FindEnds(part) is not null)
                continue;

            // What is asserted not to be null counts too: the error that kept this code from being bound may be about null itself, and then the
            // ones after it don't wait.
            var tested = part switch
            {
                UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var value } => value,
                AsExpression { IsSafe: false, Expression: var value } => value,
                BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing, Left: var value } => value,
                _ => null,
            };
            var name = tested is null ? null : WithoutParentheses(tested) switch
            {
                IdentifierExpression identifier => identifier.Name,
                MemberAccessExpression member => member.Name,
                _ => null,
            };
            if (name is not null)
                names.Add(name);
            foreach (var child in part.Children)
                rest.Push(child);
        }

        return names;
    }

    /// <summary>
    /// How code ends.
    /// </summary>
    /// <param name="SmartCasts">What is proved there. After a jump, this is for the code that never runs.</param>
    /// <param name="Kind">Whether the code after it runs.</param>
    private readonly record struct PathEnd(SmartCasts SmartCasts, PathEndKind Kind)
    {
        /// <summary>
        /// Gets what was proved where the code begins, all of which holds at its end too, or <see langword="null"/> if that is not recorded.
        /// </summary>
        public SmartCasts? Before { get; init; }
    }

    /// <summary>
    /// How code ends for each value that it may have. Only a test proves something else where it is true than where it is false.
    /// </summary>
    /// <param name="End">How it ends, whatever the value is.</param>
    /// <param name="WhenNull">How it ends where it is null, which leaves if the expression is a receiver that never is.</param>
    /// <param name="WhenPresent">How it ends where it is not null.</param>
    /// <param name="WhenTrue">How it ends where it is true.</param>
    /// <param name="WhenFalse">How it ends where it is false.</param>
    private readonly record struct ValueEnds(PathEnd End, PathEnd WhenNull, PathEnd WhenPresent, PathEnd WhenTrue, PathEnd WhenFalse)
    {
        /// <summary>
        /// Gets whether it makes a difference if the value is null.
        /// </summary>
        public bool DependOnNull => WhenNull != WhenPresent;

        /// <summary>
        /// Gets whether these are the ends of a test (see <see cref="WithTest"/>).
        /// </summary>
        public bool IsTest => this != WithoutTest();

        /// <summary>
        /// Gets the ends of an expression that ends in <paramref name="end"/> for every value.
        /// </summary>
        public static ValueEnds Same(PathEnd end) => Nullable(end, end, end);

        /// <summary>
        /// Gets the ends of an expression that may be null and is no test.
        /// </summary>
        public static ValueEnds Nullable(PathEnd end, PathEnd whenNull, PathEnd whenPresent)
        {
            var either = end with { SmartCasts = whenPresent.SmartCasts };
            return new(end, whenNull, whenPresent, either, either);
        }

        /// <summary>
        /// Gets these ends for a test that proves <paramref name="whenTrue"/> or <paramref name="whenFalse"/>. The code after either result
        /// counts as code that may run, even if the operands always leave.
        /// </summary>
        public ValueEnds WithTest(SmartCasts whenTrue, SmartCasts whenFalse)
            => this with { WhenTrue = new(whenTrue, PathEndKind.Continues), WhenFalse = new(whenFalse, PathEndKind.Continues) };

        /// <summary>
        /// Gets these ends for the value of a branch. That is no test, on purpose: only <c>!</c>, <c>&amp;&amp;</c> and <c>||</c> combine tests.
        /// </summary>
        public ValueEnds WithoutTest() => Nullable(End, WhenNull, WhenPresent);

        /// <summary>
        /// Gets these ends after other code that ends as <paramref name="kind"/> says.
        /// </summary>
        public ValueEnds After(PathEndKind kind) => kind == PathEndKind.Continues ? this : Select(end => end with { Kind = Last(kind, end.Kind) });

        /// <summary>
        /// Gets what <paramref name="change"/> makes of each end.
        /// </summary>
        public ValueEnds Select(Func<PathEnd, PathEnd> change)
        {
            var changed = DependOnNull ? Nullable(change(End), change(WhenNull), change(WhenPresent)) : Same(change(End));
            return IsTest ? changed with { WhenTrue = change(WhenTrue), WhenFalse = change(WhenFalse) } : changed;
        }
    }

    /// <summary>
    /// Whether the code after other code runs.
    /// </summary>
    private enum PathEndKind
    {
        /// <summary>It may run.</summary>
        Continues,

        /// <summary>This is not known, because of an error that has been reported.</summary>
        Unknown,

        /// <summary>It never runs, because every path ends in a jump or in a loop without an end.</summary>
        Leaves,
    }
}
