using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a range expression (e.g., 1...10, 0..&lt;n).
/// </summary>
internal sealed class RangeExpression : Expression
{
    public RangeExpression(Expression start, ImmutableArray<Token> operatorTokens, bool isExclusive, Expression end)
    {
        Start = start;
        OperatorTokens = operatorTokens;
        IsExclusive = isExclusive;
        End = end;
    }

    public Expression Start { get; }
    public ImmutableArray<Token> OperatorTokens { get; }
    public bool IsExclusive { get; }
    public bool IsInclusive => !IsExclusive;
    public Expression End { get; }

    public override TextSpan Span => TextSpan.FromBounds(Start.Span.Start, End.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Start, End };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitRangeExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitRangeExpression(this);
}
