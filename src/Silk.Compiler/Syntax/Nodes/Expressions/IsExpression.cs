using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a type check expression (e.g., x is Int, x !is String).
/// </summary>
internal sealed class IsExpression : Expression
{
    public IsExpression(Expression expression, Token? bangToken, Token isKeyword, TypeSyntax type)
    {
        Expression = expression;
        BangToken = bangToken;
        IsKeyword = isKeyword;
        Type = type;
    }

    public Expression Expression { get; }
    public Token? BangToken { get; }
    public Token IsKeyword { get; }
    public TypeSyntax Type { get; }
    public bool IsNegated => BangToken.HasValue;

    public override TextSpan Span => TextSpan.FromBounds(Expression.Span.Start, Type.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Expression, Type };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitIsExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitIsExpression(this);
}
