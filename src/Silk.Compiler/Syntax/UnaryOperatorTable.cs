using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

internal sealed record UnaryOperatorInfo(UnaryOperatorKind Kind, string Spelling, bool IsPostfix, ImmutableArray<TokenKind> TokenSequence);

internal static class UnaryOperatorTable
{
    private static readonly FrozenDictionary<UnaryOperatorKind, UnaryOperatorInfo> _byKind = new UnaryOperatorInfo[]
    {
        Make(UnaryOperatorKind.Plus,             "+",  isPostfix: false, TokenKind.Plus),
        Make(UnaryOperatorKind.Minus,            "-",  isPostfix: false, TokenKind.Minus),
        Make(UnaryOperatorKind.Not,              "!",  isPostfix: false, TokenKind.Bang),
        Make(UnaryOperatorKind.PrefixIncrement,  "++", isPostfix: false, TokenKind.Plus, TokenKind.Plus),
        Make(UnaryOperatorKind.PrefixDecrement,  "--", isPostfix: false, TokenKind.Minus, TokenKind.Minus),
        Make(UnaryOperatorKind.PostfixIncrement, "++", isPostfix: true,  TokenKind.Plus, TokenKind.Plus),
        Make(UnaryOperatorKind.PostfixDecrement, "--", isPostfix: true,  TokenKind.Minus, TokenKind.Minus),
        Make(UnaryOperatorKind.NotNull,          "!!", isPostfix: true,  TokenKind.Bang, TokenKind.Bang),
    }.ToFrozenDictionary(entry => entry.Kind);

    public static IReadOnlyDictionary<UnaryOperatorKind, UnaryOperatorInfo> ByKind => _byKind;

    private static UnaryOperatorInfo Make(UnaryOperatorKind kind, string spelling, bool isPostfix, params ReadOnlySpan<TokenKind> tokenSequence)
        => new(kind, spelling, isPostfix, [.. tokenSequence]);
}
