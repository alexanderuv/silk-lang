using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a type cast expression (e.g., x as Int, x as? String).
/// </summary>
internal sealed class AsExpression : Expression
{
    public AsExpression(Expression expression, Token asKeyword, Token? questionToken, TypeSyntax type)
    {
        Expression = expression;
        AsKeyword = asKeyword;
        QuestionToken = questionToken;
        Type = type;
    }

    public Expression Expression { get; }
    public Token AsKeyword { get; }
    public Token? QuestionToken { get; }
    public TypeSyntax Type { get; }
    public bool IsSafe => QuestionToken.HasValue;

    public override TextSpan Span => TextSpan.FromBounds(Expression.Span.Start, Type.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Expression, Type };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitAsExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitAsExpression(this);
}
