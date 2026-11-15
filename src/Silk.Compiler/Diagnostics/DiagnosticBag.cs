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
    /// Adds all diagnostics from another bag.
    /// </summary>
    internal void AddRange(DiagnosticBag other) => _diagnostics.AddRange(other._diagnostics);

    /// <summary>
    /// Merges the diagnostics of two phases into one bag in source order. Each phase's
    /// diagnostics keep their order relative to each other, and at the same position
    /// <paramref name="first"/>'s come before <paramref name="second"/>'s.
    /// </summary>
    internal static DiagnosticBag MergeInSourceOrder(DiagnosticBag first, DiagnosticBag second)
    {
        var merged = new DiagnosticBag();
        var (a, b) = (first._diagnostics, second._diagnostics);
        int i = 0, j = 0;
        while (i < a.Count && j < b.Count)
            merged._diagnostics.Add(b[j].Span.Start < a[i].Span.Start ? b[j++] : a[i++]);

        merged._diagnostics.AddRange(a[i..]);
        merged._diagnostics.AddRange(b[j..]);
        return merged;
    }

    /// <summary>
    /// Returns an enumerator over the diagnostics in the order they were reported.
    /// </summary>
    public IEnumerator<Diagnostic> GetEnumerator() => _diagnostics.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
