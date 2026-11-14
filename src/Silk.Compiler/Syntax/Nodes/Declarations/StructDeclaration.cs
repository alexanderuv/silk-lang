using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a struct declaration.
/// </summary>
internal sealed class StructDeclaration : Declaration
{
    public StructDeclaration(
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
        Token? closeBrace)
    {
        Modifiers = modifiers;
        StructKeyword = structKeyword;
        Name = name;
        TypeParameters = typeParameters;
        PrimaryConstructor = primaryConstructor;
        Colon = colon;
        DelegationSpecifiers = delegationSpecifiers;
        Constraints = constraints;
        OpenBrace = openBrace;
        Members = members;
        CloseBrace = closeBrace;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token StructKeyword { get; }
    public Token Name { get; }
    public TypeParameterList? TypeParameters { get; }
    public PrimaryConstructor? PrimaryConstructor { get; }
    public Token? Colon { get; }
    public SeparatedList<DelegationSpecifier> DelegationSpecifiers { get; }
    public ImmutableArray<TypeConstraintClause> Constraints { get; }
    public Token? OpenBrace { get; }
    public ImmutableArray<SyntaxNode> Members { get; }
    public Token? CloseBrace { get; }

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
            if (TypeParameters != null)
                yield return TypeParameters;
            if (PrimaryConstructor != null)
                yield return PrimaryConstructor;
            foreach (var spec in DelegationSpecifiers)
                yield return spec;
            foreach (var constraint in Constraints)
                yield return constraint;
            foreach (var member in Members)
                yield return member;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitStructDeclaration(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitStructDeclaration(this);
}
