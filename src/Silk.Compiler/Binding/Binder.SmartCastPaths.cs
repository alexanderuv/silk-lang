using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// The paths through a body, as far as smart casts need them (rule 7.12.1): what is proved after a statement, where only the
/// paths that do not leave it with a jump arrive.
/// </summary>
internal sealed partial class Binder
{
    // How the jumps, conditionals, blocks and loops bound so far end. Any other code ends as its parts do.
    private readonly Dictionary<SyntaxNode, PathEnd> _ends = [];

    // The loops that a 'break', or a 'continue', that can be reached jumps out of, or to the condition of.
    private readonly HashSet<LoopTarget> _breaks = [];
    private readonly HashSet<LoopTarget> _continues = [];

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
    /// Gets how <paramref name="syntax"/>, bound in <paramref name="context"/>, ends: as its parts do that always run, one
    /// after the other.
    /// </summary>
    private PathEnd EndOf(SyntaxNode syntax, BindingContext context)
    {
        if (_ends.TryGetValue(syntax, out var known))
            return known;

        switch (syntax)
        {
            case ErrorExpression error:
                return new(context.SmartCasts.WithUnknown(NamesSkippedIn(error)), PathEndKind.Unknown);
            case BinaryExpression { Operator.Kind: BinaryOperatorKind.And or BinaryOperatorKind.Or } logical:
                var (left, right) = (EndOf(logical.Left, context), EndOf(logical.Right, context));
                return right.Kind == PathEndKind.Leaves ? WithoutRight(logical, left) : Join(left, InOrder(left, right));
            case BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing } coalesce:
                return WithSkippable(EndOf(coalesce.Left, context), [coalesce.Right]);
            case var _ when PartsOfSafeCall(syntax) is var (receiver, skippable):
                return WithSkippable(EndOf(receiver, context), skippable);
            default:
                return EndOfAll(syntax.Children, new(context.SmartCasts, PathEndKind.Continues));
        }

        PathEnd WithSkippable(PathEnd skipped, IEnumerable<SyntaxNode> parts) => Join(skipped, EndOfAll(parts, skipped));

        PathEnd EndOfAll(IEnumerable<SyntaxNode> parts, PathEnd end)
        {
            foreach (var part in parts)
                end = InOrder(end, EndOf(part, context));
            return end;
        }

        PathEnd InOrder(PathEnd first, PathEnd second)
            => new(Both(first.SmartCasts, second.SmartCasts, context.SmartCasts), Last(first.Kind, second.Kind));

        // A right operand that leaves is an error, but it leaves for one result of the left one.
        PathEnd WithoutRight(BinaryExpression logical, PathEnd left)
            => !_conditionOutcomes.TryGetValue(WithoutParentheses(logical.Left), out var outcomes) ? left
                : left with { SmartCasts = logical.Operator.Kind == BinaryOperatorKind.Or ? outcomes.WhenTrue : outcomes.WhenFalse };
    }

    /// <summary>
    /// Records that <paramref name="syntax"/>, in <paramref name="context"/>, is a jump, also if it has been reported.
    /// </summary>
    private void RecordJump(Expression syntax, BindingContext context) => _ends[syntax] = new(context.SmartCasts, PathEndKind.Leaves);

    /// <summary>
    /// Records that it is not known how <paramref name="syntax"/> in <paramref name="context"/> ends, because
    /// <paramref name="reported"/>, which is all that it consists of, has been reported: it may have been meant to leave, or
    /// calls a function that may never return. The code in a <c>try</c> is not bound yet, so what it proves is not known either.
    /// </summary>
    private void RecordUnknownEnd(SyntaxNode syntax, Expression reported, BindingContext context)
    {
        var end = reported is TryExpression ? new(context.SmartCasts.WithUnknown(NamesTestedIn(reported)), PathEndKind.Unknown) : EndOf(reported, context);
        _ends[syntax] = end with { Kind = Last(end.Kind, PathEndKind.Unknown) };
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
    /// Records how the loop <paramref name="syntax"/> in <paramref name="context"/> ends: if it <paramref name="neverEnds"/>
    /// without a <c>break</c>, only by one that jumps out of <paramref name="target"/>. What the loop proves does not hold after it yet.
    /// </summary>
    private void RecordLoop(Statement syntax, LoopTarget target, bool neverEnds, BindingContext context)
        => _ends[syntax] = new(context.SmartCasts, neverEnds && !_breaks.Contains(target) ? PathEndKind.Leaves : PathEndKind.Continues);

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
    /// what is <paramref name="shared"/> holds. The type of a variable for which that makes a difference is not known.
    /// </summary>
    private static SmartCasts Uncertain(SmartCasts proved, SmartCasts shared)
        => proved.Variables
            .Where(variable => proved.TypesOf(variable).Except(shared.TypesOf(variable)).Any())
            .Aggregate(proved, static (casts, variable) => casts.With(variable, casts.TypesOf(variable).Add(TypeSymbol.Error)));

    /// <summary>
    /// Gets the names in <paramref name="error"/>, code that the parser skipped, if it may test one, as in
    /// <c>if x == null return</c>.
    /// </summary>
    private static IEnumerable<string> NamesSkippedIn(ErrorExpression error)
        => error.SkippedTokens.Any(static token => token.Kind is TokenKind.NullKeyword or TokenKind.IsKeyword)
            ? error.SkippedTokens.Where(static token => token.Kind == TokenKind.Identifier).Select(static token => token.Value).OfType<string>()
            : [];

    /// <summary>
    /// Gets the names of the variables and properties that <paramref name="code"/>, which is not bound, tests.
    /// </summary>
    private static IEnumerable<string> NamesTestedIn(SyntaxNode code)
    {
        var tested = code switch
        {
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
        var inside = code.Children.SelectMany(NamesTestedIn);
        return name is null ? inside : inside.Prepend(name);
    }

    /// <summary>
    /// How code ends.
    /// </summary>
    /// <param name="SmartCasts">What is proved there. After a jump, this is for the code that never runs.</param>
    /// <param name="Kind">Whether the code after it runs.</param>
    private readonly record struct PathEnd(SmartCasts SmartCasts, PathEndKind Kind);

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
