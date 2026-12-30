using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>Finds where an entry of a <c>when</c> that starts with a <c>.</c> begins.</summary>
internal sealed partial class Parser
{
    /// <summary>
    /// The entry body being parsed, where the next line may start another entry, or <see langword="null"/> in no body.
    /// </summary>
    private EntryBody? _entryBody;

    /// <summary>The body of an entry, unless it is a block.</summary>
    /// <param name="depth">
    /// How many brackets are open where the body starts. In any brackets of the body, there are more.
    /// </param>
    private sealed class EntryBody(int depth)
    {
        public int Depth { get; } = depth;

        /// <summary>The tokens that <see cref="LeadsToArrow"/> last read, and its answer.</summary>
        public (int Start, int End, bool LeadsToArrow) LastScan { get; set; }
    }

    /// <summary>Calls <paramref name="parse"/> while <see cref="_entryBody"/> is <paramref name="body"/>.</summary>
    private T WithEntryBody<T>(EntryBody? body, Func<T> parse)
    {
        var outer = _entryBody;
        _entryBody = body;
        try
        {
            return parse();
        }
        finally
        {
            _entryBody = outer;
        }
    }

    /// <summary>
    /// Whether the <c>.</c> starts the next entry of a <c>when</c>, as in <c>.Monday -> 1</c>, and doesn't continue the
    /// body before it.
    /// </summary>
    private bool IsAtEntryWithLeadingDot()
        => Check(TokenKind.Dot) && _entryBody is { } body && body.Depth == _tokens.BracketDepth && IsAtStartOfLine() && LeadsToArrow(body);

    /// <summary>
    /// Whether an arrow follows on this line, or on the next one after a <c>,</c>. The answer is kept for the tokens
    /// that were read, because every <c>.</c> on the line asks.
    /// </summary>
    private bool LeadsToArrow(EntryBody body)
    {
        var start = _tokens.Position;
        if (start < body.LastScan.Start || start >= body.LastScan.End)
        {
            var end = PeekPastConditions();
            body.LastScan = (start, start + end, IsArrowNext(end));
        }

        return body.LastScan.LeadsToArrow;
    }

    /// <summary>
    /// Finds the offset of the arrow after the conditions of an entry, or of the token that ends them without one.
    /// </summary>
    private int PeekPastConditions()
    {
        for (var offset = 0; ; offset = _tokens.PeekPastBrackets(offset))
        {
            offset = SkipTypeArguments(offset);
            var kind = Peek(offset).Kind;
            // The arrow is looked for first, because it may also start the next line.
            if (IsArrowNext(offset)
                || kind is TokenKind.Semicolon or TokenKind.EndOfFile
                || BracketPairs.IsCloser(kind)
                || (offset > 0 && IsAtStartOfLine(offset) && Peek(offset - 1).Kind != TokenKind.Comma))
                return offset;
        }
    }

    /// <summary>
    /// Gets the offset past the type arguments at <paramref name="offset"/>, or <paramref name="offset"/> if there are
    /// none.
    /// </summary>
    private int SkipTypeArguments(int offset)
        => Peek(offset).Kind == TokenKind.LessThan && IsAttachedToPrevious(offset) ? PeekPastTypeArguments(offset) ?? offset : offset;
}
