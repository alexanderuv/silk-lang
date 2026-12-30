using System.Collections;
using System.Collections.Immutable;
using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>Collects diagnostics in the order they are reported.</summary>
public sealed class DiagnosticBag : IEnumerable<Diagnostic>
{
    private readonly List<Diagnostic> _diagnostics = [];

    /// <summary>Gets whether any of them is an error.</summary>
    public bool HasErrors => _diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>Gets whether nobody reads the messages, only whether there are any. To look for notes would be wasted.</summary>
    internal bool AreDiscarded { get; init; }

    /// <summary>Gets how many there are.</summary>
    public int Count => _diagnostics.Count;

    internal bool HasErrorsAfter(int count) => _diagnostics.Skip(count).Any(static d => d.Severity == DiagnosticSeverity.Error);

    internal bool HasErrorsAfter(int count, TextSpan span)
        => _diagnostics.Skip(count).Any(d => d.Severity == DiagnosticSeverity.Error && span.Contains(d.Span));

    internal Diagnostic Report(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
        => Report(descriptor, span, notes: [], args);

    internal Diagnostic Report(
        DiagnosticDescriptor descriptor,
        TextSpan span,
        ImmutableArray<DiagnosticNote> notes,
        params ReadOnlySpan<object> args)
    {
        var diagnostic = new Diagnostic(descriptor, span, notes, args);
        _diagnostics.Add(diagnostic);
        return diagnostic;
    }

    /// <summary>
    /// Reports an error for which <see cref="Diagnostic.IsAboutNull"/> holds, and whose notes don't say so.
    /// </summary>
    internal void ReportAboutNull(
        DiagnosticDescriptor descriptor,
        TextSpan span,
        ImmutableArray<DiagnosticNote> notes,
        params ReadOnlySpan<object> args)
        => _diagnostics.Add(new Diagnostic(descriptor, span, notes, args) { IsMarkedAboutNull = true });

    /// <summary>
    /// Adds a note to the first error after the first <paramref name="count"/> diagnostics, if there is one and it
    /// doesn't have the note yet.
    /// </summary>
    internal void AddNoteToErrorAfter(int count, DiagnosticNote note)
    {
        var index = _diagnostics.FindIndex(count, static d => d.Severity == DiagnosticSeverity.Error);
        if (index >= 0 && !_diagnostics[index].Notes.Contains(note))
            _diagnostics[index] = _diagnostics[index].With(note);
    }

    /// <summary>Adds a note to a diagnostic, if this bag has it.</summary>
    internal void AddNote(Diagnostic diagnostic, DiagnosticNote note)
    {
        var index = _diagnostics.IndexOf(diagnostic);
        if (index >= 0)
            _diagnostics[index] = diagnostic.With(note);
    }

    internal void Add(Diagnostic diagnostic) => _diagnostics.Add(diagnostic);

    internal void AddRange(DiagnosticBag other) => _diagnostics.AddRange(other._diagnostics);

    internal void AddRangeExcept(DiagnosticBag other, IReadOnlySet<Diagnostic> excluded)
        => _diagnostics.AddRange(other._diagnostics.Where(diagnostic => !excluded.Contains(diagnostic)));

    internal void Remove(IReadOnlySet<Diagnostic> removed) => _diagnostics.RemoveAll(removed.Contains);

    /// <summary>Removes every diagnostic after the first <paramref name="count"/>.</summary>
    internal void Truncate(int count) => _diagnostics.RemoveRange(count, _diagnostics.Count - count);

    /// <summary>
    /// Removes the diagnostics after the first <paramref name="count"/> that are in <paramref name="span"/>.
    /// </summary>
    internal void RemoveIn(TextSpan span, int count)
    {
        for (var i = _diagnostics.Count - 1; i >= count; i--)
        {
            if (span.Contains(_diagnostics[i].Span))
                _diagnostics.RemoveAt(i);
        }
    }

    /// <summary>
    /// Merges the diagnostics of two phases in source order. Where two start at the same position, that of
    /// <paramref name="first"/> comes first.
    /// </summary>
    internal static DiagnosticBag MergeInSourceOrder(DiagnosticBag first, DiagnosticBag second)
    {
        var merged = new DiagnosticBag();
        merged._diagnostics.AddRange(first._diagnostics.Concat(second._diagnostics).OrderBy(d => d.Span.Start));
        return merged;
    }

    /// <summary>Returns the diagnostics in the order they were reported.</summary>
    public IEnumerator<Diagnostic> GetEnumerator() => _diagnostics.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
