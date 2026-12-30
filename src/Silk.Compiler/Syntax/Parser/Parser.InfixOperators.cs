using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>Parses the rest of an infix form, from the first token of <paramref name="op"/> on.</summary>
    internal delegate Expression InfixParse(Parser parser, Expression left, InfixOperator op, in ExpressionContext ctx);

    /// <summary>Something that may follow a complete expression, and continues or ends it.</summary>
    /// <param name="Precedence">
    /// <see cref="Syntax.Precedence.None"/> if it ends the expression, as an assignment operator and <c>-&gt;</c> do.
    /// </param>
    /// <param name="Parse">Parses the form, or <see langword="null"/> if it ends the expression.</param>
    internal sealed record InfixOperator(
        ImmutableArray<TokenKind> Tokens,
        Precedence Precedence,
        Associativity Associativity,
        InfixParse? Parse,
        AssignmentOperatorInfo? Assignment = null)
    {
        /// <summary>
        /// The precedence that the right operand is parsed at. For a right-associative operator it is lower, so that an
        /// equal operator belongs to the operand.
        /// </summary>
        public int RightOperandPrecedence =>
            Associativity == Associativity.Right ? (int)Precedence - 1 : (int)Precedence;
    }

    /// <summary>
    /// The <c>-&gt;</c>, which ends the expression before it. It is declared before <see cref="InfixOperators"/>, which
    /// holds it.
    /// </summary>
    private static readonly InfixOperator ArrowOperator = new([TokenKind.Minus, TokenKind.GreaterThan], Precedence.None, Associativity.Left, Parse: null);

    /// <summary>
    /// The infix operators by their first token, the longest first: <c>===</c> before <c>==</c> before <c>=</c>.
    /// </summary>
    internal static readonly FrozenDictionary<TokenKind, ImmutableArray<InfixOperator>> InfixOperators = BuildInfixOperators();

    private InfixOperator? MatchInfixOperator() => MatchLongest(InfixOperators, static op => op.Tokens);

    private static FrozenDictionary<TokenKind, ImmutableArray<InfixOperator>> BuildInfixOperators()
    {
        List<InfixOperator> entries =
        [
            Infix(Precedence.Call, static (Parser p, Expression left, InfixOperator _, in ExpressionContext ctx) => p.ParseMemberAccess(left, ctx), TokenKind.Dot),
            Infix(Precedence.Call, static (Parser p, Expression left, InfixOperator _, in ExpressionContext ctx) => p.ParseMemberAccess(left, ctx), TokenKind.QuestionDot),
            Infix(Precedence.Call, static (Parser p, Expression left, InfixOperator _, in ExpressionContext ctx) => p.ParseCallExpression(left, ctx), TokenKind.OpenParen),
            Infix(Precedence.Call, static (Parser p, Expression left, InfixOperator _, in ExpressionContext ctx) => p.ParseIndexExpression(left, ctx), TokenKind.OpenBracket),
            Infix(Precedence.Call, static (Parser p, Expression left, InfixOperator _, in ExpressionContext ctx) => p.ParseIndexExpression(left, ctx), TokenKind.QuestionOpenBracket),

            Infix(Precedence.TypeCast, static (Parser p, Expression left, InfixOperator _, in ExpressionContext _) => p.ParseAsExpression(left), TokenKind.AsKeyword),
            Infix(Precedence.TypeCheck, static (Parser p, Expression left, InfixOperator _, in ExpressionContext ctx) => p.ParseIsExpression(left, negated: false, ctx), TokenKind.IsKeyword),
            Infix(Precedence.TypeCheck, static (Parser p, Expression left, InfixOperator _, in ExpressionContext ctx) => p.ParseIsExpression(left, negated: true, ctx), TokenKind.Bang, TokenKind.IsKeyword),
            Infix(Precedence.Containment, static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseInExpression(left, op, ctx), TokenKind.InKeyword),
            Infix(Precedence.Containment, static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseInExpression(left, op, ctx), TokenKind.Bang, TokenKind.InKeyword),

            Infix(Precedence.Range, static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseRangeExpression(left, op, ctx), TokenKind.Dot, TokenKind.Dot, TokenKind.Dot),
            Infix(Precedence.Range, static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseRangeExpression(left, op, ctx), TokenKind.Dot, TokenKind.Dot, TokenKind.LessThan),

            // The lexer reads '?.', '??' and '?[' as one token, so a lone '?' always starts a ternary.
            new([TokenKind.Question], Precedence.Ternary, Associativity.Right,
                static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseTernaryExpression(left, op, ctx)),

            ArrowOperator,
        ];

        foreach (var unary in UnaryOperatorTable.ByKind.Values.Where(unary => unary.IsPostfix))
        {
            entries.Add(new(unary.TokenSequence, Precedence.Postfix, Associativity.Left,
                (Parser p, Expression left, InfixOperator op, in ExpressionContext _) => p.ParsePostfixUnary(unary.Kind, left, op)));
        }

        foreach (var binary in BinaryOperatorTable.ByKind.Values)
        {
            entries.Add(new(binary.TokenSequence, binary.Precedence, binary.Associativity,
                (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseBinaryExpression(left, binary.Kind, op, ctx)));
        }

        // An assignment is a statement, so its operator ends the expression.
        foreach (var assignment in AssignmentOperatorTable.ByKind.Values)
            entries.Add(new(assignment.TokenSequence, Precedence.None, Associativity.Left, Parse: null, assignment));

        return ByFirstTokenLongestFirst(entries, entry => entry.Tokens);
    }

    /// <summary>The prefix operators by their first token, the longest first: <c>++</c> before <c>+</c>.</summary>
    private static readonly FrozenDictionary<TokenKind, ImmutableArray<UnaryOperatorInfo>> PrefixOperators =
        ByFirstTokenLongestFirst(UnaryOperatorTable.ByKind.Values.Where(unary => !unary.IsPostfix), unary => unary.TokenSequence);

    private UnaryOperatorInfo? MatchPrefixOperator() => MatchLongest(PrefixOperators, static op => op.TokenSequence);

    /// <summary>Finds the first entry whose tokens are here, each written against the next.</summary>
    private T? MatchLongest<T>(FrozenDictionary<TokenKind, ImmutableArray<T>> table, Func<T, ImmutableArray<TokenKind>> tokens)
        where T : class
    {
        if (!table.TryGetValue(Current.Kind, out var candidates))
            return null;

        foreach (var candidate in candidates)
        {
            if (_tokens.IsAtSequence(tokens(candidate).AsSpan()))
                return candidate;
        }

        return null;
    }

    private static FrozenDictionary<TokenKind, ImmutableArray<T>> ByFirstTokenLongestFirst<T>(
        IEnumerable<T> entries, Func<T, ImmutableArray<TokenKind>> tokens)
        => entries
            .GroupBy(entry => tokens(entry)[0])
            .ToFrozenDictionary(
                group => group.Key,
                group => group.OrderByDescending(entry => tokens(entry).Length).ToImmutableArray());

    private bool IsArrowNext(int offset = 0) => _tokens.IsAtSequence(ArrowOperator.Tokens.AsSpan(), offset);

    private static InfixOperator Infix(Precedence precedence, InfixParse parse, params ReadOnlySpan<TokenKind> tokens)
        => new([.. tokens], precedence, Associativity.Left, parse);
}
