using Silk.Compiler.Binding;

namespace Silk.Compiler.Lowering;

/// <summary>
/// A program the <see cref="Lowerer"/> rewrote into the lowered node set, which is
/// what flow analysis and the emitter take. Only a program without errors is emitted.
/// </summary>
/// <remarks>
/// Only <see cref="Lowerer.Lower"/> builds one outside tests. The type does not check
/// its nodes: a node of a kind the lowerer rewrites fails when a
/// <see cref="LoweredTreeVisitor{TResult}"/> visits it.
/// </remarks>
/// <param name="functions">Every function, with its body and defaults lowered.</param>
/// <param name="mainFunction">The lowered Main function, if the program has one.</param>
internal sealed class LoweredProgram(IReadOnlyList<BoundFunction> functions, BoundFunction? mainFunction)
{
    /// <summary>
    /// Gets every function, with its body and parameter defaults lowered.
    /// </summary>
    public IReadOnlyList<BoundFunction> Functions { get; } = functions;

    /// <summary>
    /// Gets the Main function, if found.
    /// </summary>
    public BoundFunction? MainFunction { get; } = mainFunction;
}
