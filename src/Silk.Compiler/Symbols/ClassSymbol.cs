using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A class that the program declares. It derives from <c>Any</c> alone, and no type derives from it.
/// </summary>
internal sealed class ClassSymbol : DeclaredTypeSymbol
{
    /// <summary>
    /// Creates a class without its members.
    /// </summary>
    /// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
    /// <param name="name">The class's name.</param>
    /// <param name="declaration">The declaration.</param>
    /// <param name="methodsOfAny">The public methods of <c>Any</c>.</param>
    public ClassSymbol(string @namespace, string name, ClassDeclaration declaration, ImmutableArray<MetadataMethod> methodsOfAny)
        : base(@namespace, name, declaration, methodsOfAny)
    {
    }

    /// <inheritdoc/>
    public override string KindName => "class";
}
