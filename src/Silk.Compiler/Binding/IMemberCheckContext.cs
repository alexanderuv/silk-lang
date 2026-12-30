using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What <see cref="MemberChecks"/> needs from the binder: where errors go, and what is known of a bound body.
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

    /// <summary>
    /// Gets whether the value from which the type of <paramref name="member"/> is inferred, if there is one and it is bound, converts
    /// implicitly to <paramref name="type"/>.
    /// </summary>
    bool CanValueBe(MemberSymbol member, TypeSymbol type);
}
