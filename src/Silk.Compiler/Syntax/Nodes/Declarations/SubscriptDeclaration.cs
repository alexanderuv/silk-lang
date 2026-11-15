using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a subscript declaration.
/// </summary>
internal sealed class SubscriptDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token subscriptKeyword,
    TypeParameterList? typeParameters,
    Token openParen,
    SeparatedList<Parameter> parameters,
    Token closeParen,
    Token colon,
    TypeSyntax returnType,
    PropertyAccessors accessors) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token SubscriptKeyword { get; } = subscriptKeyword;

    /// <summary>Gets the subscript's type parameters, if it has any.</summary>
    public TypeParameterList? TypeParameters { get; } = typeParameters;

    public Token OpenParen { get; } = openParen;
    public SeparatedList<Parameter> Parameters { get; } = parameters;
    public Token CloseParen { get; } = closeParen;
    public Token Colon { get; } = colon;
    public TypeSyntax ReturnType { get; } = returnType;
    public PropertyAccessors Accessors { get; } = accessors;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : SubscriptKeyword.Span.Start;
            return TextSpan.FromBounds(start, Accessors.Span.End);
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
            foreach (var param in Parameters.Nodes)
                yield return param;
            yield return ReturnType;
            yield return Accessors;
        }
    }

    public override string Description => "subscript declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitSubscriptDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitSubscriptDeclaration(this);
}
