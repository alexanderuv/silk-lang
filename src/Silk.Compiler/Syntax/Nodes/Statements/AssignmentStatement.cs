using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents an assignment statement (<c>x = 1</c>, <c>y += 2</c>). Assignments are
/// statements, not expressions, so one never appears inside another expression.
/// </summary>
internal sealed class AssignmentStatement(
    Expression target,
    ImmutableArray<Token> operatorTokens,
    AssignmentOperatorKind kind,
    Expression value) : Statement
{
    public Expression Target { get; } = target;

    /// <summary>
    /// Gets the tokens that spell the operator: one for <c>=</c>, two for a compound
    /// operator such as <c>+=</c>.
    /// </summary>
    public ImmutableArray<Token> OperatorTokens { get; } = operatorTokens;

    public AssignmentOperatorKind Kind { get; } = kind;
    public Expression Value { get; } = value;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, Value.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Target, Value];

    public override string Description => "assignment";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitAssignmentStatement(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitAssignmentStatement(this);
}
