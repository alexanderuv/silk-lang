using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Binding;

/// <summary>
/// The paths through a body, as far as smart casts need them (rule 7.12.1): what is proved after a statement, where only the
/// paths that do not leave it with a jump arrive.
/// </summary>
internal sealed partial class Binder
{
    // How the code bound so far ends, for each jump, conditional, block and loop, and for each expression that has an error or
    // proves something. Any other expression proves nothing.
    private readonly Dictionary<SyntaxNode, PathEnd> _ends = [];

    // The jumps out of, and to the condition of, each loop bound so far.
    private readonly Dictionary<LoopTarget, LoopJumps> _loopJumps = [];

    /// <summary>
    /// Gets the context of code that runs after <paramref name="syntax"/>, bound in <paramref name="context"/>.
    /// </summary>
    private BindingContext After(SyntaxNode syntax, BindingContext context) => After(EndOf(syntax, context), context);

    /// <summary>
    /// Gets the context of code that runs after code in <paramref name="context"/> that ends in <paramref name="end"/>. Code
    /// after a jump never runs, and is bound as if it did.
    /// </summary>
    private static BindingContext After(PathEnd end, BindingContext context)
        => end.SmartCasts == context.SmartCasts && end.Kind != PathEndKind.Leaves
            ? context
            : context with { SmartCasts = end.SmartCasts, IsReachable = context.IsReachable && end.Kind != PathEndKind.Leaves };

    /// <summary>
    /// Gets how <paramref name="syntax"/>, bound in <paramref name="context"/>, ends.
    /// </summary>
    private PathEnd EndOf(SyntaxNode syntax, BindingContext context)
        => _ends.TryGetValue(syntax, out var known) ? known
            : syntax is ErrorExpression error ? new(context.SmartCasts.WithUnknown(NamesSkippedIn(error)), PathEndKind.Unknown)
            : syntax is Expression or TypeSyntax or DeclarationStatement ? new(context.SmartCasts, PathEndKind.Continues)
            : EndOfParts(syntax, context);

    /// <summary>
    /// Gets how <paramref name="syntax"/>, bound in <paramref name="context"/>, ends: as its parts do that always run, one
    /// after the other.
    /// </summary>
    private PathEnd EndOfParts(SyntaxNode syntax, BindingContext context)
    {
        var start = new PathEnd(context.SmartCasts, PathEndKind.Continues);
        switch (syntax)
        {
            // The right operand runs for one result of the left one, also if it is a jump, which is an error.
            case BinaryExpression { Operator.Kind: BinaryOperatorKind.And or BinaryOperatorKind.Or } logical:
                var isAnd = logical.Operator.Kind == BinaryOperatorKind.And;
                var left = EndOf(logical.Left, context);
                var right = EndOf(logical.Right, After(logical.Left, isAnd, context));
                return Join(
                    left with { SmartCasts = After(logical.Left, !isAnd, context).SmartCasts },
                    right with { Kind = Last(left.Kind, right.Kind) });
            case var _ when PartsOfSafeCall(syntax) is var (receiver, skippable):
                var skipped = EndOf(receiver, context);
                return Join(skipped, EndOfAll(skippable, skipped, context));
            default:
                return EndOfAll(syntax.Children, start, context);
        }
    }

    /// <summary>
    /// Gets how <paramref name="parts"/>, bound in <paramref name="context"/> or in one after it, end that run one after the
    /// other, after code that ends in <paramref name="end"/>.
    /// </summary>
    private PathEnd EndOfAll(IEnumerable<SyntaxNode> parts, PathEnd end, BindingContext context)
    {
        foreach (var part in parts)
        {
            var next = EndOf(part, context);
            end = new(Both(end.SmartCasts, next.SmartCasts, context.SmartCasts), Last(end.Kind, next.Kind));
        }

        return end;
    }

    /// <summary>
    /// Gets the context of the value that is assigned to <paramref name="target"/>, bound in <paramref name="context"/>. In a
    /// safe call, it is evaluated only after all parts of the target.
    /// </summary>
    private BindingContext AfterTarget(Expression target, BindingContext context)
        => PartsOfSafeCall(target) is var (receiver, arguments)
            ? After(EndOfAll(arguments, EndOf(receiver, context), context), context)
            : After(target, context);

    /// <summary>
    /// Records how <paramref name="syntax"/>, bound in <paramref name="context"/> as a value of <paramref name="type"/>, ends,
    /// unless it is a conditional, a block or a <c>??</c>, which record that themselves. This is done for each expression as it is bound, so
    /// that the parts of its parts are not looked at again.
    /// </summary>
    private void RecordEnd(Expression syntax, TypeSymbol type, BindingContext context)
    {
        switch (syntax)
        {
            case IfExpression or TernaryExpression or WhenExpression or BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing }:
                return;
            case ReturnExpression or BreakExpression or ContinueExpression or ThrowExpression:
                _ends[syntax] = new(context.SmartCasts, PathEndKind.Leaves);
                return;
        }

        ForgetUnknownEnd(syntax, context);

        // An assertion proves the same whatever it is, and what a condition proves depends on its result.
        var isAssertion = syntax is UnaryExpression { Kind: UnaryOperatorKind.NotNull } or AsExpression;
        var end = isAssertion && _conditionOutcomes.TryGetValue(syntax, out var proved) ? new(proved.WhenTrue, EndOfParts(syntax, context).Kind)
            : EndOfParts(syntax, context);
        if (type == TypeSymbol.Error)
        {
            end = end with { SmartCasts = end.SmartCasts.WithUnknown(syntax.Children.SelectMany(part => NamesTestedIn(part, onlyAssertions: syntax is not TryExpression))) };

            // It may call a function that never returns. The code in a 'try' is not bound yet.
            if (syntax is CallExpression or TryExpression)
                end = MayLeave(syntax, end, context);
        }

        if (isAssertion || type == TypeSymbol.Error || end.Kind != PathEndKind.Continues || end.SmartCasts != context.SmartCasts)
            _ends[syntax] = end;
    }

    /// <summary>
    /// Records how <paramref name="range"/>, whose bounds are bound in <paramref name="context"/>, ends, also for
    /// <paramref name="written"/>, which may have parentheses around it.
    /// </summary>
    private void RecordRange(Expression written, RangeExpression range, BindingContext context) => _ends[written] = _ends[range] = EndOfParts(range, context);

    /// <summary>
    /// Records that it is not known how <paramref name="syntax"/> in <paramref name="context"/> ends, because
    /// <paramref name="reported"/>, which is all that it consists of, has been reported: it may have been meant to leave.
    /// </summary>
    private void RecordUnknownEnd(Statement syntax, Expression reported, BindingContext context)
        => _ends[syntax] = MayLeave(syntax, EndOf(reported, context), context);

    /// <summary>
    /// Returns <paramref name="end"/>, that of <paramref name="syntax"/> in <paramref name="context"/>, as one of which it is not
    /// known whether it leaves, by a jump out of the loop around it for example.
    /// </summary>
    private PathEnd MayLeave(SyntaxNode syntax, PathEnd end, BindingContext context)
    {
        if (!context.Loops.IsEmpty && context.IsReachable)
            _loopJumps[context.Loops.Peek()].Unknown[syntax] = end.SmartCasts;
        return end with { Kind = Last(end.Kind, PathEndKind.Unknown) };
    }

    /// <summary>
    /// Removes what is recorded about the end of <paramref name="syntax"/> in <paramref name="context"/>: it may have had an error only
    /// in a trial binding, where less is known.
    /// </summary>
    private void ForgetUnknownEnd(SyntaxNode syntax, BindingContext context)
    {
        _ends.Remove(syntax);
        if (!context.Loops.IsEmpty)
            _loopJumps[context.Loops.Peek()].Unknown.Remove(syntax);
    }

    /// <summary>
    /// Records what <paramref name="syntax"/>, a <c>??</c> in <paramref name="context"/>, proves: its <paramref name="left"/> value
    /// is not null after it if the <paramref name="right"/> one leaves (rule 7.12.1).
    /// </summary>
    private void RecordCoalesce(BinaryExpression syntax, FlexibleValue left, FlexibleValue right, BindingContext context)
    {
        var present = EndOf(syntax.Left, context);
        var other = EndOf(syntax.Right, After(present, context));
        other = other with { Kind = Last(present.Kind, right.Type == TypeSymbol.Error ? Last(other.Kind, PathEndKind.Unknown) : other.Kind) };
        if (left is SettledValue { Expression: { Type: NullableTypeSymbol { UnderlyingType: var type } } value } && FindTested(syntax.Left, value, After(present, context)) is { } tested)
            present = present with { SmartCasts = tested.With(type) };
        _ends[syntax] = Join(present, other);
    }

    /// <summary>
    /// Gets how two parts end that run one after the other.
    /// </summary>
    private static PathEndKind Last(PathEndKind first, PathEndKind second) => (PathEndKind)Math.Max((int)first, (int)second);

    /// <summary>
    /// Records how the conditional <paramref name="syntax"/> ends: where the ends of its <paramref name="branches"/> meet, unless
    /// <paramref name="start"/>, that of its condition or subject, is no end that they run after.
    /// </summary>
    private void RecordConditional(Expression syntax, PathEndKind start, params IEnumerable<PathEnd> branches)
    {
        var end = branches.Aggregate(Join);
        _ends[syntax] = start == PathEndKind.Continues ? end : end with { Kind = start };
    }

    /// <summary>
    /// Gets how a branch in <paramref name="context"/> ends that the program does not have: it does nothing, unless the
    /// conditional needs it, which has been reported.
    /// </summary>
    private static PathEnd EndOfMissing(BindingContext context, bool isNeeded)
        => new(context.SmartCasts, isNeeded ? PathEndKind.Unknown : PathEndKind.Continues);

    /// <summary>
    /// Records how the loop <paramref name="syntax"/> ends: where its condition is false, in <paramref name="end"/>, and where a
    /// <c>break</c> jumps out of <paramref name="target"/>.
    /// </summary>
    private void RecordLoop(Statement syntax, LoopTarget target, PathEnd end) => _ends[syntax] = WithJumps(end, _loopJumps[target].Breaks, target);

    /// <summary>
    /// Gets how the code begins that runs after <paramref name="end"/> and after each of <paramref name="jumps"/>, which belong to
    /// <paramref name="loop"/>. If nothing leads there, code with an error in the loop may have been meant to.
    /// </summary>
    private PathEnd WithJumps(PathEnd end, Dictionary<SyntaxNode, SmartCasts> jumps, LoopTarget loop)
    {
        end = jumps.Values.Aggregate(end, (joined, proved) => Join(joined, new(proved, PathEndKind.Continues)));
        return end.Kind == PathEndKind.Leaves
            ? _loopJumps[loop].Unknown.Values.Aggregate(end, (joined, proved) => Join(joined, new(proved, PathEndKind.Unknown)))
            : end;
    }

    /// <summary>
    /// Gets how the code after two paths begins, where those that do not leave meet.
    /// </summary>
    private PathEnd Join(PathEnd left, PathEnd right)
    {
        if (left.Kind != right.Kind && (left.Kind == PathEndKind.Leaves || right.Kind == PathEndKind.Leaves))
            return left.Kind == PathEndKind.Leaves ? right : left;

        var joined = Join(left.SmartCasts, right.SmartCasts);
        return (left.Kind, right.Kind) switch
        {
            (PathEndKind.Unknown, PathEndKind.Continues) => right with { SmartCasts = Uncertain(right.SmartCasts, joined) },
            (PathEndKind.Continues, PathEndKind.Unknown) => left with { SmartCasts = Uncertain(left.SmartCasts, joined) },
            _ => left with { SmartCasts = joined },
        };
    }

    /// <summary>
    /// Gets what is proved on one path where another one, of which it is not known whether it leaves, may arrive too: then only
    /// what is <paramref name="shared"/> holds. The type of a value for which that makes a difference is not known.
    /// </summary>
    private static SmartCasts Uncertain(SmartCasts proved, SmartCasts shared)
        => proved.Values
            .Where(value => proved.TypesOf(value).Except(shared.TypesOf(value)).Any())
            .Aggregate(proved, static (casts, value) => casts.With(value, casts.TypesOf(value).Add(TypeSymbol.Error)));

    /// <summary>
    /// Gets the names in <paramref name="error"/>, code that the parser skipped, if it may test one, as in
    /// <c>if x == null return</c>.
    /// </summary>
    private static IEnumerable<string> NamesSkippedIn(ErrorExpression error)
        => error.SkippedTokens.Any(static token => token.Kind is TokenKind.NullKeyword or TokenKind.IsKeyword or TokenKind.AsKeyword or TokenKind.Bang or TokenKind.QuestionQuestion)
            ? error.SkippedTokens.Where(static token => token.Kind == TokenKind.Identifier).Select(static token => token.Value).OfType<string>()
            : [];

    /// <summary>
    /// Gets the names of the variables and properties that <paramref name="code"/> tests, or only of those about which it proves
    /// something once it completes, without the parts that are bound and have recorded what they prove.
    /// </summary>
    private IEnumerable<string> NamesTestedIn(SyntaxNode code, bool onlyAssertions)
    {
        List<string> names = [];
        Stack<SyntaxNode> rest = new([code]);
        while (rest.TryPop(out var part))
        {
            if (_ends.ContainsKey(part))
                continue;

            var tested = part switch
            {
                UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var value } => value,
                AsExpression { IsSafe: false, Expression: var value } => value,
                BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing, Left: var value } => value,
                _ when onlyAssertions => null,
                BinaryExpression { Left: LiteralExpression { Kind: LiteralKind.Null }, Right: var value } => value,
                BinaryExpression { Right: LiteralExpression { Kind: LiteralKind.Null }, Left: var value } => value,
                IsExpression { Expression: var value } => value,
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
            if (part is ErrorExpression error)
                names.AddRange(NamesSkippedIn(error));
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
    private readonly record struct PathEnd(SmartCasts SmartCasts, PathEndKind Kind);

    /// <summary>
    /// The jumps in a loop that can be reached, each with what is proved there. What a trial binding found is replaced by the
    /// binding after it.
    /// </summary>
    private sealed class LoopJumps
    {
        /// <summary>
        /// Gets each <c>break</c> out of the loop.
        /// </summary>
        public Dictionary<SyntaxNode, SmartCasts> Breaks { get; } = [];

        /// <summary>
        /// Gets each <c>continue</c> of the loop.
        /// </summary>
        public Dictionary<SyntaxNode, SmartCasts> Continues { get; } = [];

        /// <summary>
        /// Gets the code with an error that may have been meant to be one of these.
        /// </summary>
        public Dictionary<SyntaxNode, SmartCasts> Unknown { get; } = [];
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
