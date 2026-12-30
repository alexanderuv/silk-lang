using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.References;

/// <summary>
/// A reference assembly that cannot be opened, or whose metadata is not what it should be. <see cref="Compilation"/>
/// reports it as an error in that file, not in the compiler.
/// </summary>
/// <param name="reason">What is wrong with it, to follow a colon in the error message.</param>
internal sealed class UnreadableReferenceException(string path, string reason, Exception? innerException = null)
    : Exception($"Cannot read '{path}': {reason}", innerException)
{
    public string Path { get; } = path;

    public string Reason { get; } = reason;

    /// <summary>Reports the assembly as an error without a position.</summary>
    public void ReportTo(DiagnosticBag diagnostics)
        => diagnostics.Report(DiagnosticDescriptors.Binder.UnreadableReference, default, Path, Reason);
}
