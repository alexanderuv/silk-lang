using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a simple type reference (e.g., Int, String, List&lt;T&gt;).
/// </summary>
internal sealed class SimpleTypeSyntax(Token name, TypeArgumentList? typeArguments) : TypeSyntax
{
    public Token Name { get; } = name;
    public TypeArgumentList? TypeArguments { get; } = typeArguments;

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
            if (TypeArguments is not null)
                yield return TypeArguments;
        }
    }

    public override string Description => "type name";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitSimpleTypeSyntax(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitSimpleTypeSyntax(this);
}
