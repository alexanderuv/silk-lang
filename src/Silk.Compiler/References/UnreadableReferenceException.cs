using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.References;

/// <summary>
/// A reference assembly that cannot be opened, or whose metadata is not what it should be.
/// <see cref="Compilation"/> reports it as an error in that file, not in the compiler.
/// </summary>
/// <param name="path">The path of the assembly.</param>
/// <param name="reason">What is wrong with it, to follow a colon in the error message.</param>
/// <param name="innerException">The exception reading it threw, if any.</param>
internal sealed class UnreadableReferenceException(string path, string reason, Exception? innerException = null)
    : Exception($"Cannot read '{path}': {reason}", innerException)
{
    /// <summary>
    /// Gets the path of the assembly.
    /// </summary>
    public string Path { get; } = path;

    /// <summary>
    /// Gets what is wrong with the assembly.
    /// </summary>
    public string Reason { get; } = reason;

    /// <summary>
    /// Reports the assembly to <paramref name="diagnostics"/>, as an error without a position.
    /// </summary>
    public void ReportTo(DiagnosticBag diagnostics)
        => diagnostics.Report(DiagnosticDescriptors.Binder.UnreadableReference, default, Path, Reason);
}
