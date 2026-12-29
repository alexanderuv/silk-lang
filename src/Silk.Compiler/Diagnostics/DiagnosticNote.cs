using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// A secondary location attached to a <see cref="Diagnostic"/>, such as a previous
/// declaration or one of the candidates of an overloaded call.
/// </summary>
/// <param name="Span">The source span the note points at.</param>
/// <param name="Message">What the note says about that location.</param>
public sealed record DiagnosticNote(TextSpan Span, string Message)
{
    /// <summary>
    /// Gets whether this says that a value may be null, which is all that is wrong (see <see cref="Diagnostic.IsAboutNull"/>).
    /// </summary>
    internal bool IsAboutNull { get; init; }

    /// <summary>
    /// Gets whether <paramref name="other"/> says the same at the same location.
    /// </summary>
    /// <param name="other">The note to compare with.</param>
    /// <returns><see langword="true"/> if both notes have the same span and message.</returns>
    public bool Equals(DiagnosticNote? other) => other is not null && Span == other.Span && Message == other.Message;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Span, Message);
}
