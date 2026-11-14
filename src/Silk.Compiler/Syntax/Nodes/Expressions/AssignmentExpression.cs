using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an assignment expression (e.g., x = 1, y += 2).
/// </summary>
internal sealed class AssignmentExpression(
    Expression target,
    ImmutableArray<Token> operatorTokens,
    AssignmentOperatorKind kind,
    Expression value) : Expression
{
    public Expression Target { get; } = target;
    public ImmutableArray<Token> OperatorTokens { get; } = operatorTokens;
    public AssignmentOperatorKind Kind { get; } = kind;
    public Expression Value { get; } = value;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, Value.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Target, Value];

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitAssignmentExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitAssignmentExpression(this);
}
