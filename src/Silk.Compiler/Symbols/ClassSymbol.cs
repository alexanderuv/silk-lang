using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A class that the program declares. It derives from <c>Any</c> alone, and no type derives from it.
/// </summary>
/// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
/// <param name="declaringType">The class whose body declares it, or <see langword="null"/> at the top level.</param>
/// <param name="name">The class's name.</param>
/// <param name="declaration">The declaration.</param>
/// <param name="methodsOfAny">The public methods of <c>Any</c>.</param>
internal sealed class ClassSymbol(
    string @namespace, ClassSymbol? declaringType, string name, ClassDeclaration declaration, ImmutableArray<MetadataMethod> methodsOfAny)
    : DeclaredTypeSymbol(@namespace, declaringType, name, declaration, methodsOfAny)
{
    private readonly List<DeclaredTypeSymbol> _nestedTypes = [];

    /// <inheritdoc/>
    public override string KindName => "class";

    /// <summary>
    /// Gets the classes and structs that the body declares, in source order, also those whose name is taken.
    /// </summary>
    public IReadOnlyList<DeclaredTypeSymbol> NestedTypes => _nestedTypes;

    /// <summary>
    /// Adds <paramref name="type"/>, which the body declares, to the nested types.
    /// </summary>
    public void AddNestedType(DeclaredTypeSymbol type) => _nestedTypes.Add(type);
}
