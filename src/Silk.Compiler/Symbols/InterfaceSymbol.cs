using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// An interface that the program declares (section 4.4). It extends any number of other interfaces (rule 4.7.1).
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
    private bool _listsUnknownTypes;

    /// <inheritdoc/>
    public override string KindName => "interface";

    /// <inheritdoc/>
    public override bool IsInterface => true;

    /// <inheritdoc/>
    public override bool HasUnknownSupertypes => _listsUnknownTypes || AllInterfaces.Any(static inherited => inherited._listsUnknownTypes);

    /// <summary>
    /// Sets the interfaces that this one extends. Following them never leads back to an interface.
    /// </summary>
    /// <param name="interfaces">The <see cref="DeclaredTypeSymbol.Interfaces"/>.</param>
    /// <param name="listsUnknownTypes">Whether the header lists another type that has been reported.</param>
    public void DefineInterfaces(ImmutableArray<InterfaceSymbol> interfaces, bool listsUnknownTypes)
    {
        Interfaces = interfaces;
        _listsUnknownTypes = listsUnknownTypes;
    }
}
