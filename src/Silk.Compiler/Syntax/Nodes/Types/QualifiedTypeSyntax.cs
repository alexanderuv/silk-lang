using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a qualified type reference (e.g., Module.Type).
/// </summary>
internal sealed class QualifiedTypeSyntax : TypeSyntax
{
    public QualifiedTypeSyntax(TypeSyntax left, Token dot, SimpleTypeSyntax right)
    {
        Left = left;
        Dot = dot;
        Right = right;
    }

    public TypeSyntax Left { get; }
    public Token Dot { get; }
    public SimpleTypeSyntax Right { get; }

    public override TextSpan Span => TextSpan.FromBounds(Left.Span.Start, Right.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Left, Right };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitQualifiedTypeSyntax(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitQualifiedTypeSyntax(this);
}
