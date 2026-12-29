using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a class, struct or interface declaration, which have the same parts. An interface has no use for
/// some of them, such as a primary constructor, which the binder reports.
/// </summary>
internal abstract class TypeDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token keyword,
    Token name,
    TypeParameterList? typeParameters,
    PrimaryConstructor? primaryConstructor,
    Token? colon,
    SeparatedList<DelegationSpecifier> delegationSpecifiers,
    ImmutableArray<TypeConstraintClause> constraints,
    Token? openBrace,
    ImmutableArray<SyntaxNode> members,
    ImmutableArray<Token> semicolons,
    Token? closeBrace) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;

    /// <summary>
    /// Gets the <c>class</c>, <c>struct</c> or <c>interface</c>.
    /// </summary>
    public Token Keyword { get; } = keyword;

    public Token Name { get; } = name;
    public TypeParameterList? TypeParameters { get; } = typeParameters;
    public PrimaryConstructor? PrimaryConstructor { get; } = primaryConstructor;
    public Token? Colon { get; } = colon;
    public SeparatedList<DelegationSpecifier> DelegationSpecifiers { get; } = delegationSpecifiers;
    public ImmutableArray<TypeConstraintClause> Constraints { get; } = constraints;
    public Token? OpenBrace { get; } = openBrace;
    public ImmutableArray<SyntaxNode> Members { get; } = members;

    /// <summary>
    /// Gets whether the parser abandoned a member, so that it is not known what else the type declares.
    /// </summary>
    public bool HasBrokenMember => Members.Any(static member => member is ErrorNode);

    /// <summary>
    /// Gets the names that the declaration gives its properties and methods, also those that are not supported. One that implements a
    /// member of an interface explicitly has no name of its own.
    /// </summary>
    public IEnumerable<string> NamesOfMembers
        => (PrimaryConstructor?.Parameters ?? [])
            .Where(static parameter => parameter.IsProperty)
            .Select(static parameter => parameter.Name.Value)
            .Concat(Members.Select(static member => member switch
            {
                FunctionDeclaration { ExplicitInterface: null } method => method.Name.Value,
                PropertyDeclaration { ExplicitInterface: null } property => property.Name.Value,
                _ => null,
            }))
            .OfType<string>();

    /// <summary>
    /// Gets the <c>;</c> written after the members, in source order.
    /// </summary>
    public ImmutableArray<Token> Semicolons { get; } = semicolons;

    public Token? CloseBrace { get; } = closeBrace;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : Keyword.Span.Start;
            var end = CloseBrace?.Span.End ??
                      (Constraints.Length > 0 ? Constraints[^1].Span.End :
                      (DelegationSpecifiers.Count > 0 ? DelegationSpecifiers[^1].Span.End :
                      (PrimaryConstructor?.Span.End ?? TypeParameters?.Span.End ?? Name.Span.End)));
            return TextSpan.FromBounds(start, end);
        }
    }
}
