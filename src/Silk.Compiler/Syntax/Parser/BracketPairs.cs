using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Which brackets, braces, strings and interpolations of a file close which. Braces, strings and interpolations hold their
/// parentheses and brackets: one that is not closed in them stays open, and none closes one outside. A closer also ends
/// the unclosed openers inside its own pair, and one without an opener closes nothing.
/// </summary>
internal sealed class BracketPairs
{
    private readonly int?[] _closers;
    private readonly int[] _depths;

    public BracketPairs(ImmutableArray<Token> tokens)
    {
        _closers = new int?[tokens.Length];
        _depths = new int[tokens.Length];
        var open = new Stack<Opener>();
        Dictionary<TokenKind, int> holders = [];
        var brackets = default(OpenBrackets);
        foreach (var (i, token) in tokens.Index())
        {
            _depths[i] = open.Count;
            if (CloserOf(token.Kind) is { } awaited)
            {
                open.Push(new Opener(i, awaited, brackets));
                brackets = awaited switch
                {
                    TokenKind.CloseParen => brackets with { Parentheses = brackets.Parentheses + 1 },
                    TokenKind.CloseBracket => brackets with { Squares = brackets.Squares + 1 },
                    _ => default,
                };
                if (IsHolderEnd(awaited))
                    holders[awaited] = holders.GetValueOrDefault(awaited) + 1;
                continue;
            }

            // The openers are walked only for a closer that one of them awaits, so that the time stays linear.
            var isAwaited = token.Kind switch
            {
                TokenKind.CloseParen => brackets.Parentheses > 0,
                TokenKind.CloseBracket => brackets.Squares > 0,
                var kind => IsHolderEnd(kind) && holders.GetValueOrDefault(kind) > 0,
            };
            HasUnmatchedBrace |= !isAwaited && token.Kind == TokenKind.CloseBrace;
            while (isAwaited)
            {
                var opener = open.Pop();
                brackets = opener.Around;
                if (IsHolderEnd(opener.Closer))
                    holders[opener.Closer]--;
                if (opener.Closer != token.Kind)
                {
                    HasUnmatchedBrace |= opener.Closer == TokenKind.CloseBrace;
                    continue;
                }

                _closers[opener.Position] = i;
                break;
            }
        }

        HasUnmatchedBrace |= holders.GetValueOrDefault(TokenKind.CloseBrace) > 0;
    }

    /// <summary>
    /// Gets whether a <c>{</c> is not closed, or a <c>}</c> closes nothing.
    /// </summary>
    public bool HasUnmatchedBrace { get; }

    /// <summary>
    /// Gets the number of openers before the token at <paramref name="position"/> that are open there.
    /// </summary>
    public int DepthAt(int position) => _depths[position];

    /// <summary>
    /// Gets the position after the token at <paramref name="position"/>, or after its closer if it is an opener that is closed.
    /// </summary>
    public int After(int position) => (_closers[position] ?? position) + 1;

    /// <summary>
    /// Gets the token that closes <paramref name="kind"/>, or <see langword="null"/> if it is no opener.
    /// </summary>
    private static TokenKind? CloserOf(TokenKind kind) => kind switch
    {
        TokenKind.OpenParen => TokenKind.CloseParen,
        TokenKind.OpenBracket or TokenKind.QuestionOpenBracket => TokenKind.CloseBracket,
        TokenKind.OpenBrace => TokenKind.CloseBrace,
        TokenKind.StringStart => TokenKind.StringEnd,
        TokenKind.InterpolationStart => TokenKind.InterpolationEnd,
        _ => null,
    };

    /// <summary>
    /// Gets whether <paramref name="kind"/> closes an opener.
    /// </summary>
    public static bool IsCloser(TokenKind kind) => kind is TokenKind.CloseParen or TokenKind.CloseBracket || IsHolderEnd(kind);

    private static bool IsHolderEnd(TokenKind kind) => kind is TokenKind.CloseBrace or TokenKind.StringEnd or TokenKind.InterpolationEnd;

    /// <summary>
    /// The number of parentheses and square brackets open in the innermost holder.
    /// </summary>
    private readonly record struct OpenBrackets(int Parentheses, int Squares);

    private readonly record struct Opener(int Position, TokenKind Closer, OpenBrackets Around);
}
