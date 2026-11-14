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

    /// <summary>
    /// Gets the number of diagnostics in the bag.
    /// </summary>
    public int Count => _diagnostics.Count;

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
    /// Removes the diagnostics reported after the first <paramref name="count"/>, so a
    /// speculative parse can be undone.
    /// </summary>
    internal void Truncate(int count) => _diagnostics.RemoveRange(count, _diagnostics.Count - count);

    /// <summary>
    /// Gets whether every diagnostic reported after the first <paramref name="count"/>
    /// is of kind <paramref name="descriptor"/> (true when there are none).
    /// </summary>
    internal bool OnlySince(int count, DiagnosticDescriptor descriptor)
    {
        for (var i = count; i < _diagnostics.Count; i++)
        {
            if (_diagnostics[i].Descriptor != descriptor)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Adds all diagnostics from another bag.
    /// </summary>
    internal void AddRange(DiagnosticBag other) => _diagnostics.AddRange(other._diagnostics);

    /// <summary>
    /// Returns an enumerator over the diagnostics in the order they were reported.
    /// </summary>
    public IEnumerator<Diagnostic> GetEnumerator() => _diagnostics.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
