using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents the result of binding an entire compilation unit.
/// </summary>
internal sealed class BoundProgram(
    IReadOnlyList<BoundFunction> functions,
    BoundFunction? mainFunction,
    DiagnosticBag diagnostics,
    GlobalScope globalScope,
    string @namespace,
    CoreTypes core)
{
    /// <summary>
    /// Gets all bound functions.
    /// </summary>
    public IReadOnlyList<BoundFunction> Functions { get; } = functions;

    /// <summary>
    /// Gets the Main function, if found.
    /// </summary>
    public BoundFunction? MainFunction { get; } = mainFunction;

    /// <summary>
    /// Gets the diagnostics generated during binding.
    /// </summary>
    public DiagnosticBag Diagnostics { get; } = diagnostics;

    /// <summary>
    /// Gets the global scope.
    /// </summary>
    public GlobalScope GlobalScope { get; } = globalScope;

    /// <summary>
    /// Gets the namespace the program is in, or an empty string for the root one.
    /// </summary>
    public string Namespace { get; } = @namespace;

    /// <summary>
    /// Gets the .NET types the compiler itself needs, from the references the program was bound against.
    /// </summary>
    public CoreTypes Core { get; } = core;

    /// <summary>
    /// Gets the locals that a call that failed to bind might have assigned, whose uses say
    /// nothing about whether they are assigned.
    /// </summary>
    public IReadOnlySet<VariableSymbol> AssumedAssigned { get; init; } = ImmutableHashSet<VariableSymbol>.Empty;
}
