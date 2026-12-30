using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal abstract class WhenCondition : SyntaxNode
{
}

/// <summary>The <c>x > 0</c> in <c>when { x > 0 -> ... }</c>.</summary>
internal sealed class ExpressionWhenCondition(Expression expression) : WhenCondition
{
    public Expression Expression { get; } = expression;

    public override TextSpan Span => Expression.Span;

    public override string Description => "'when' value condition";
}

/// <summary>The <c>in 1..10</c> in <c>when (x) { in 1..10 -> ... }</c>.</summary>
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

    public override string Description => IsNegated ? "'!in' condition" : "'in' condition";
}

/// <summary>The <c>is String</c> in <c>when (x) { is String -> ... }</c>.</summary>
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

    public override string Description => IsNegated ? "'!is' condition" : "'is' condition";
}
