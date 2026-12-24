using Silk.Compiler.Binding;

namespace Silk.Compiler.Lowering;

/// <summary>
/// A program the <see cref="Lowerer"/> rewrote into the lowered node set, which is
/// what flow analysis and the emitter take. Only a program without errors is emitted.
/// </summary>
/// <remarks>
/// Only <see cref="Lowerer.Lower"/>, <see cref="FirstAssignmentRewriter.Rewrite"/> and <see cref="BranchHoister.Rewrite"/>
/// build one outside tests. The type does not check its nodes: a node of a kind the lowerer
/// rewrites fails when a <see cref="LoweredTreeVisitor"/> visits it.
/// </remarks>
/// <param name="types">Each class and struct that the program declares, with the code that creates its objects lowered, in source order.</param>
/// <param name="properties">The properties at the top level, with their initializers lowered.</param>
/// <param name="functions">Every function and generated method, with its body and defaults lowered.</param>
/// <param name="mainFunction">The lowered Main function, if the program has one.</param>
/// <param name="namespace">The namespace of the program, or an empty string for the root one.</param>
internal sealed class LoweredProgram(
    IReadOnlyList<BoundDeclaredType> types,
    BoundTopLevelProperties properties,
    IReadOnlyList<BoundFunction> functions,
    BoundFunction? mainFunction,
    string @namespace)
{
    /// <summary>
    /// Gets each class and struct that the program declares, in source order, with its initializers,
    /// the bodies of its constructors and their parameter defaults lowered.
    /// </summary>
    public IReadOnlyList<BoundDeclaredType> Types { get; } = types;

    /// <summary>
    /// Gets the properties at the top level, with their initializers lowered.
    /// </summary>
    public BoundTopLevelProperties Properties { get; } = properties;

    /// <summary>
    /// Gets every function, with its body and parameter defaults lowered: those that the program
    /// declares, in source order, and then the <see cref="GeneratedMethods"/> of its structs.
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
