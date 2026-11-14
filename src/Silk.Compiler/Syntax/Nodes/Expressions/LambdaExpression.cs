using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a lambda expression.
/// </summary>
internal sealed class LambdaExpression : Expression
{
    public LambdaExpression(
        Token openBrace,
        ImmutableArray<LambdaParameter> parameters,
        Token? arrowToken,
        SyntaxNode body,
        Token closeBrace)
    {
        OpenBrace = openBrace;
        Parameters = parameters;
        ArrowToken = arrowToken;
        Body = body;
        CloseBrace = closeBrace;
    }

    public Token OpenBrace { get; }
    public ImmutableArray<LambdaParameter> Parameters { get; }
    public Token? ArrowToken { get; }
    public SyntaxNode Body { get; }
    public Token CloseBrace { get; }

    public override TextSpan Span => TextSpan.FromBounds(OpenBrace.Span.Start, CloseBrace.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var param in Parameters)
                yield return param;
            yield return Body;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitLambdaExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitLambdaExpression(this);
}

/// <summary>
/// Represents a parameter in a lambda expression.
/// </summary>
internal sealed class LambdaParameter : SyntaxNode
{
    public LambdaParameter(Token name, Token? colon, TypeSyntax? type)
    {
        Name = name;
        Colon = colon;
        Type = type;
    }

    public Token Name { get; }
    public Token? Colon { get; }
    public TypeSyntax? Type { get; }

    public override TextSpan Span
    {
        get
        {
            var end = Type?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(Name.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Type != null)
                yield return Type;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitLambdaParameter(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitLambdaParameter(this);
}
