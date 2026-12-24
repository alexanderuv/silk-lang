using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.Analysis;

/// <summary>
/// What <see cref="FlowAnalysis"/> finds out about a program.
/// </summary>
/// <param name="Diagnostics">What it reports.</param>
/// <param name="FirstAssignments">
/// The calls of generated setters in construction code that assign a property which a subclass can override, where it is
/// not yet assigned on every path. They store in the backing field instead of running the override (rule 4.22.4).
/// </param>
internal sealed record FlowAnalysisResult(DiagnosticBag Diagnostics, IReadOnlySet<BoundCallExpression> FirstAssignments);
