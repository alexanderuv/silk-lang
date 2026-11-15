using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an if expression (e.g., if x > 0 { x } else { -x }).
/// </summary>
internal sealed class IfExpression(
    Token ifKeyword,
    Expression condition,
    SyntaxNode thenBranch,
    Token? elseKeyword,
    SyntaxNode? elseBranch) : Expression
{
    public Token IfKeyword { get; } = ifKeyword;
    public Expression Condition { get; } = condition;
    public SyntaxNode ThenBranch { get; } = thenBranch;
    public Token? ElseKeyword { get; } = elseKeyword;
    public SyntaxNode? ElseBranch { get; } = elseBranch;

    public override TextSpan Span
    {
        get
        {
            var end = ElseBranch?.Span.End ?? ThenBranch.Span.End;
            return TextSpan.FromBounds(IfKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            yield return Condition;
            yield return ThenBranch;
            if (ElseBranch is not null)
                yield return ElseBranch;
        }
    }

    public override string Description => "'if' expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitIfExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitIfExpression(this);
}
