using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a return expression (<c>return</c>, <c>return value</c>,
/// <c>return@label</c> or <c>return@label value</c>).
/// </summary>
internal sealed class ReturnExpression(Token returnKeyword, Token? atToken, Token? label, Expression? value) : Expression
{
    public Token ReturnKeyword { get; } = returnKeyword;
    public Token? AtToken { get; } = atToken;

    /// <summary>
    /// Gets the label of the lambda or function to return from, if any.
    /// </summary>
    public Token? Label { get; } = label;

    public Expression? Value { get; } = value;

    public override TextSpan Span
    {
        get
        {
            var end = Value?.Span.End ?? Label?.Span.End ?? AtToken?.Span.End ?? ReturnKeyword.Span.End;
            return TextSpan.FromBounds(ReturnKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Value is not null)
                yield return Value;
        }
    }

    public override string Description => "'return' expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitReturnExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitReturnExpression(this);
}

/// <summary>
/// Represents a break expression.
/// </summary>
internal sealed class BreakExpression(Token breakKeyword, Token? atToken, Token? label) : Expression
{
    public Token BreakKeyword { get; } = breakKeyword;
    public Token? AtToken { get; } = atToken;
    public Token? Label { get; } = label;

    public override TextSpan Span
    {
        get
        {
            var end = Label?.Span.End ?? AtToken?.Span.End ?? BreakKeyword.Span.End;
            return TextSpan.FromBounds(BreakKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "'break' expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBreakExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitBreakExpression(this);
}

/// <summary>
/// Represents a continue expression.
/// </summary>
internal sealed class ContinueExpression(Token continueKeyword, Token? atToken, Token? label) : Expression
{
    public Token ContinueKeyword { get; } = continueKeyword;
    public Token? AtToken { get; } = atToken;
    public Token? Label { get; } = label;

    public override TextSpan Span
    {
        get
        {
            var end = Label?.Span.End ?? AtToken?.Span.End ?? ContinueKeyword.Span.End;
            return TextSpan.FromBounds(ContinueKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "'continue' expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitContinueExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitContinueExpression(this);
}

/// <summary>
/// Represents a throw expression.
/// </summary>
internal sealed class ThrowExpression(Token throwKeyword, Expression expression) : Expression
{
    public Token ThrowKeyword { get; } = throwKeyword;
    public Expression Expression { get; } = expression;

    public override TextSpan Span => TextSpan.FromBounds(ThrowKeyword.Span.Start, Expression.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Expression];

    public override string Description => "'throw' expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitThrowExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitThrowExpression(this);
}
