using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Another place that a <see cref="Diagnostic"/> refers to, such as a previous declaration or a candidate of an
/// overloaded call.
/// </summary>
/// <param name="Span">Where it is in the source.</param>
/// <param name="Message">What it says about that place.</param>
public sealed record DiagnosticNote(TextSpan Span, string Message)
{
    /// <summary>Gets whether this says that a value may be null, which is all that is wrong.</summary>
    internal bool IsAboutNull { get; init; }

    /// <summary>Gets whether both notes say the same about the same place.</summary>
    public bool Equals(DiagnosticNote? other) => other is not null && Span == other.Span && Message == other.Message;

    public override int GetHashCode() => HashCode.Combine(Span, Message);
}
