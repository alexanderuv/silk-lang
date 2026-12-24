using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a class declaration.
/// </summary>
internal sealed class ClassDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token classKeyword,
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
        modifiers, classKeyword, name, typeParameters, primaryConstructor, colon, delegationSpecifiers, constraints, openBrace, members, semicolons, closeBrace)
{
    public override string Description => "class declaration";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitClassDeclaration(this);
}
