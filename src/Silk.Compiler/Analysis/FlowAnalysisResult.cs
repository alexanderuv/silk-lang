using System.Collections.Frozen;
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
/// not yet assigned on every path. They store in the backing field instead of running the override.
/// </param>
/// <param name="UnassignedProperties">
/// The properties that it reports as not assigned where they are read or where a constructor ends, and those of which it does not know
/// because of an error in the code that creates the object.
/// </param>
/// <param name="EarlyReads">What the initializers at the top level use, or <see langword="null"/> if there are none.</param>
internal sealed record FlowAnalysisResult(
    DiagnosticBag Diagnostics, FrozenSet<BoundCallExpression> FirstAssignments, IReadOnlySet<PropertySymbol> UnassignedProperties, EarlyReads? EarlyReads)
{
    /// <summary>
    /// Gets the diagnostics of <paramref name="program"/>, the one that was analyzed, followed by <see cref="Diagnostics"/>.
    /// Those that wait in <paramref name="errors"/>, the ones of that program, are left out. So are the errors in
    /// <see cref="BoundProgram.OverridesOfUnassigned"/> for one of <see cref="UnassignedProperties"/>, since that one may be meant to be
    /// <c>abstract</c>. Those in <see cref="BoundProgram.EarlyUses"/> say what to declare first.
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
