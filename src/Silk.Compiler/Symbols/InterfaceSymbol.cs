using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>An interface that the program declares.</summary>
internal sealed class InterfaceSymbol(
    string @namespace, ClassSymbol? declaringType, string name, TypeDeclaration declaration, ImmutableArray<MetadataMethod> methodsOfAny)
    : DeclaredTypeSymbol(@namespace, declaringType, name, declaration, methodsOfAny)
{
    public override string KindName => "interface";

    public override string KindNameWithArticle => $"an {KindName}";

    public override bool IsInterface => true;

    public override bool MayBeExtended => true;
}
