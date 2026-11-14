using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an interface declaration.
/// </summary>
internal sealed class InterfaceDeclaration : Declaration
{
    public InterfaceDeclaration(
        ImmutableArray<Modifier> modifiers,
        Token interfaceKeyword,
        Token name,
        TypeParameterList? typeParameters,
        Token? colon,
        SeparatedList<TypeSyntax> baseInterfaces,
        ImmutableArray<TypeConstraintClause> constraints,
        Token? openBrace,
        ImmutableArray<SyntaxNode> members,
        Token? closeBrace)
    {
        Modifiers = modifiers;
        InterfaceKeyword = interfaceKeyword;
        Name = name;
        TypeParameters = typeParameters;
        Colon = colon;
        BaseInterfaces = baseInterfaces;
        Constraints = constraints;
        OpenBrace = openBrace;
        Members = members;
        CloseBrace = closeBrace;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token InterfaceKeyword { get; }
    public Token Name { get; }
    public TypeParameterList? TypeParameters { get; }
    public Token? Colon { get; }
    public SeparatedList<TypeSyntax> BaseInterfaces { get; }
    public ImmutableArray<TypeConstraintClause> Constraints { get; }
    public Token? OpenBrace { get; }
    public ImmutableArray<SyntaxNode> Members { get; }
    public Token? CloseBrace { get; }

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
            if (TypeParameters != null)
                yield return TypeParameters;
            foreach (var iface in BaseInterfaces)
                yield return iface;
            foreach (var constraint in Constraints)
                yield return constraint;
            foreach (var member in Members)
                yield return member;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInterfaceDeclaration(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitInterfaceDeclaration(this);
}
