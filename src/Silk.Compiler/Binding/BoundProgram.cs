using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents the result of binding an entire compilation unit.
/// </summary>
internal sealed class BoundProgram(
    IReadOnlyList<BoundDeclaredType> types,
    BoundTopLevelProperties properties,
    IReadOnlyList<BoundFunction> functions,
    BoundFunction? mainFunction,
    IReadOnlyDictionary<SyntaxNode, BoundExpression> conditionals,
    IReadOnlyList<(PropertySymbol Property, Diagnostic Error)> overridesOfUnassigned,
    IReadOnlyList<(PropertySymbol Used, PropertySymbol Initialized, Diagnostic Error)> earlyUses,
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
    /// Gets, by its syntax, each <c>if</c>, ternary, <c>when</c> and <c>try</c> that was bound, also those in code that was then
    /// rejected, of which the tree has only a <see cref="BoundErrorExpression"/>. It also has the
    /// receiver <c>a</c> of <c>a?.F(b)</c>, <c>a?[b]</c> and <c>a?.B = b</c>, by the syntax of <c>a</c>, because <c>b</c> is not evaluated
    /// if it is null, and each jump and call that never returns, which end their path; a jump may leave a loop.
    /// </summary>
    public IReadOnlyDictionary<SyntaxNode, BoundExpression> Conditionals { get; } = conditionals;

    /// <summary>
    /// Gets the errors of the properties that override one that is not <c>open</c>, each with that one, where its class never
    /// assigns it. If flow analysis reports that, it may be meant to be <c>abstract</c> instead (see
    /// <see cref="Analysis.FlowAnalysisResult.DiagnosticsWith"/>).
    /// </summary>
    public IReadOnlyList<(PropertySymbol Property, Diagnostic Error)> OverridesOfUnassigned { get; } = overridesOfUnassigned;

    /// <summary>
    /// Gets the errors about properties at the top level that the initializer of another one, or their own, uses too early. Flow analysis
    /// finds out whether the used one can be declared above the other (see <see cref="Analysis.FlowAnalysisResult.DiagnosticsWith"/>).
    /// </summary>
    public IReadOnlyList<(PropertySymbol Used, PropertySymbol Initialized, Diagnostic Error)> EarlyUses { get; } = earlyUses;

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
