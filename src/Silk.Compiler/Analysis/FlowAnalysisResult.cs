using System.Collections.Frozen;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Analysis;

/// <summary>What <see cref="FlowAnalysis"/> finds out about a program.</summary>
/// <param name="Diagnostics">What it reports.</param>
/// <param name="FirstAssignments">
/// The calls of setters that store in the backing field instead, because they would run an override of a subclass
/// before the property has a value.
/// </param>
/// <param name="UnassignedProperties">
/// The properties that are not assigned where they have to be, and those of which that is not known because of an
/// error.
/// </param>
/// <param name="EarlyReads">
/// What the initializers at the top level use, or <see langword="null"/> if there are none.
/// </param>
internal sealed record FlowAnalysisResult(
    DiagnosticBag Diagnostics, FrozenSet<BoundCallExpression> FirstAssignments, IReadOnlySet<PropertySymbol> UnassignedProperties, EarlyReads? EarlyReads)
{
    /// <summary>
    /// Gets the diagnostics of the program and of the analysis. The errors that wait are left out, and so are those
    /// about an override of a property that has no value, because that one may be meant to be <c>abstract</c>.
    /// </summary>
    public DiagnosticBag DiagnosticsWith(BoundProgram program, CodeWithErrors errors)
    {
        HashSet<Diagnostic> following =
        [
            .. errors.WaitingErrors,
            .. program.OverridesOfUnassigned.Where(entry => UnassignedProperties.Contains(entry.Property)).Select(static entry => entry.Error),
        ];
        DiagnosticBag diagnostics = [];
        diagnostics.AddRangeExcept(program.Diagnostics, following);
        foreach (var (used, initialized, error) in program.EarlyUses)
        {
            if (EarlyReads?.CanDeclareAbove(used, initialized) is true)
                diagnostics.AddNote(error, new(used.DeclaredAt, $"declare '{used.Name}' above '{initialized.Name}'"));
        }

        diagnostics.AddRange(Diagnostics);
        return diagnostics;
    }
}
