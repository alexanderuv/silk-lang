using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// An interface that the program declares. It extends any number of other interfaces.
/// </summary>
/// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
/// <param name="declaringType">The class whose body declares it, or <see langword="null"/> at the top level.</param>
/// <param name="name">The interface's name.</param>
/// <param name="declaration">The declaration.</param>
/// <param name="methodsOfAny">The public methods of <c>Any</c>, which every value of the interface has.</param>
internal sealed class InterfaceSymbol(
    string @namespace, ClassSymbol? declaringType, string name, InterfaceDeclaration declaration, ImmutableArray<MetadataMethod> methodsOfAny)
    : DeclaredTypeSymbol(@namespace, declaringType, name, declaration, methodsOfAny)
{
    /// <inheritdoc/>
    public override string KindName => "interface";

    /// <inheritdoc/>
    public override bool IsInterface => true;

    /// <inheritdoc/>
    public override bool MayBeExtended => true;
}
