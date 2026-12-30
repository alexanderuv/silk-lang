using System.Globalization;
using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Formats diagnostics as <c>path:line:column: severity: message</c>, with a line
/// <c>path:line:column: note: message</c> for each note.
/// </summary>
public static class DiagnosticFormatter
{
    /// <summary>Formats a diagnostic with its notes, with <c>\n</c> between the lines.</summary>
    public static string Format(Diagnostic diagnostic, SourceText source, string path)
        => string.Join('\n', FormatLines(diagnostic, source, path));

    /// <summary>
    /// Formats a diagnostic as a sequence of lines, so that a writer can end each with its own line ending.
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
