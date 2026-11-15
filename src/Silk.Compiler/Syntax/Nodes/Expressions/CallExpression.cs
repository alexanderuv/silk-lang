using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a function or method call expression.
/// </summary>
internal sealed class CallExpression(
    Expression callee,
    Token openParen,
    SeparatedList<Argument> arguments,
    Token closeParen,
    LambdaExpression? trailingLambda) : Expression
{
    public Expression Callee { get; } = callee;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<Argument> Arguments { get; } = arguments;
    public Token CloseParen { get; } = closeParen;
    public LambdaExpression? TrailingLambda { get; } = trailingLambda;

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
            foreach (var arg in Arguments.Nodes)
                yield return arg;
            if (TrailingLambda is not null)
                yield return TrailingLambda;
        }
    }

    public override string Description => "call";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitCallExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitCallExpression(this);
}

/// <summary>
/// Represents an argument in a call expression.
/// </summary>
internal sealed class Argument(Token? name, Token? colon, Expression expression) : SyntaxNode
{
    /// <summary>Gets the parameter name of a named argument (<c>name: value</c>), if any.</summary>
    public Token? Name { get; } = name;
    public Token? Colon { get; } = colon;
    public Expression Expression { get; } = expression;

    public override TextSpan Span
    {
        get
        {
            var start = Name?.Span.Start ?? Expression.Span.Start;
            return TextSpan.FromBounds(start, Expression.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children => [Expression];

    public override string Description => "argument";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitArgument(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitArgument(this);
}
