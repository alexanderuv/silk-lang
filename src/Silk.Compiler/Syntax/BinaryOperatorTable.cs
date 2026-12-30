using System.Collections.Frozen;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

internal static class BinaryOperatorTable
{
    private static readonly FrozenDictionary<BinaryOperatorKind, BinaryOperatorInfo> _byKind =
        BuildEntries().ToFrozenDictionary(entry => entry.Kind);

    public static IReadOnlyDictionary<BinaryOperatorKind, BinaryOperatorInfo> ByKind => _byKind;

    private static BinaryOperatorInfo[] BuildEntries() =>
        [
            Make(BinaryOperatorKind.Add,                Precedence.Additive,       Associativity.Left,  "+",   TokenKind.Plus),
            Make(BinaryOperatorKind.Subtract,           Precedence.Additive,       Associativity.Left,  "-",   TokenKind.Minus),
            Make(BinaryOperatorKind.Multiply,           Precedence.Multiplicative, Associativity.Left,  "*",   TokenKind.Star),
            Make(BinaryOperatorKind.Divide,             Precedence.Multiplicative, Associativity.Left,  "/",   TokenKind.Slash),
            Make(BinaryOperatorKind.Modulo,             Precedence.Multiplicative, Associativity.Left,  "%",   TokenKind.Percent),

            Make(BinaryOperatorKind.LessThan,           Precedence.Comparison,     Associativity.Left,  "<",   TokenKind.LessThan),
            Make(BinaryOperatorKind.LessThanOrEqual,    Precedence.Comparison,     Associativity.Left,  "<=",  TokenKind.LessThan,    TokenKind.Equals),
            Make(BinaryOperatorKind.GreaterThan,        Precedence.Comparison,     Associativity.Left,  ">",   TokenKind.GreaterThan),
            Make(BinaryOperatorKind.GreaterThanOrEqual, Precedence.Comparison,     Associativity.Left,  ">=",  TokenKind.GreaterThan, TokenKind.Equals),

            Make(BinaryOperatorKind.Equals,             Precedence.Equality,       Associativity.Left,  "==",  TokenKind.Equals, TokenKind.Equals),
            Make(BinaryOperatorKind.NotEquals,          Precedence.Equality,       Associativity.Left,  "!=",  TokenKind.Bang,   TokenKind.Equals),
            Make(BinaryOperatorKind.ReferenceEquals,    Precedence.Equality,       Associativity.Left,  "===", TokenKind.Equals, TokenKind.Equals, TokenKind.Equals),
            Make(BinaryOperatorKind.ReferenceNotEquals, Precedence.Equality,       Associativity.Left,  "!==", TokenKind.Bang,   TokenKind.Equals, TokenKind.Equals),

            Make(BinaryOperatorKind.And,                Precedence.Conjunction,    Associativity.Left,  "&&",  TokenKind.Ampersand, TokenKind.Ampersand),
            Make(BinaryOperatorKind.Or,                 Precedence.Disjunction,    Associativity.Left,  "||",  TokenKind.Pipe,      TokenKind.Pipe),

            Make(BinaryOperatorKind.NullCoalescing,     Precedence.NullCoalescing, Associativity.Right, "??",  TokenKind.QuestionQuestion),
        ];

    private static BinaryOperatorInfo Make(
        BinaryOperatorKind kind,
        Precedence precedence,
        Associativity associativity,
        string spelling,
        params ReadOnlySpan<TokenKind> tokenSequence)
        => new(kind, precedence, associativity, spelling, [.. tokenSequence]);
}
