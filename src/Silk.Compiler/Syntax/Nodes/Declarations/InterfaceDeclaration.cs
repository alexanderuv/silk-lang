using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an interface declaration.
/// </summary>
internal sealed class InterfaceDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token interfaceKeyword,
    Token name,
    TypeParameterList? typeParameters,
    Token? colon,
    SeparatedList<TypeSyntax> baseInterfaces,
    ImmutableArray<TypeConstraintClause> constraints,
    Token? openBrace,
    ImmutableArray<SyntaxNode> members,
    Token? closeBrace) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token InterfaceKeyword { get; } = interfaceKeyword;
    public Token Name { get; } = name;
    public TypeParameterList? TypeParameters { get; } = typeParameters;
    public Token? Colon { get; } = colon;
    public SeparatedList<TypeSyntax> BaseInterfaces { get; } = baseInterfaces;
    public ImmutableArray<TypeConstraintClause> Constraints { get; } = constraints;
    public Token? OpenBrace { get; } = openBrace;
    public ImmutableArray<SyntaxNode> Members { get; } = members;
    public Token? CloseBrace { get; } = closeBrace;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : InterfaceKeyword.Span.Start;
            var end = CloseBrace?.Span.End ??
                      (Constraints.Length > 0 ? Constraints[^1].Span.End :
                      (BaseInterfaces.Count > 0 ? BaseInterfaces[^1].Span.End :
                      (TypeParameters?.Span.End ?? Name.Span.End)));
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
            foreach (var iface in BaseInterfaces)
                yield return iface;
            foreach (var constraint in Constraints)
                yield return constraint;
            foreach (var member in Members)
                yield return member;
        }
    }

    public override string Description => "interface declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInterfaceDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInterfaceDeclaration(this);
}
