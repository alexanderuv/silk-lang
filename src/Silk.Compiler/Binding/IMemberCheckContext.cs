using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.Binding;

/// <summary>
/// What <see cref="MemberChecks"/> needs from the binder: where errors go, and how to run a check that reports none.
/// </summary>
internal interface IMemberCheckContext
{
    /// <summary>
    /// Gets where errors are reported now.
    /// </summary>
    DiagnosticBag Diagnostics { get; }

    /// <summary>
    /// Runs <paramref name="check"/> without reporting what it finds.
    /// </summary>
    /// <returns>Whether it finds nothing wrong.</returns>
    bool PassesUnreported(Func<bool> check);
}
