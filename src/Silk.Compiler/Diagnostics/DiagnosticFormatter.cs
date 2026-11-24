using System.Globalization;
using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Formats diagnostics as <c>path:line:column: severity: message</c>, followed by a
/// <c>path:line:column: note: message</c> line for each of its notes.
/// </summary>
public static class DiagnosticFormatter
{
    /// <summary>
    /// Formats <paramref name="diagnostic"/> with the 1-based line and column of
    /// the start of its span in <paramref name="source"/>, and each of its notes on a
    /// line of its own, the lines separated by <c>\n</c>.
    /// </summary>
    public static string Format(Diagnostic diagnostic, SourceText source, string path)
        => string.Join('\n', FormatLines(diagnostic, source, path));

    /// <summary>
    /// Formats <paramref name="diagnostic"/> as <see cref="Format"/> does, one line per
    /// element: the diagnostic's own line, then a line for each of its notes, so a writer
    /// can end each line with its own line ending.
    /// </summary>
    public static IEnumerable<string> FormatLines(Diagnostic diagnostic, SourceText source, string path)
    {
        yield return FormatLine(source, path, diagnostic.Span, diagnostic.Severity.ToString().ToLowerInvariant(), diagnostic.Message);
        foreach (var note in diagnostic.Notes)
            yield return FormatLine(source, path, note.Span, "note", note.Message);
    }

    private static string FormatLine(SourceText source, string path, TextSpan span, string severity, string message)
    {
        var (line, column) = source.GetLineAndColumn(span.Start);
        return string.Create(CultureInfo.InvariantCulture, $"{path}:{line}:{column}: {severity}: {message}");
    }
}
