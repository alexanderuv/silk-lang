using System.Collections.Immutable;
using System.Globalization;
using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Represents a diagnostic message at a specific location.
/// </summary>
public sealed class Diagnostic
{
    private readonly object[] _messageArgs;

    internal Diagnostic(
        DiagnosticDescriptor descriptor,
        TextSpan span,
        ImmutableArray<DiagnosticNote> notes,
        params ReadOnlySpan<object> messageArgs)
    {
        Descriptor = descriptor;
        Span = span;
        Notes = notes;
        _messageArgs = [.. messageArgs];
    }

    /// <summary>
    /// Creates this diagnostic with <paramref name="note"/> after its other notes.
    /// </summary>
    internal Diagnostic With(DiagnosticNote note) => Copy(Notes.Add(note), _messageArgs);

    /// <summary>
    /// Creates this diagnostic as one that <see cref="IsCausedByNull"/>, and that may follow from another error or not.
    /// </summary>
    internal Diagnostic AsCausedByNull(bool mayFollowFromAnother)
        => new(Descriptor, Span, Notes, _messageArgs) { IsCausedByNull = true, MayFollowFromAnother = mayFollowFromAnother };

    /// <summary>
    /// Creates this diagnostic with <paramref name="value"/> as the argument at <paramref name="index"/> of its message.
    /// </summary>
    internal Diagnostic WithArgument(int index, object value)
        => Copy(Notes, [.. _messageArgs[..index], value, .. _messageArgs[(index + 1)..]]);

    private Diagnostic Copy(ImmutableArray<DiagnosticNote> notes, object[] messageArgs)
        => new(Descriptor, Span, notes, messageArgs) { IsCausedByNull = IsCausedByNull, MayFollowFromAnother = MayFollowFromAnother };

    /// <summary>
    /// Gets whether this is an error that there would not be if a value were not null.
    /// </summary>
    internal bool IsCausedByNull { get; private init; }

    /// <summary>
    /// Gets whether another error may be the only reason for this one, which is then left out of the result. While the program is bound, it counts
    /// as any other.
    /// </summary>
    internal bool MayFollowFromAnother { get; private init; }

    /// <summary>
    /// Gets the descriptor for this diagnostic.
    /// </summary>
    public DiagnosticDescriptor Descriptor { get; }

    /// <summary>
    /// Gets the location span of this diagnostic.
    /// </summary>
    public TextSpan Span { get; }

    /// <summary>
    /// Gets the secondary locations this diagnostic refers to, in the order they are reported.
    /// </summary>
    public ImmutableArray<DiagnosticNote> Notes { get; }

    /// <summary>
    /// Gets the formatted message.
    /// </summary>
    public string Message => string.Format(CultureInfo.InvariantCulture, Descriptor.CompositeMessageFormat, _messageArgs);

    /// <summary>
    /// Gets the severity of this diagnostic.
    /// </summary>
    public DiagnosticSeverity Severity => Descriptor.Severity;

    /// <summary>
    /// Formats the diagnostic as <c>ID: message</c>, for example <c>SILK0001: message</c>.
    /// </summary>
    public override string ToString() => $"{Descriptor.Id}: {Message}";
}
