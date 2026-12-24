using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an interface declaration.
/// </summary>
internal sealed class InterfaceDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token interfaceKeyword,
    Token name,
    TypeParameterList? typeParameters,
    PrimaryConstructor? primaryConstructor,
    Token? colon,
    SeparatedList<DelegationSpecifier> delegationSpecifiers,
    ImmutableArray<TypeConstraintClause> constraints,
    Token? openBrace,
    ImmutableArray<SyntaxNode> members,
    ImmutableArray<Token> semicolons,
    Token? closeBrace)
    : TypeDeclaration(
        modifiers, interfaceKeyword, name, typeParameters, primaryConstructor, colon, delegationSpecifiers, constraints, openBrace, members, semicolons, closeBrace)
{
    public override string Description => "interface declaration";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInterfaceDeclaration(this);
}
