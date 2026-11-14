using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a return expression (<c>return</c>, <c>return value</c>,
/// <c>return@label</c> or <c>return@label value</c>).
/// </summary>
internal sealed class ReturnExpression : Expression
{
    public ReturnExpression(Token returnKeyword, Token? atToken, Token? label, Expression? value)
    {
        ReturnKeyword = returnKeyword;
        AtToken = atToken;
        Label = label;
        Value = value;
    }

    public Token ReturnKeyword { get; }
    public Token? AtToken { get; }

    /// <summary>
    /// Gets the label of the lambda or function to return from, if any.
    /// </summary>
    public Token? Label { get; }

    public Expression? Value { get; }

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
            if (Value != null)
                yield return Value;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitReturnExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitReturnExpression(this);
}

/// <summary>
/// Represents a break expression.
/// </summary>
internal sealed class BreakExpression : Expression
{
    public BreakExpression(Token breakKeyword, Token? atToken, Token? label)
    {
        BreakKeyword = breakKeyword;
        AtToken = atToken;
        Label = label;
    }

    public Token BreakKeyword { get; }
    public Token? AtToken { get; }
    public Token? Label { get; }

    public override TextSpan Span
    {
        get
        {
            var end = Label?.Span.End ?? AtToken?.Span.End ?? BreakKeyword.Span.End;
            return TextSpan.FromBounds(BreakKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBreakExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitBreakExpression(this);
}

/// <summary>
/// Represents a continue expression.
/// </summary>
internal sealed class ContinueExpression : Expression
{
    public ContinueExpression(Token continueKeyword, Token? atToken, Token? label)
    {
        ContinueKeyword = continueKeyword;
        AtToken = atToken;
        Label = label;
    }

    public Token ContinueKeyword { get; }
    public Token? AtToken { get; }
    public Token? Label { get; }

    public override TextSpan Span
    {
        get
        {
            var end = Label?.Span.End ?? AtToken?.Span.End ?? ContinueKeyword.Span.End;
            return TextSpan.FromBounds(ContinueKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitContinueExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitContinueExpression(this);
}

/// <summary>
/// Represents a throw expression.
/// </summary>
internal sealed class ThrowExpression : Expression
{
    public ThrowExpression(Token throwKeyword, Expression expression)
    {
        ThrowKeyword = throwKeyword;
        Expression = expression;
    }

    public Token ThrowKeyword { get; }
    public Expression Expression { get; }

    public override TextSpan Span => TextSpan.FromBounds(ThrowKeyword.Span.Start, Expression.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Expression };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitThrowExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitThrowExpression(this);
}
