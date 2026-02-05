using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a subscript declaration.
/// </summary>
public sealed class SubscriptDeclaration : Declaration
{
    public SubscriptDeclaration(
        ImmutableArray<Modifier> modifiers,
        Token subscriptKeyword,
        Token openBracket,
        SeparatedList<Parameter> parameters,
        Token closeBracket,
        Token colon,
        TypeSyntax returnType,
        PropertyAccessors accessors)
    {
        Modifiers = modifiers;
        SubscriptKeyword = subscriptKeyword;
        OpenBracket = openBracket;
        Parameters = parameters;
        CloseBracket = closeBracket;
        Colon = colon;
        ReturnType = returnType;
        Accessors = accessors;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token SubscriptKeyword { get; }
    public Token OpenBracket { get; }
    public SeparatedList<Parameter> Parameters { get; }
    public Token CloseBracket { get; }
    public Token Colon { get; }
    public TypeSyntax ReturnType { get; }
    public PropertyAccessors Accessors { get; }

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
            foreach (var param in Parameters)
                yield return param;
            yield return ReturnType;
            yield return Accessors;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitSubscriptDeclaration(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitSubscriptDeclaration(this);
}
