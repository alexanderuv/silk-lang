using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a struct declaration.
/// </summary>
internal sealed class StructDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token structKeyword,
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
    : ClassOrStructDeclaration(
        modifiers, structKeyword, name, typeParameters, primaryConstructor, colon, delegationSpecifiers, constraints, openBrace, members, semicolons, closeBrace)
{
    public override string Description => "struct declaration";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitStructDeclaration(this);
}
