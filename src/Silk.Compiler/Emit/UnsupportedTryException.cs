using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Emit;

/// <summary>
/// Thrown for a <c>try</c> where an operand or a receiver that was evaluated before it is on the evaluation stack. Runtime semantics
/// 10.14 says how to store these in locals first, which <see cref="Lowering.BranchHoister"/> does only for some positions yet.
/// </summary>
/// <param name="position">The keyword of the <c>try</c>.</param>
internal sealed class UnsupportedTryException(TextSpan position) : Exception("A 'try' starts with values on the evaluation stack.")
{
    /// <summary>
    /// Reports the <c>try</c> to <paramref name="diagnostics"/>.
    /// </summary>
    public void ReportTo(DiagnosticBag diagnostics)
        => diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, position, "A 'try' in this position");
}
