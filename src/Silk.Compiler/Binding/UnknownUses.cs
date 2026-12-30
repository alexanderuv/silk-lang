using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Collects where code is not known because of an error that is not reported for it here: a syntax error in it, or an error in a
/// declaration elsewhere that it uses.
/// </summary>
internal sealed class UnknownUses
{
    // Where all code without a known type starts, whatever the reason is.
    private readonly SortedSet<int> _unknown = [];
    private readonly HashSet<int> _starts = [];
    private readonly HashSet<(int Use, int Declaration)> _ofInferred = [];

    /// <summary>
    /// Gets where the code starts that only an error can explain which is not about null: a syntax error, or one in the type or name that a
    /// declaration states.
    /// </summary>
    public IReadOnlySet<int> Starts => _starts;

    /// <summary>
    /// Gets where the uses of functions and properties without a type annotation start, and where those are declared. Their own code has the error,
    /// or a use of the declaration that has it.
    /// </summary>
    public IReadOnlySet<(int Use, int Declaration)> OfInferred => _ofInferred;

    /// <summary>
    /// Adds <paramref name="code"/>, whose type is not known, unless that is so because of a part of it, which was added before.
    /// </summary>
    public void Add(SyntaxNode code)
    {
        var (start, end) = (code.Span.Start, code.Span.End);

        // 'Any' would count all that is in the range.
        if (_unknown.GetViewBetween(start, Math.Max(start, end - 1)).FirstOrDefault(-1) < 0)
            _starts.Add(start);
        _unknown.Add(start);
    }

    /// <summary>
    /// Adds <paramref name="code"/>, whose type is not known. An error in it that is among <paramref name="diagnostics"/> explains that.
    /// </summary>
    public void Add(SyntaxNode code, DiagnosticBag diagnostics)
    {
        if (diagnostics.HasErrorsAfter(0, code.Span))
            AddExplained(code);
        else
            Add(code);
    }

    /// <summary>
    /// Adds the use at <paramref name="use"/> of what is declared at <paramref name="declaration"/>, whose type cannot be inferred.
    /// </summary>
    public void AddOfInferred(int use, int declaration)
    {
        _ofInferred.Add((use, declaration));
        _unknown.Add(use);
    }

    /// <summary>
    /// Adds <paramref name="code"/>, whose type is not known because of an error in the code around it, so that it explains what it is a part of.
    /// </summary>
    public void AddExplained(SyntaxNode code) => _unknown.Add(code.Span.Start);
}
