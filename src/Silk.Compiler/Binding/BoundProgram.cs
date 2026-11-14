using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents the result of binding an entire compilation unit.
/// </summary>
internal sealed class BoundProgram
{
    public BoundProgram(
        IReadOnlyList<BoundFunction> functions,
        BoundFunction? mainFunction,
        DiagnosticBag diagnostics,
        GlobalScope globalScope)
    {
        Functions = functions;
        MainFunction = mainFunction;
        Diagnostics = diagnostics;
        GlobalScope = globalScope;
    }

    /// <summary>
    /// Gets all bound functions.
    /// </summary>
    public IReadOnlyList<BoundFunction> Functions { get; }

    /// <summary>
    /// Gets the Main function, if found.
    /// </summary>
    public BoundFunction? MainFunction { get; }

    /// <summary>
    /// Gets the diagnostics generated during binding.
    /// </summary>
    public DiagnosticBag Diagnostics { get; }

    /// <summary>
    /// Gets the global scope.
    /// </summary>
    public GlobalScope GlobalScope { get; }
}
