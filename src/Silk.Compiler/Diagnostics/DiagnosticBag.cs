using System.Collections;
using System.Collections.Immutable;
using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Collects diagnostics during compilation.
/// </summary>
public sealed class DiagnosticBag : IEnumerable<Diagnostic>
{
    private readonly List<Diagnostic> _diagnostics = [];

    /// <summary>
    /// Gets whether the bag contains any error diagnostics.
    /// </summary>
    public bool HasErrors => _diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>Gets whether nobody reads the messages, only whether there are any. To look for notes would be wasted.</summary>
    internal bool AreDiscarded { get; init; }

    /// <summary>
    /// Gets the number of diagnostics in the bag.
    /// </summary>
    public int Count => _diagnostics.Count;

    /// <summary>
    /// Gets whether any diagnostic after the first <paramref name="count"/> is an error.
    /// </summary>
    internal bool HasErrorsAfter(int count) => _diagnostics.Skip(count).Any(static d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>
    /// Gets whether any diagnostic after the first <paramref name="count"/> is an error in <paramref name="span"/>.
    /// </summary>
    internal bool HasErrorsAfter(int count, TextSpan span)
        => _diagnostics.Skip(count).Any(d => d.Severity == DiagnosticSeverity.Error && span.Contains(d.Span));

    /// <summary>
    /// Reports a diagnostic and returns it.
    /// </summary>
    /// <param name="descriptor">The kind of diagnostic to report.</param>
    /// <param name="span">The source span the diagnostic applies to.</param>
    /// <param name="args">Arguments for the descriptor's message format.</param>
    /// <returns>The diagnostic that was added to the bag.</returns>
    internal Diagnostic Report(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
        => Report(descriptor, span, notes: [], args);

    /// <summary>
    /// Reports a diagnostic that points at further locations, and returns it.
    /// </summary>
    /// <param name="descriptor">The kind of diagnostic to report.</param>
    /// <param name="span">The source span the diagnostic applies to.</param>
    /// <param name="notes">The secondary locations the diagnostic refers to.</param>
    /// <param name="args">Arguments for the descriptor's message format.</param>
    /// <returns>The diagnostic that was added to the bag.</returns>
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
    /// Reports an error that <see cref="Diagnostic.IsAboutNull"/> and has no note that says so.
    /// </summary>
    /// <param name="descriptor">The kind of diagnostic to report.</param>
    /// <param name="span">The source span the diagnostic applies to.</param>
    /// <param name="notes">The secondary locations the diagnostic refers to.</param>
    /// <param name="args">Arguments for the descriptor's message format.</param>
    internal void ReportAboutNull(
        DiagnosticDescriptor descriptor,
        TextSpan span,
        ImmutableArray<DiagnosticNote> notes,
        params ReadOnlySpan<object> args)
        => _diagnostics.Add(new Diagnostic(descriptor, span, notes, args) { IsMarkedAboutNull = true });

    /// <summary>
    /// Adds <paramref name="note"/> to the first error after the first <paramref name="count"/> diagnostics, if there is one and it does not
    /// have the note yet.
    /// </summary>
    internal void AddNoteToErrorAfter(int count, DiagnosticNote note)
    {
        var index = _diagnostics.FindIndex(count, static d => d.Severity == DiagnosticSeverity.Error);
        if (index >= 0 && !_diagnostics[index].Notes.Contains(note))
            _diagnostics[index] = _diagnostics[index].With(note);
    }

    /// <summary>
    /// Adds <paramref name="note"/> to <paramref name="diagnostic"/>, if this bag has it.
    /// </summary>
    internal void AddNote(Diagnostic diagnostic, DiagnosticNote note)
    {
        var index = _diagnostics.IndexOf(diagnostic);
        if (index >= 0)
            _diagnostics[index] = diagnostic.With(note);
    }

    /// <summary>
    /// Adds <paramref name="diagnostic"/>, which another bag has.
    /// </summary>
    internal void Add(Diagnostic diagnostic) => _diagnostics.Add(diagnostic);

    /// <summary>
    /// Adds all diagnostics from another bag.
    /// </summary>
    internal void AddRange(DiagnosticBag other) => _diagnostics.AddRange(other._diagnostics);

    /// <summary>
    /// Adds the diagnostics from another bag that are not among <paramref name="excluded"/>.
    /// </summary>
    internal void AddRangeExcept(DiagnosticBag other, IReadOnlySet<Diagnostic> excluded)
        => _diagnostics.AddRange(other._diagnostics.Where(diagnostic => !excluded.Contains(diagnostic)));

    /// <summary>
    /// Removes the diagnostics that are among <paramref name="removed"/>.
    /// </summary>
    internal void Remove(IReadOnlySet<Diagnostic> removed) => _diagnostics.RemoveAll(removed.Contains);

    /// <summary>
    /// Removes every diagnostic after the first <paramref name="count"/>.
    /// </summary>
    internal void Truncate(int count) => _diagnostics.RemoveRange(count, _diagnostics.Count - count);

    /// <summary>
    /// Removes every diagnostic after the first <paramref name="count"/> that is about something in <paramref name="span"/>.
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
    /// Merges the diagnostics of two phases into one bag, ordered by where each starts in
    /// the source. Diagnostics that start at the same position keep the order they were
    /// reported in, <paramref name="first"/>'s before <paramref name="second"/>'s.
    /// </summary>
    internal static DiagnosticBag MergeInSourceOrder(DiagnosticBag first, DiagnosticBag second)
    {
        var merged = new DiagnosticBag();
        merged._diagnostics.AddRange(first._diagnostics.Concat(second._diagnostics).OrderBy(d => d.Span.Start));
        return merged;
    }

    /// <summary>
    /// Returns an enumerator over the diagnostics in the order they were reported.
    /// </summary>
    public IEnumerator<Diagnostic> GetEnumerator() => _diagnostics.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
