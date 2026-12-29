using System.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Describes a type of diagnostic with its code, message format, and severity.
/// Every instance is declared by the compiler; a consumer tells diagnostics apart by <see cref="Id"/>.
/// </summary>
public sealed class DiagnosticDescriptor
{
    internal DiagnosticDescriptor(string id, string title, string messageFormat, DiagnosticSeverity severity)
    {
        Id = id;
        Title = title;
        MessageFormat = messageFormat;
        CompositeMessageFormat = CompositeFormat.Parse(messageFormat);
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
    /// Gets <see cref="MessageFormat"/> parsed once, so each diagnostic's message is formatted without reparsing it.
    /// </summary>
    internal CompositeFormat CompositeMessageFormat { get; }

    /// <summary>
    /// Gets the severity of this diagnostic type.
    /// </summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>
    /// Gets whether every diagnostic of this type <see cref="Diagnostic.IsAboutNull"/>.
    /// </summary>
    internal bool IsAboutNull { get; init; }
}
