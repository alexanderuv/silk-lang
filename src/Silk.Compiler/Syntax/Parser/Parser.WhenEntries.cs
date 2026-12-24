using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Where an entry of a <c>when</c> that starts with a <c>.</c> begins (rule 5.10.4).
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// The <see cref="BracketDepth"/> of the entry body being parsed, where the next line may start another
    /// entry, or <see langword="null"/> in no body. In any brackets of the body, the depth is another.
    /// </summary>
    private int? _entryBodyDepth;

    /// <summary>
    /// The number of brackets, braces, strings and interpolations open before each token.
    /// </summary>
    private int[]? _bracketDepths;

    /// <summary>
    /// The number of brackets, braces, strings and interpolations open before the current token.
    /// </summary>
    private int BracketDepth => (_bracketDepths ??= CountOpenBrackets())[Math.Min(_position, _tokens.Count - 1)];

    private int[] CountOpenBrackets()
    {
        var depths = new int[_tokens.Count];
        var depth = 0;
        foreach (var (i, token) in _tokens.Index())
        {
            depths[i] = depth;
            if (CloserOf(token.Kind) is not null)
                depth++;
            else if (IsCloser(token.Kind))
                depth--;
        }

        return depths;
    }

    private static bool IsCloser(TokenKind kind) => kind is TokenKind.CloseParen or TokenKind.CloseBracket
        or TokenKind.CloseBrace or TokenKind.StringEnd or TokenKind.InterpolationEnd;

    /// <summary>
    /// Parses with <paramref name="parse"/> where <see cref="_entryBodyDepth"/> is <paramref name="depth"/>.
    /// </summary>
    private T WithEntryBodyAt<T>(int? depth, Func<T> parse)
    {
        var outer = _entryBodyDepth;
        _entryBodyDepth = depth;
        try
        {
            return parse();
        }
        finally
        {
            _entryBodyDepth = outer;
        }
    }

    /// <summary>
    /// Whether the current token is the <c>.</c> of a member that starts the next <c>when</c> entry, as in
    /// <c>.Monday -> 1</c>: it starts a line after the body of an entry, and that line leads to a <c>-></c>
    /// outside any brackets and type arguments. A line that ends in a <c>,</c> goes on, and so does one whose
    /// <c>-></c> starts the next.
    /// </summary>
    private bool IsAtEntryWithLeadingDot()
    {
        if (!Check(TokenKind.Dot) || _entryBodyDepth is not { } depth || depth != BracketDepth || !IsAtStartOfLine())
            return false;

        var open = new Stack<TokenKind>();
        for (var offset = 1; ; offset++)
        {
            if (open.Count == 0)
            {
                offset = SkipTypeArguments(offset);
                if (IsArrowNext(offset))
                    return true;
                if (Peek(offset).Kind == TokenKind.Semicolon || (IsAtStartOfLine(offset) && Peek(offset - 1).Kind != TokenKind.Comma))
                    return false;
            }

            var kind = Peek(offset).Kind;
            if (CloserOf(kind) is { } closer)
                open.Push(closer);
            else if (open.TryPeek(out var awaited) && awaited == kind)
                open.Pop();
            else if (kind == TokenKind.EndOfFile || (IsCloser(kind) && kind != TokenKind.StringEnd))
                return false;
        }
    }

    /// <summary>
    /// Gets the offset past the type arguments that start at <paramref name="offset"/>, or
    /// <paramref name="offset"/> if none do.
    /// </summary>
    private int SkipTypeArguments(int offset)
    {
        if (Peek(offset).Kind != TokenKind.LessThan || !IsAttachedToPrevious(offset))
            return offset;

        _position += offset;
        var length = PeekPastTypeArguments();
        _position -= offset;
        return offset + (length ?? 0);
    }
}
