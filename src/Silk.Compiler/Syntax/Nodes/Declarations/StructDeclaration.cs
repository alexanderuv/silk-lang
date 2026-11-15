using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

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
    Token? closeBrace) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token StructKeyword { get; } = structKeyword;
    public Token Name { get; } = name;
    public TypeParameterList? TypeParameters { get; } = typeParameters;
    public PrimaryConstructor? PrimaryConstructor { get; } = primaryConstructor;
    public Token? Colon { get; } = colon;
    public SeparatedList<DelegationSpecifier> DelegationSpecifiers { get; } = delegationSpecifiers;
    public ImmutableArray<TypeConstraintClause> Constraints { get; } = constraints;
    public Token? OpenBrace { get; } = openBrace;
    public ImmutableArray<SyntaxNode> Members { get; } = members;
    public Token? CloseBrace { get; } = closeBrace;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : StructKeyword.Span.Start;
            var end = CloseBrace?.Span.End ??
                      (Constraints.Length > 0 ? Constraints[^1].Span.End :
                      (DelegationSpecifiers.Count > 0 ? DelegationSpecifiers[^1].Span.End :
                      (PrimaryConstructor?.Span.End ?? TypeParameters?.Span.End ?? Name.Span.End)));
            return TextSpan.FromBounds(start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var mod in Modifiers)
                yield return mod;
            if (TypeParameters is not null)
                yield return TypeParameters;
            if (PrimaryConstructor is not null)
                yield return PrimaryConstructor;
            foreach (var spec in DelegationSpecifiers)
                yield return spec;
            foreach (var constraint in Constraints)
                yield return constraint;
            foreach (var member in Members)
                yield return member;
        }
    }

    public override string Description => "struct declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitStructDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitStructDeclaration(this);
}
