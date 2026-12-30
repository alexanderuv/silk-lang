using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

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

    public override string Description => "call";
}

internal sealed class Argument(Token? name, Token? colon, Token? ampersand, Expression expression) : SyntaxNode
{
    public Token? Name { get; } = name;
    public Token? Colon { get; } = colon;

    /// <summary>Gets the <c>&amp;</c> before an argument that passes a variable instead of a value.</summary>
    public Token? Ampersand { get; } = ampersand;

    public Expression Expression { get; } = expression;

    public override TextSpan Span
    {
        get
        {
            var start = (Name ?? Ampersand)?.Span.Start ?? Expression.Span.Start;
            return TextSpan.FromBounds(start, Expression.Span.End);
        }
    }

    public override string Description => "argument";
}
