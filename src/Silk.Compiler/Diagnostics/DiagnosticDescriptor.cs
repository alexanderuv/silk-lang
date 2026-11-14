namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Describes a type of diagnostic with its code, message format, and severity.
/// Every instance is declared in <see cref="DiagnosticDescriptors"/>.
/// </summary>
public sealed class DiagnosticDescriptor
{
    internal DiagnosticDescriptor(string id, string title, string messageFormat, DiagnosticSeverity severity)
    {
        Id = id;
        Title = title;
        MessageFormat = messageFormat;
        Severity = severity;
    }

    /// <summary>
    /// Gets the diagnostic ID (e.g., <c>SILK0001</c>).
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the diagnostic title.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets the message format string.
    /// </summary>
    public string MessageFormat { get; }

    /// <summary>
    /// Gets the severity of this diagnostic type.
    /// </summary>
    public DiagnosticSeverity Severity { get; }
}
