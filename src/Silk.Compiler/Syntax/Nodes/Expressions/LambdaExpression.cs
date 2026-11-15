using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a lambda expression.
/// </summary>
internal sealed class LambdaExpression(
    Token openBrace,
    ImmutableArray<LambdaParameter> parameters,
    Token? arrowToken,
    SyntaxNode body,
    Token closeBrace) : Expression
{
    public Token OpenBrace { get; } = openBrace;
    public ImmutableArray<LambdaParameter> Parameters { get; } = parameters;
    public Token? ArrowToken { get; } = arrowToken;
    public SyntaxNode Body { get; } = body;
    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(OpenBrace.Span.Start, CloseBrace.Span.End);

    public override string Description => "lambda expression";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitLambdaExpression(this);
}

/// <summary>
/// Represents a parameter in a lambda expression.
/// </summary>
internal sealed class LambdaParameter(Token name, Token? colon, TypeSyntax? type) : SyntaxNode
{
    public Token Name { get; } = name;
    public Token? Colon { get; } = colon;
    public TypeSyntax? Type { get; } = type;

    public override TextSpan Span
    {
        get
        {
            var end = Type?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(Name.Span.Start, end);
        }
    }

    public override string Description => "lambda parameter";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitLambdaParameter(this);
}
