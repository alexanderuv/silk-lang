using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Lowering;

/// <summary>
/// A program the <see cref="Lowerer"/> rewrote into the lowered node set, which is
/// what flow analysis and the emitter take. Only a program without errors is emitted.
/// </summary>
/// <remarks>
/// Only <see cref="Lowerer.Lower"/> builds one outside tests. The type does not check
/// its nodes: a node of a kind the lowerer rewrites fails when a
/// <see cref="LoweredTreeVisitor"/> visits it.
/// </remarks>
/// <param name="structs">The structs that the program declares, in source order.</param>
/// <param name="functions">Every function, with its body and defaults lowered.</param>
/// <param name="mainFunction">The lowered Main function, if the program has one.</param>
/// <param name="namespace">The namespace of the program, or an empty string for the root one.</param>
internal sealed class LoweredProgram(
    IReadOnlyList<StructSymbol> structs, IReadOnlyList<BoundFunction> functions, BoundFunction? mainFunction, string @namespace)
{
    /// <summary>
    /// Gets the structs that the program declares, in source order.
    /// </summary>
    public IReadOnlyList<StructSymbol> Structs { get; } = structs;

    /// <summary>
    /// Gets every function, with its body and parameter defaults lowered.
    /// </summary>
    public IReadOnlyList<BoundFunction> Functions { get; } = functions;

    /// <summary>
    /// Gets the Main function, if found.
    /// </summary>
    public BoundFunction? MainFunction { get; } = mainFunction;

    /// <summary>
    /// Gets the namespace the program is emitted in, or an empty string for the root one.
    /// </summary>
    public string Namespace { get; } = @namespace;
}
