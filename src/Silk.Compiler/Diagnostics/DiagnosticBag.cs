using System.Collections;
using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Collects diagnostics during compilation.
/// </summary>
public sealed class DiagnosticBag : IEnumerable<Diagnostic>
{
    private readonly List<Diagnostic> _diagnostics = new();

    /// <summary>
    /// Gets whether the bag contains any error diagnostics.
    /// </summary>
    public bool HasErrors => _diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>
    /// Gets the number of diagnostics in the bag.
    /// </summary>
    public int Count => _diagnostics.Count;

    /// <summary>
    /// Reports a diagnostic.
    /// </summary>
    public void Report(DiagnosticDescriptor descriptor, TextSpan span, params object[] args)
    {
        _diagnostics.Add(new Diagnostic(descriptor, span, args));
    }

    /// <summary>
    /// Adds all diagnostics from another bag.
    /// </summary>
    public void AddRange(DiagnosticBag other)
    {
        _diagnostics.AddRange(other._diagnostics);
    }

    public IEnumerator<Diagnostic> GetEnumerator() => _diagnostics.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
