using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a lambda expression.
/// </summary>
internal sealed class LambdaExpression(
    ImmutableArray<LambdaParameter> parameters,
    ImmutableArray<Token> commas,
    ImmutableArray<Token> arrowTokens,
    Block body) : Expression
{
    /// <summary>Gets the lambda's <c>{</c>, which its <see cref="Body"/> holds.</summary>
    public Token OpenBrace => Body.OpenBrace;

    public ImmutableArray<LambdaParameter> Parameters { get; } = parameters;

    /// <summary>Gets the <c>,</c> tokens between the parameters.</summary>
    public ImmutableArray<Token> Commas { get; } = commas;

    /// <summary>Gets the two tokens of the <c>-&gt;</c>, or none for a lambda without one.</summary>
    public ImmutableArray<Token> ArrowTokens { get; } = arrowTokens;

    /// <summary>
    /// Gets the lambda's body: the block from its <c>{</c> to its <c>}</c>, whose statements
    /// follow the parameters and arrow, if any.
    /// </summary>
    public Block Body { get; } = body;

    /// <summary>Gets the lambda's <c>}</c>, which its <see cref="Body"/> holds.</summary>
    public Token CloseBrace => Body.CloseBrace;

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

    public override string Description => "lambda expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitLambdaExpression(this);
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

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Type is not null)
                yield return Type;
        }
    }

    public override string Description => "lambda parameter";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitLambdaParameter(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitLambdaParameter(this);
}
