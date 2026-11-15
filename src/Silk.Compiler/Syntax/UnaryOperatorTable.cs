using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Canonical metadata for a single unary operator.
/// </summary>
/// <param name="Kind">The operator's kind.</param>
/// <param name="Spelling">The canonical textual form of the operator.</param>
/// <param name="TokenSequence">The token kinds that spell the operator, in order.</param>
internal sealed record UnaryOperatorInfo(UnaryOperatorKind Kind, string Spelling, ImmutableArray<TokenKind> TokenSequence)
{
    /// <summary>Whether the operator follows its operand (<c>x++</c>) rather than preceding it (<c>-x</c>).</summary>
    public bool IsPostfix => Kind is UnaryOperatorKind.PostfixIncrement or UnaryOperatorKind.PostfixDecrement or UnaryOperatorKind.NotNull;
}

/// <summary>
/// Canonical metadata for Silk's unary operators: the parser reads their token
/// sequences, and the binder reads their spellings for diagnostics.
/// </summary>
internal static class UnaryOperatorTable
{
    private static readonly FrozenDictionary<UnaryOperatorKind, UnaryOperatorInfo> _byKind = new UnaryOperatorInfo[]
    {
        Make(UnaryOperatorKind.Plus,             "+",  TokenKind.Plus),
        Make(UnaryOperatorKind.Minus,            "-",  TokenKind.Minus),
        Make(UnaryOperatorKind.Not,              "!",  TokenKind.Bang),
        Make(UnaryOperatorKind.PrefixIncrement,  "++", TokenKind.Plus, TokenKind.Plus),
        Make(UnaryOperatorKind.PrefixDecrement,  "--", TokenKind.Minus, TokenKind.Minus),
        Make(UnaryOperatorKind.PostfixIncrement, "++", TokenKind.Plus, TokenKind.Plus),
        Make(UnaryOperatorKind.PostfixDecrement, "--", TokenKind.Minus, TokenKind.Minus),
        Make(UnaryOperatorKind.NotNull,          "!!", TokenKind.Bang, TokenKind.Bang),
    }.ToFrozenDictionary(entry => entry.Kind);

    /// <summary>
    /// Lookup of operator metadata by <see cref="UnaryOperatorKind"/>.
    /// Every value in the enum is present exactly once.
    /// </summary>
    public static IReadOnlyDictionary<UnaryOperatorKind, UnaryOperatorInfo> ByKind => _byKind;

    private static UnaryOperatorInfo Make(UnaryOperatorKind kind, string spelling, params ReadOnlySpan<TokenKind> tokenSequence)
        => new(kind, spelling, [.. tokenSequence]);
}
