using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a simple type reference (e.g., Int, String, List&lt;T&gt;).
/// </summary>
internal sealed class SimpleTypeSyntax : TypeSyntax
{
    public SimpleTypeSyntax(Token name, TypeArgumentList? typeArguments)
    {
        Name = name;
        TypeArguments = typeArguments;
    }

    public Token Name { get; }
    public TypeArgumentList? TypeArguments { get; }

    public override TextSpan Span
    {
        get
        {
            var end = TypeArguments?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(Name.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (TypeArguments != null)
                yield return TypeArguments;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitSimpleTypeSyntax(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitSimpleTypeSyntax(this);
}
