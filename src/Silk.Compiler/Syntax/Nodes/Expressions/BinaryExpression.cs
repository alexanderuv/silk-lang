using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a binary operation (e.g., a + b, x &amp;&amp; y).
/// </summary>
internal sealed class BinaryExpression(Expression left, BinaryOperator @operator, Expression right) : Expression
{
    public Expression Left { get; } = left;
    public BinaryOperator Operator { get; } = @operator;
    public Expression Right { get; } = right;

    public override TextSpan Span => TextSpan.FromBounds(Left.Span.Start, Right.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Left, Operator, Right];

    public override string Description => "binary expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBinaryExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitBinaryExpression(this);
}
