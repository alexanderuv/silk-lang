using System.Collections.Frozen;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Canonical metadata for Silk's binary operators.
/// </summary>
/// <remarks>
/// <para>
/// All consumers — parser, pretty-printer, formatters, linters — read precedence,
/// associativity, and canonical spelling from this table. The single source of truth
/// prevents drift between the parser's understanding of an operator and downstream
/// tooling's.
/// </para>
/// <para>
/// The <see cref="BinaryOperatorInfo.Spelling"/> field is the canonical textual form
/// of each operator (e.g. <c>==</c>, <c>&amp;&amp;</c>, <c>??</c>). Source-faithful
/// spelling lives on <see cref="BinaryOperator.Tokens"/> in the AST.
/// </para>
/// <para>
/// Precedence and associativity reflect the Silk language specification (see
/// <c>grammar/silk.ebnf</c>). Changes to these values are language-level changes,
/// communicated in language release notes — not compiler API change logs.
/// </para>
/// </remarks>
internal static class BinaryOperatorTable
{
    private static readonly FrozenDictionary<BinaryOperatorKind, BinaryOperatorInfo> _byKind =
        BuildEntries().ToFrozenDictionary(entry => entry.Kind);

    /// <summary>
    /// Lookup of operator metadata by <see cref="BinaryOperatorKind"/>.
    /// Every value in the enum is present exactly once.
    /// </summary>
    public static IReadOnlyDictionary<BinaryOperatorKind, BinaryOperatorInfo> ByKind => _byKind;

    private static BinaryOperatorInfo[] BuildEntries() =>
        [
            // Arithmetic
            Make(BinaryOperatorKind.Add,                Precedence.Additive,       Associativity.Left,  "+",   TokenKind.Plus),
            Make(BinaryOperatorKind.Subtract,           Precedence.Additive,       Associativity.Left,  "-",   TokenKind.Minus),
            Make(BinaryOperatorKind.Multiply,           Precedence.Multiplicative, Associativity.Left,  "*",   TokenKind.Star),
            Make(BinaryOperatorKind.Divide,             Precedence.Multiplicative, Associativity.Left,  "/",   TokenKind.Slash),
            Make(BinaryOperatorKind.Modulo,             Precedence.Multiplicative, Associativity.Left,  "%",   TokenKind.Percent),

            // Comparison
            Make(BinaryOperatorKind.LessThan,           Precedence.Comparison,     Associativity.Left,  "<",   TokenKind.LessThan),
            Make(BinaryOperatorKind.LessThanOrEqual,    Precedence.Comparison,     Associativity.Left,  "<=",  TokenKind.LessThan,    TokenKind.Equals),
            Make(BinaryOperatorKind.GreaterThan,        Precedence.Comparison,     Associativity.Left,  ">",   TokenKind.GreaterThan),
            Make(BinaryOperatorKind.GreaterThanOrEqual, Precedence.Comparison,     Associativity.Left,  ">=",  TokenKind.GreaterThan, TokenKind.Equals),

            // Equality
            Make(BinaryOperatorKind.Equals,             Precedence.Equality,       Associativity.Left,  "==",  TokenKind.Equals, TokenKind.Equals),
            Make(BinaryOperatorKind.NotEquals,          Precedence.Equality,       Associativity.Left,  "!=",  TokenKind.Bang,   TokenKind.Equals),
            Make(BinaryOperatorKind.ReferenceEquals,    Precedence.Equality,       Associativity.Left,  "===", TokenKind.Equals, TokenKind.Equals, TokenKind.Equals),
            Make(BinaryOperatorKind.ReferenceNotEquals, Precedence.Equality,       Associativity.Left,  "!==", TokenKind.Bang,   TokenKind.Equals, TokenKind.Equals),

            // Logical
            Make(BinaryOperatorKind.And,                Precedence.Conjunction,    Associativity.Left,  "&&",  TokenKind.Ampersand, TokenKind.Ampersand),
            Make(BinaryOperatorKind.Or,                 Precedence.Disjunction,    Associativity.Left,  "||",  TokenKind.Pipe,      TokenKind.Pipe),

            // Null coalescing (right-associative)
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
