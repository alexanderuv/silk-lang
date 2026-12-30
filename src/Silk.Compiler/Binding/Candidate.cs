using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>A function, method or constructor that a call can mean, or an indexer that a subscript can.</summary>
/// <param name="Function">The function. Where several interfaces declare it, it is the one of them that the lookup gives.</param>
internal sealed record Candidate(FunctionSymbol Function)
{
    /// <summary>
    /// Gets the interface methods with the same parameters that it stands for. There are none if it is not one of an interface.
    /// </summary>
    public ImmutableArray<FunctionSymbol> InterfaceMethods { get; init; } = Function.ContainingType is { IsInterface: true } ? [Function] : [];

    /// <summary>
    /// Gets the declarations that can give a call its parameter names: those of each interface that has the method, or only the function.
    /// </summary>
    public ImmutableArray<FunctionSymbol> Declarations { get; init; } = [Function];

    /// <summary>
    /// Gets whether other candidates have the same <see cref="Declarations"/>. If the type of none fits all, each then counts only for itself.
    /// </summary>
    public bool SharesDeclarations { get; init; }

    /// <summary>Gets those of several <see cref="Declarations"/> whose default values a call can use.</summary>
    public ImmutableArray<FunctionSymbol> DeclarationsWithDefaults { get; init; } = [];

    /// <summary>
    /// Gets the interface method whose default values it has, if it implements that one only in the class that the call is made on.
    /// </summary>
    public FunctionSymbol? InheritedDefaults { get; init; }

    /// <summary>
    /// Gets whether it is called on <c>super</c> and stands for a default, whose body then runs.
    /// </summary>
    public bool IsDefaultOnSuper { get; init; }

    /// <summary>Gets whether it is a .NET member that another one hides, so that a call means it only where that one doesn't fit.</summary>
    public bool IsHidden => Function is MetadataFunction { Hiders.IsEmpty: false };
}
