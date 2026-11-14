using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a key path expression (e.g., \Person.name).
/// </summary>
internal sealed class KeyPathExpression : Expression
{
    public KeyPathExpression(Token backslash, TypeSyntax? type, ImmutableArray<KeyPathComponent> components)
    {
        Backslash = backslash;
        Type = type;
        Components = components;
    }

    public Token Backslash { get; }
    public TypeSyntax? Type { get; }
    public ImmutableArray<KeyPathComponent> Components { get; }

    public override TextSpan Span
    {
        get
        {
            var end = Components.Length > 0 ? Components[^1].Span.End : (Type?.Span.End ?? Backslash.Span.End);
            return TextSpan.FromBounds(Backslash.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Type != null)
                yield return Type;
            foreach (var component in Components)
                yield return component;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitKeyPathExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitKeyPathExpression(this);
}

/// <summary>
/// Represents a component in a key path.
/// </summary>
internal sealed class KeyPathComponent : SyntaxNode
{
    public KeyPathComponent(Token dot, Token member)
    {
        Dot = dot;
        Member = member;
    }

    public Token Dot { get; }
    public Token Member { get; }

    public override TextSpan Span => TextSpan.FromBounds(Dot.Span.Start, Member.Span.End);
    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitKeyPathComponent(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitKeyPathComponent(this);
}
