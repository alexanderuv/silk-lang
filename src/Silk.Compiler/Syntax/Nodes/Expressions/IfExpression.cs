using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an if expression (e.g., if x > 0 { x } else { -x }).
/// </summary>
internal sealed class IfExpression : Expression
{
    public IfExpression(Token ifKeyword, Expression condition, SyntaxNode thenBranch, Token? elseKeyword, SyntaxNode? elseBranch)
    {
        IfKeyword = ifKeyword;
        Condition = condition;
        ThenBranch = thenBranch;
        ElseKeyword = elseKeyword;
        ElseBranch = elseBranch;
    }

    public Token IfKeyword { get; }
    public Expression Condition { get; }
    public SyntaxNode ThenBranch { get; }
    public Token? ElseKeyword { get; }
    public SyntaxNode? ElseBranch { get; }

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
            if (ElseBranch != null)
                yield return ElseBranch;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitIfExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitIfExpression(this);
}
