using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a key path expression (e.g., \Person.name).
/// </summary>
internal sealed class KeyPathExpression(
    Token backslash,
    TypeSyntax? type,
    ImmutableArray<KeyPathComponent> components) : Expression
{
    public Token Backslash { get; } = backslash;
    public TypeSyntax? Type { get; } = type;
    public ImmutableArray<KeyPathComponent> Components { get; } = components;

    public override TextSpan Span
    {
        get
        {
            var end = Components.Length > 0 ? Components[^1].Span.End : (Type?.Span.End ?? Backslash.Span.End);
            return TextSpan.FromBounds(Backslash.Span.Start, end);
        }
    }

    public override string Description => "key path";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitKeyPathExpression(this);
}

/// <summary>
/// Represents a component in a key path.
/// </summary>
internal sealed class KeyPathComponent(Token dot, Token member) : SyntaxNode
{
    public Token Dot { get; } = dot;
    public Token Member { get; } = member;

    public override TextSpan Span => TextSpan.FromBounds(Dot.Span.Start, Member.Span.End);

    public override string Description => "key path component";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitKeyPathComponent(this);
}
