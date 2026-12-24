using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents the result of binding an entire compilation unit.
/// </summary>
internal sealed class BoundProgram(
    IReadOnlyList<BoundDeclaredType> types,
    BoundTopLevelProperties properties,
    IReadOnlyList<BoundFunction> functions,
    BoundFunction? mainFunction,
    DiagnosticBag diagnostics,
    GlobalScope globalScope,
    string @namespace,
    CoreTypes core)
{
    /// <summary>
    /// The name of the .NET class that holds the top-level functions and properties (rule 4.3.6).
    /// </summary>
    public const string ClassName = "Program";

    /// <summary>
    /// Gets the structs that the program declares, in source order.
    /// </summary>
    public IReadOnlyList<StructSymbol> Structs { get; } = [.. types.Select(static type => type.Symbol).OfType<StructSymbol>()];

    /// <summary>
    /// Gets the classes that the program declares, in source order.
    /// </summary>
    public IReadOnlyList<ClassSymbol> Classes { get; } = [.. types.Select(static type => type.Symbol).OfType<ClassSymbol>()];

    /// <summary>
    /// Gets each type that the program declares, in source order.
    /// </summary>
    public IReadOnlyList<BoundDeclaredType> Types { get; } = types;

    /// <summary>
    /// Gets the properties at the top level, with their initializers.
    /// </summary>
    public BoundTopLevelProperties Properties { get; } = properties;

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
}
