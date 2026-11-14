using System.Globalization;
using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Formats diagnostics as <c>path:line:column: severity: message</c>.
/// </summary>
public static class DiagnosticFormatter
{
    /// <summary>
    /// Formats <paramref name="diagnostic"/> with the 1-based line and column of
    /// the start of its span in <paramref name="source"/>.
    /// </summary>
    public static string Format(Diagnostic diagnostic, SourceText source, string path)
    {
        var (line, column) = source.GetLineAndColumn(diagnostic.Span.Start);
        var severity = diagnostic.Severity.ToString().ToLowerInvariant();
        return string.Create(CultureInfo.InvariantCulture, $"{path}:{line}:{column}: {severity}: {diagnostic.Message}");
    }
}
