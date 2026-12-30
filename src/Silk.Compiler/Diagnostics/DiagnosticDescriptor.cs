using System.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// A kind of diagnostic that the compiler reports. The compiler declares all of them, and <see cref="Id"/> tells them
/// apart.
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

    /// <summary>Gets the ID, such as <c>SILK0001</c>.</summary>
    public string Id { get; }

    /// <summary>Gets a short name for the problem.</summary>
    public string Title { get; }

    /// <summary>Gets the message, with a placeholder such as <c>{0}</c> for each argument.</summary>
    public string MessageFormat { get; }

    /// <summary>Gets the message format, parsed only once.</summary>
    internal CompositeFormat CompositeMessageFormat { get; }

    /// <summary>Gets how serious the problem is.</summary>
    public DiagnosticSeverity Severity { get; }
}
