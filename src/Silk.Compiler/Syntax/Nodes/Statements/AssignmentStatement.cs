using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>An assignment, which is no expression and so never appears in one.</summary>
internal sealed class AssignmentStatement(
    Expression target,
    ImmutableArray<Token> operatorTokens,
    AssignmentOperatorKind kind,
    Expression value) : Statement
{
    public Expression Target { get; } = target;

    /// <summary>Gets the tokens of the operator, of which <c>+=</c> has two.</summary>
    public ImmutableArray<Token> OperatorTokens { get; } = operatorTokens;

    public AssignmentOperatorKind Kind { get; } = kind;
    public Expression Value { get; } = value;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, Value.Span.End);

    public override string Description => "assignment";
}
