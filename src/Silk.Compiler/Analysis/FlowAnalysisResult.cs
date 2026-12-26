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
/// <param name="UnassignedProperties">The properties that it reports as not assigned where they are read or where a constructor ends.</param>
internal sealed record FlowAnalysisResult(
    DiagnosticBag Diagnostics, IReadOnlySet<BoundCallExpression> FirstAssignments, IReadOnlySet<PropertySymbol> UnassignedProperties)
{
    /// <summary>
    /// Gets the diagnostics of <paramref name="program"/>, the one that was analyzed, followed by <see cref="Diagnostics"/>.
    /// The errors in <see cref="BoundProgram.OverridesOfUnassigned"/> for one of <see cref="UnassignedProperties"/> are left
    /// out, since that one may be meant to be <c>abstract</c>.
    /// </summary>
    public DiagnosticBag DiagnosticsWith(BoundProgram program)
    {
        var following = program.OverridesOfUnassigned.Where(entry => UnassignedProperties.Contains(entry.Property)).Select(static entry => entry.Error).ToHashSet();
        DiagnosticBag diagnostics = [];
        diagnostics.AddRangeExcept(program.Diagnostics, following);
        diagnostics.AddRange(Diagnostics);
        return diagnostics;
    }
}
