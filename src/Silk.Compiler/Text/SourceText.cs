namespace Silk.Compiler.Text;

/// <summary>The text of a source file. Every line ends with <c>\n</c>, however the file ends them.</summary>
public sealed class SourceText
{
    private readonly int[] _lineStarts;

    private SourceText(string text, string fileName)
    {
        Text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", "\n", StringComparison.Ordinal);
        FileName = fileName;
        _lineStarts = ComputeLineStarts(Text);
    }

    /// <summary>Gets the whole text.</summary>
    public string Text { get; }

    /// <summary>Gets the name of the file, or an empty string.</summary>
    public string FileName { get; }

    /// <summary>Gets the number of characters.</summary>
    public int Length => Text.Length;

    /// <summary>Gets the character at an offset.</summary>
    public char this[int index] => Text[index];

    /// <summary>Creates the text of a source file.</summary>
    public static SourceText From(string text, string fileName = "") => new(text, fileName);

    /// <summary>Gets the line and the column of an offset, both from 1 on.</summary>
    public (int Line, int Column) GetLineAndColumn(int offset)
    {
        var line = GetLineIndex(offset);
        var column = offset - _lineStarts[line];
        return (line + 1, column + 1);
    }

    /// <summary>Gets the part of the text that a span covers.</summary>
    public string GetText(TextSpan span) => Text[span.Start..span.End];

    /// <summary>Gets the number of lines.</summary>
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
