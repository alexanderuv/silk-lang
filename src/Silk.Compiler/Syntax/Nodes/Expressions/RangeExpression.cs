using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a range expression (e.g., 1...10, 0..&lt;n).
/// </summary>
internal sealed class RangeExpression(
    Expression start,
    ImmutableArray<Token> operatorTokens,
    bool isExclusive,
    Expression end) : Expression
{
    public Expression Start { get; } = start;
    public ImmutableArray<Token> OperatorTokens { get; } = operatorTokens;
    public bool IsExclusive { get; } = isExclusive;
    public bool IsInclusive => !IsExclusive;
    public Expression End { get; } = end;

    public override TextSpan Span => TextSpan.FromBounds(Start.Span.Start, End.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Start, End];

    public override string Description => "range";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitRangeExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitRangeExpression(this);
}
