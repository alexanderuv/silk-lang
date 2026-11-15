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
internal sealed class ExpressionWhenCondition(Expression expression) : WhenCondition
{
    public Expression Expression { get; } = expression;

    public override TextSpan Span => Expression.Span;
    public override IEnumerable<SyntaxNode> Children => [Expression];

    public override string Description => "'when' value condition";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitExpressionWhenCondition(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitExpressionWhenCondition(this);
}

/// <summary>
/// A when condition using 'in' (e.g., when (x) { in 1..10 -> ... }).
/// </summary>
internal sealed class InWhenCondition(Token? bangToken, Token inKeyword, Expression range) : WhenCondition
{
    public Token? BangToken { get; } = bangToken;
    public Token InKeyword { get; } = inKeyword;
    public Expression Range { get; } = range;
    public bool IsNegated => BangToken.HasValue;

    public override TextSpan Span
    {
        get
        {
            var start = BangToken?.Span.Start ?? InKeyword.Span.Start;
            return TextSpan.FromBounds(start, Range.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children => [Range];

    public override string Description => IsNegated ? "'!in' condition" : "'in' condition";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInWhenCondition(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInWhenCondition(this);
}

/// <summary>
/// A when condition using 'is' (e.g., when (x) { is String -> ... }).
/// </summary>
internal sealed class IsWhenCondition(Token? bangToken, Token isKeyword, TypeSyntax type) : WhenCondition
{
    public Token? BangToken { get; } = bangToken;
    public Token IsKeyword { get; } = isKeyword;
    public TypeSyntax Type { get; } = type;
    public bool IsNegated => BangToken.HasValue;

    public override TextSpan Span
    {
        get
        {
            var start = BangToken?.Span.Start ?? IsKeyword.Span.Start;
            return TextSpan.FromBounds(start, Type.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children => [Type];

    public override string Description => IsNegated ? "'!is' condition" : "'is' condition";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitIsWhenCondition(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitIsWhenCondition(this);
}
