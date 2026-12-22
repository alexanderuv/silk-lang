using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The properties that a program declares at the top level, and the code that gives them their values
/// before anything else at the top level runs (rule 4.22.7).
/// </summary>
/// <param name="Symbols">The properties, in source order.</param>
/// <param name="Initializers">What stores each initializer in the backing field of its property, in source order.</param>
internal sealed record BoundTopLevelProperties(ImmutableArray<PropertySymbol> Symbols, BoundBlockStatement Initializers)
{
    /// <summary>
    /// Gets those of a program that declares none.
    /// </summary>
    public static BoundTopLevelProperties None { get; } = new([], new BoundBlockStatement(null, []));
}
