using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Base class for when condition types.
/// </summary>
internal abstract class WhenCondition : SyntaxNode
{
}

/// <summary>
/// A when condition that is an expression (e.g., when { x > 0 -> ... }).
/// </summary>
internal sealed class ExpressionWhenCondition : WhenCondition
{
    public ExpressionWhenCondition(Expression expression)
    {
        Expression = expression;
    }

    public Expression Expression { get; }

    public override TextSpan Span => Expression.Span;
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Expression };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitExpressionWhenCondition(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitExpressionWhenCondition(this);
}

/// <summary>
/// A when condition using 'in' (e.g., when (x) { in 1..10 -> ... }).
/// </summary>
internal sealed class InWhenCondition : WhenCondition
{
    public InWhenCondition(Token? bangToken, Token inKeyword, Expression range)
    {
        BangToken = bangToken;
        InKeyword = inKeyword;
        Range = range;
    }

    public Token? BangToken { get; }
    public Token InKeyword { get; }
    public Expression Range { get; }
    public bool IsNegated => BangToken.HasValue;

    public override TextSpan Span
    {
        get
        {
            var start = BangToken?.Span.Start ?? InKeyword.Span.Start;
            return TextSpan.FromBounds(start, Range.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Range };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInWhenCondition(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitInWhenCondition(this);
}

/// <summary>
/// A when condition using 'is' (e.g., when (x) { is String -> ... }).
/// </summary>
internal sealed class IsWhenCondition : WhenCondition
{
    public IsWhenCondition(Token? bangToken, Token isKeyword, TypeSyntax type)
    {
        BangToken = bangToken;
        IsKeyword = isKeyword;
        Type = type;
    }

    public Token? BangToken { get; }
    public Token IsKeyword { get; }
    public TypeSyntax Type { get; }
    public bool IsNegated => BangToken.HasValue;

    public override TextSpan Span
    {
        get
        {
            var start = BangToken?.Span.Start ?? IsKeyword.Span.Start;
            return TextSpan.FromBounds(start, Type.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Type };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitIsWhenCondition(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitIsWhenCondition(this);
}
