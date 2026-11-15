using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents an expression used as a statement.
/// </summary>
internal sealed class ExpressionStatement(Expression expression, Token? semicolon) : Statement
{
    public Expression Expression { get; } = expression;
    public Token? Semicolon { get; } = semicolon;

    public override TextSpan Span
    {
        get
        {
            var end = Semicolon?.Span.End ?? Expression.Span.End;
            return TextSpan.FromBounds(Expression.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => [Expression];

    public override string Description => "expression statement";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitExpressionStatement(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitExpressionStatement(this);
}
