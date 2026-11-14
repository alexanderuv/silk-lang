namespace Silk.Compiler.Text;

/// <summary>
/// Represents an immutable source text with line/column tracking.
/// </summary>
public sealed class SourceText
{
    private readonly int[] _lineStarts;

    private SourceText(string text, string fileName)
    {
        // Normalize line endings to LF
        Text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", "\n", StringComparison.Ordinal);
        FileName = fileName;
        _lineStarts = ComputeLineStarts(Text);
    }

    /// <summary>
    /// Gets the full text content.
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// Gets the file name (if any).
    /// </summary>
    public string FileName { get; }

    /// <summary>
    /// Gets the length of the source text.
    /// </summary>
    public int Length => Text.Length;

    /// <summary>
    /// Gets the character at the specified index.
    /// </summary>
    public char this[int index] => Text[index];

    /// <summary>
    /// Creates a SourceText from a string.
    /// </summary>
    public static SourceText From(string text, string fileName = "") => new(text, fileName);

    /// <summary>
    /// Gets the line and column (1-based) for a given offset.
    /// </summary>
    public (int Line, int Column) GetLineAndColumn(int offset)
    {
        var line = GetLineIndex(offset);
        var column = offset - _lineStarts[line];
        return (line + 1, column + 1);
    }

    /// <summary>
    /// Gets the text content of a span.
    /// </summary>
    public string GetText(TextSpan span) => Text.Substring(span.Start, span.Length);

    /// <summary>
    /// Gets the number of lines in the source text.
    /// </summary>
    public int LineCount => _lineStarts.Length;

    private int GetLineIndex(int offset)
    {
        var low = 0;
        var high = _lineStarts.Length - 1;

        while (low <= high)
        {
            var mid = low + (high - low) / 2;
            if (_lineStarts[mid] <= offset)
            {
                if (mid == _lineStarts.Length - 1 || _lineStarts[mid + 1] > offset)
                    return mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return 0;
    }

    private static int[] ComputeLineStarts(string text)
    {
        List<int> lineStarts = [0];

        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
                lineStarts.Add(i + 1);
        }

        return [.. lineStarts];
    }
}
