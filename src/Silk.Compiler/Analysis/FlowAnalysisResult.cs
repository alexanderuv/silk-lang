using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Analysis;

/// <summary>
/// What <see cref="FlowAnalysis"/> finds out about a program.
/// </summary>
/// <param name="Diagnostics">What it reports.</param>
/// <param name="FirstAssignments">
/// The calls of generated setters in construction code that assign a property which a subclass can override, where it is
/// not yet assigned on every path. They store in the backing field instead of running the override (rule 4.22.4).
/// </param>
/// <param name="UnassignedProperties">The properties that it reports because a constructor leaves them unassigned.</param>
internal sealed record FlowAnalysisResult(
    DiagnosticBag Diagnostics, IReadOnlySet<BoundCallExpression> FirstAssignments, IReadOnlySet<PropertySymbol> UnassignedProperties)
{
    /// <summary>
    /// Gets the diagnostics of <paramref name="program"/>, the one that was analyzed, followed by <see cref="Diagnostics"/>.
    /// That a property overrides one of <see cref="UnassignedProperties"/> is not reported, since that one may be meant to be
    /// <c>abstract</c>.
    /// </summary>
    public DiagnosticBag DiagnosticsWith(BoundProgram program)
    {
        var following = program.OverridesOfNotOpen.Where(entry => UnassignedProperties.Contains(entry.Property)).Select(static entry => entry.Error).ToHashSet();
        DiagnosticBag diagnostics = [];
        diagnostics.AddRangeExcept(program.Diagnostics, following);
        diagnostics.AddRange(Diagnostics);
        return diagnostics;
    }
}
