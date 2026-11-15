using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>
    /// Parses the infix form <paramref name="op"/> starts, with the parser at its first
    /// token and <paramref name="left"/> already parsed.
    /// </summary>
    internal delegate Expression InfixParse(Parser parser, Expression left, InfixOperator op, in ExpressionContext ctx);

    /// <summary>
    /// One row of the infix operator table: everything that may follow a complete
    /// expression and either continue it or end it.
    /// </summary>
    /// <param name="Tokens">The token kinds that spell the operator, written against each other.</param>
    /// <param name="Precedence">
    /// How tightly the operator binds. <see cref="Syntax.Precedence.None"/> marks a
    /// token sequence that ends the expression: an assignment operator or <c>-&gt;</c>.
    /// </param>
    /// <param name="Associativity">How operators of equal precedence group; unused when <paramref name="Parse"/> is <see langword="null"/>.</param>
    /// <param name="Parse">
    /// Parses the form; <see langword="null"/> exactly when <paramref name="Precedence"/>
    /// is <see cref="Syntax.Precedence.None"/>.
    /// </param>
    /// <param name="Assignment">The assignment operator the tokens spell, if any.</param>
    internal sealed record InfixOperator(
        ImmutableArray<TokenKind> Tokens,
        Precedence Precedence,
        Associativity Associativity,
        InfixParse? Parse,
        AssignmentOperatorInfo? Assignment = null)
    {
        /// <summary>
        /// The precedence the operand to the right of the operator is parsed at: equal
        /// operators on the right stop for a left-associative operator and nest for a
        /// right-associative one.
        /// </summary>
        public int RightOperandPrecedence =>
            Associativity == Associativity.Right ? (int)Precedence - 1 : (int)Precedence;
    }

    /// <summary>
    /// The arrow <c>-&gt;</c>, which ends the expression before it: a <c>when</c> entry's
    /// condition or a lambda's parameters. Declared before <see cref="InfixOperators"/>,
    /// which holds it.
    /// </summary>
    private static readonly InfixOperator Arrow = new([TokenKind.Minus, TokenKind.GreaterThan], Precedence.None, Associativity.Left, Parse: null);

    /// <summary>
    /// The infix operator table, keyed by first token kind. Each key's entries are
    /// ordered longest token sequence first, so the first entry that matches is the
    /// longest (<c>===</c> before <c>==</c> before <c>=</c>).
    /// </summary>
    internal static readonly FrozenDictionary<TokenKind, ImmutableArray<InfixOperator>> InfixOperators = BuildInfixOperators();

    /// <summary>
    /// The infix operator at the current token, or <see langword="null"/> when no
    /// entry's tokens appear here, each written against the next.
    /// </summary>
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
            Infix(Precedence.TypeCheck, static (Parser p, Expression left, InfixOperator _, in ExpressionContext _) => p.ParseIsExpression(left, negated: false), TokenKind.IsKeyword),
            Infix(Precedence.TypeCheck, static (Parser p, Expression left, InfixOperator _, in ExpressionContext _) => p.ParseIsExpression(left, negated: true), TokenKind.Bang, TokenKind.IsKeyword),
            Infix(Precedence.Containment, static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseInExpression(left, op, ctx), TokenKind.InKeyword),
            Infix(Precedence.Containment, static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseInExpression(left, op, ctx), TokenKind.Bang, TokenKind.InKeyword),

            Infix(Precedence.Range, static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseRangeExpression(left, op, ctx), TokenKind.Dot, TokenKind.Dot, TokenKind.Dot),
            Infix(Precedence.Range, static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseRangeExpression(left, op, ctx), TokenKind.Dot, TokenKind.Dot, TokenKind.LessThan),

            // The lexer forms '?.', '?:' and '?[' as single tokens, so a lone '?' always
            // starts a ternary.
            new([TokenKind.Question], Precedence.Ternary, Associativity.Right,
                static (Parser p, Expression left, InfixOperator op, in ExpressionContext ctx) => p.ParseTernaryExpression(left, op, ctx)),

            Arrow,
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

        // Assignments are statements, not expressions: their operators end the
        // expression, and statement parsing reads the assignment that follows.
        foreach (var assignment in AssignmentOperatorTable.ByKind.Values)
            entries.Add(new(assignment.TokenSequence, Precedence.None, Associativity.Left, Parse: null, assignment));

        return ByFirstTokenLongestFirst(entries, entry => entry.Tokens);
    }

    /// <summary>
    /// The prefix unary operators, keyed by first token kind and ordered longest token
    /// sequence first (<c>++</c> before <c>+</c>).
    /// </summary>
    private static readonly FrozenDictionary<TokenKind, ImmutableArray<UnaryOperatorInfo>> PrefixOperators =
        ByFirstTokenLongestFirst(UnaryOperatorTable.ByKind.Values.Where(unary => !unary.IsPostfix), unary => unary.TokenSequence);

    /// <summary>
    /// The prefix unary operator at the current token, or <see langword="null"/> when no
    /// operator's tokens appear here, each written against the next.
    /// </summary>
    private UnaryOperatorInfo? MatchPrefixOperator() => MatchLongest(PrefixOperators, static op => op.TokenSequence);

    /// <summary>
    /// The first of the current token's entries in <paramref name="table"/> whose tokens
    /// appear here, each written against the next; the entries are ordered longest
    /// first, so it is the longest match.
    /// </summary>
    private T? MatchLongest<T>(FrozenDictionary<TokenKind, ImmutableArray<T>> table, Func<T, ImmutableArray<TokenKind>> tokens)
        where T : class
    {
        if (!table.TryGetValue(Current.Kind, out var candidates))
            return null;

        foreach (var candidate in candidates)
        {
            if (CheckSequence(tokens(candidate).AsSpan()))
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

    /// <summary>
    /// Whether the current tokens spell <c>-&gt;</c>.
    /// </summary>
    private bool IsArrowNext() => ReferenceEquals(MatchInfixOperator(), Arrow);

    /// <summary>
    /// Whether the tokens <paramref name="offset"/> past the current one spell <c>-&gt;</c>,
    /// for lookahead past other tokens.
    /// </summary>
    private bool IsArrowAt(int offset) => CheckSequenceAt(offset, Arrow.Tokens.AsSpan());

    private static InfixOperator Infix(Precedence precedence, InfixParse parse, params ReadOnlySpan<TokenKind> tokens)
        => new([.. tokens], precedence, Associativity.Left, parse);
}
