using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a function or method call expression.
/// </summary>
internal sealed class CallExpression : Expression
{
    public CallExpression(
        Expression callee,
        Token openParen,
        SeparatedList<Argument> arguments,
        Token closeParen,
        LambdaExpression? trailingLambda)
    {
        Callee = callee;
        OpenParen = openParen;
        Arguments = arguments;
        CloseParen = closeParen;
        TrailingLambda = trailingLambda;
    }

    public Expression Callee { get; }
    public Token OpenParen { get; }
    public SeparatedList<Argument> Arguments { get; }
    public Token CloseParen { get; }
    public LambdaExpression? TrailingLambda { get; }

    public override TextSpan Span
    {
        get
        {
            var end = TrailingLambda?.Span.End ?? CloseParen.Span.End;
            return TextSpan.FromBounds(Callee.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            yield return Callee;
            foreach (var arg in Arguments)
                yield return arg;
            if (TrailingLambda != null)
                yield return TrailingLambda;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitCallExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitCallExpression(this);
}

/// <summary>
/// Represents an argument in a call expression.
/// </summary>
internal sealed class Argument : SyntaxNode
{
    public Argument(Token? label, Token? colon, Expression expression)
    {
        Label = label;
        Colon = colon;
        Expression = expression;
    }

    public Token? Label { get; }
    public Token? Colon { get; }
    public Expression Expression { get; }

    public override TextSpan Span
    {
        get
        {
            var start = Label?.Span.Start ?? Expression.Span.Start;
            return TextSpan.FromBounds(start, Expression.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Expression };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitArgument(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitArgument(this);
}
