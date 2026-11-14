using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a binary operation (e.g., a + b, x &amp;&amp; y).
/// </summary>
internal sealed class BinaryExpression : Expression
{
    public BinaryExpression(Expression left, BinaryOperator @operator, Expression right)
    {
        Left = left;
        Operator = @operator;
        Right = right;
    }

    public Expression Left { get; }
    public BinaryOperator Operator { get; }
    public Expression Right { get; }

    public override TextSpan Span => TextSpan.FromBounds(Left.Span.Start, Right.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Left, Operator, Right };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBinaryExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitBinaryExpression(this);
}
