using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an assignment expression (e.g., x = 1, y += 2).
/// </summary>
internal sealed class AssignmentExpression : Expression
{
    public AssignmentExpression(Expression target, ImmutableArray<Token> operatorTokens, AssignmentOperatorKind kind, Expression value)
    {
        Target = target;
        OperatorTokens = operatorTokens;
        Kind = kind;
        Value = value;
    }

    public Expression Target { get; }
    public ImmutableArray<Token> OperatorTokens { get; }
    public AssignmentOperatorKind Kind { get; }
    public Expression Value { get; }

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, Value.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Target, Value };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitAssignmentExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitAssignmentExpression(this);
}
