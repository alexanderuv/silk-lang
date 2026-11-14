using System.Globalization;
using System.Text;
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
    /// line of its own.
    /// </summary>
    public static string Format(Diagnostic diagnostic, SourceText source, string path)
    {
        var severity = diagnostic.Severity.ToString().ToLowerInvariant();
        var text = new StringBuilder(FormatLine(source, path, diagnostic.Span, severity, diagnostic.Message));
        foreach (var note in diagnostic.Notes)
            text.Append('\n').Append(FormatLine(source, path, note.Span, "note", note.Message));

        return text.ToString();
    }

    private static string FormatLine(SourceText source, string path, TextSpan span, string severity, string message)
    {
        var (line, column) = source.GetLineAndColumn(span.Start);
        return string.Create(CultureInfo.InvariantCulture, $"{path}:{line}:{column}: {severity}: {message}");
    }
}
