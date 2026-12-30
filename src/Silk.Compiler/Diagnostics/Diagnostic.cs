using System.Collections.Immutable;
using System.Globalization;
using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>A message of the compiler about a place in the source.</summary>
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

    /// <summary>Creates this diagnostic with a note after its other ones.</summary>
    internal Diagnostic With(DiagnosticNote note) => new(Descriptor, Span, Notes.Add(note), _messageArgs) { IsMarkedAboutNull = IsMarkedAboutNull };

    /// <summary>Creates this diagnostic with another argument in its message.</summary>
    internal Diagnostic WithArgument(int index, object value)
        => new(Descriptor, Span, Notes, [.. _messageArgs[..index], value, .. _messageArgs[(index + 1)..]]) { IsMarkedAboutNull = IsMarkedAboutNull };

    /// <summary>Gets whether this is an error that there would not be if a value were not null.</summary>
    internal bool IsAboutNull => IsMarkedAboutNull || Notes.Any(static note => note.IsAboutNull);

    internal bool IsMarkedAboutNull { get; init; }

    /// <summary>Gets the kind of diagnostic that this is.</summary>
    public DiagnosticDescriptor Descriptor { get; }

    /// <summary>Gets where it is in the source.</summary>
    public TextSpan Span { get; }

    /// <summary>Gets the other places that it refers to.</summary>
    public ImmutableArray<DiagnosticNote> Notes { get; }

    /// <summary>Gets the message with its arguments filled in.</summary>
    public string Message => string.Format(CultureInfo.InvariantCulture, Descriptor.CompositeMessageFormat, _messageArgs);

    /// <summary>Gets how serious it is.</summary>
    public DiagnosticSeverity Severity => Descriptor.Severity;

    /// <summary>Returns the ID and the message, such as <c>SILK0001: message</c>.</summary>
    public override string ToString() => $"{Descriptor.Id}: {Message}";
}
