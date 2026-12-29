using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Where an entry of a <c>when</c> that starts with a <c>.</c> begins.
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// The entry body being parsed, where the next line may start another entry, or <see langword="null"/> in no body.
    /// </summary>
    private EntryBody? _entryBody;

    /// <summary>
    /// A body of an entry that is no block.
    /// </summary>
    /// <param name="depth">Its <see cref="TokenCursor.BracketDepth"/>. In any brackets of the body, the depth is another.</param>
    private sealed class EntryBody(int depth)
    {
        public int Depth { get; } = depth;

        /// <summary>
        /// The tokens that <see cref="LeadsToArrow"/> last read, and its answer.
        /// </summary>
        public (int Start, int End, bool LeadsToArrow) LastScan { get; set; }
    }

    /// <summary>
    /// Parses with <paramref name="parse"/> where <see cref="_entryBody"/> is <paramref name="body"/>.
    /// </summary>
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
    /// Whether the current token is the <c>.</c> of a member that starts the next <c>when</c> entry, as in
    /// <c>.Monday -> 1</c>: it starts a line after the body of an entry, and that line leads to a <c>-></c>
    /// (<see cref="LeadsToArrow"/>).
    /// </summary>
    private bool IsAtEntryWithLeadingDot()
        => Check(TokenKind.Dot) && _entryBody is { } body && body.Depth == _tokens.BracketDepth && IsAtStartOfLine() && LeadsToArrow(body);

    /// <summary>
    /// Whether the line of the current token, which is in <paramref name="body"/> and not in brackets of it, leads to a
    /// <c>-></c> outside any type arguments and closed brackets. A bracket that nothing closes hides no <c>-></c>. The line goes
    /// on after a <c>,</c> at its end, and to a <c>-></c> that starts the next one.
    /// </summary>
    /// <remarks>
    /// Tokens that were already read from an earlier one have the same answer. Every operator that may end at a <c>.</c>
    /// asks about it, and so does every <c>.</c> in a <c>&lt;…&gt;</c> that is read past as type arguments but parsed as comparisons.
    /// </remarks>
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
    /// The offset of the <c>-></c> that the conditions of an entry at the current token lead to,
    /// or of the token that ends them without one.
    /// </summary>
    private int PeekPastConditions()
    {
        for (var offset = 0; ; offset = _tokens.PeekPastBrackets(offset))
        {
            offset = SkipTypeArguments(offset);
            var kind = Peek(offset).Kind;
            if (IsArrowNext(offset)
                || kind is TokenKind.Semicolon or TokenKind.EndOfFile
                || BracketPairs.IsCloser(kind)
                || (offset > 0 && IsAtStartOfLine(offset) && Peek(offset - 1).Kind != TokenKind.Comma))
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
