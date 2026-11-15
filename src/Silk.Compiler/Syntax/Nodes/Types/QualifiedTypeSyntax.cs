using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a qualified type reference (e.g., Module.Type).
/// </summary>
internal sealed class QualifiedTypeSyntax(TypeSyntax left, Token dot, SimpleTypeSyntax right) : TypeSyntax
{
    public TypeSyntax Left { get; } = left;
    public Token Dot { get; } = dot;
    public SimpleTypeSyntax Right { get; } = right;

    public override TextSpan Span => TextSpan.FromBounds(Left.Span.Start, Right.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Left, Right];

    public override string Description => "qualified type";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitQualifiedTypeSyntax(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitQualifiedTypeSyntax(this);
}
