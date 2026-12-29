using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Where an entry of a <c>when</c> that starts with a <c>.</c> begins.
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// The <see cref="TokenCursor.BracketDepth"/> of the entry body being parsed, where the next line may start another
    /// entry, or <see langword="null"/> in no body. In any brackets of the body, the depth is another.
    /// </summary>
    private int? _entryBodyDepth;

    /// <summary>
    /// The tokens that <see cref="LeadsToArrow"/> last read, the <see cref="TokenCursor.BracketDepth"/> of the first, and its answer.
    /// </summary>
    private (int Start, int End, int Depth, bool LeadsToArrow) _entryScan;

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
        => Check(TokenKind.Dot) && _entryBodyDepth is { } depth && depth == _tokens.BracketDepth && IsAtStartOfLine() && LeadsToArrow();

    /// <summary>
    /// Whether the line of the current token leads from it to a <c>-></c> outside any brackets
    /// and type arguments. It goes on after a <c>,</c> at its end, and to a <c>-></c> that starts the next line.
    /// Tokens that were already read from an earlier one have the same answer (<see cref="_entryScan"/>).
    /// </summary>
    private bool LeadsToArrow()
    {
        var (start, depth) = (_tokens.Position, _tokens.BracketDepth);
        if (start < _entryScan.Start || start >= _entryScan.End || depth != _entryScan.Depth)
        {
            var end = PeekPastConditions();
            _entryScan = (start, start + end, depth, IsArrowNext(end));
        }

        return _entryScan.LeadsToArrow;
    }

    /// <summary>
    /// The offset of the <c>-></c> that the conditions of an entry at the current token lead to,
    /// or of the token that ends them without one.
    /// </summary>
    private int PeekPastConditions()
    {
        var open = new Stack<TokenKind>();
        for (var offset = 0; ; offset++)
        {
            if (open.Count == 0)
            {
                offset = SkipTypeArguments(offset);
                if (IsArrowNext(offset)
                    || Peek(offset).Kind == TokenKind.Semicolon
                    || (offset > 0 && IsAtStartOfLine(offset) && Peek(offset - 1).Kind != TokenKind.Comma))
                    return offset;
            }

            var kind = Peek(offset).Kind;
            if (BracketPairs.CloserOf(kind) is { } closer)
                open.Push(closer);
            else if (open.TryPeek(out var awaited) && awaited == kind)
                open.Pop();
            else if (kind == TokenKind.EndOfFile || BracketPairs.IsCloser(kind))
                return offset;
        }
    }

    /// <summary>
    /// Gets the offset past the type arguments that start at <paramref name="offset"/>, or
    /// <paramref name="offset"/> if none do.
    /// </summary>
    private int SkipTypeArguments(int offset)
        => Peek(offset).Kind == TokenKind.LessThan && IsAttachedToPrevious(offset) ? PeekPastTypeArguments(offset) ?? offset : offset;
}
