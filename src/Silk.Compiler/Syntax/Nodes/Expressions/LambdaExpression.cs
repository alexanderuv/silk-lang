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
    Token openBrace,
    SeparatedList<LambdaParameter> parameters,
    ImmutableArray<Token> arrowTokens,
    ImmutableArray<Statement> statements,
    ImmutableArray<Token> semicolons,
    Token closeBrace) : Expression
{
    public Token OpenBrace { get; } = openBrace;

    /// <summary>
    /// Gets the explicit parameters and the commas between them; empty when the lambda
    /// declares none.
    /// </summary>
    public SeparatedList<LambdaParameter> Parameters { get; } = parameters;

    /// <summary>
    /// Gets the <c>-</c> and <c>&gt;</c> that spell the <c>-&gt;</c> after the parameters;
    /// empty when the lambda has no <c>-&gt;</c>.
    /// </summary>
    public ImmutableArray<Token> ArrowTokens { get; } = arrowTokens;

    /// <summary>
    /// Gets the statements of the lambda's body, which is written between its own braces.
    /// </summary>
    public ImmutableArray<Statement> Statements { get; } = statements;

    /// <summary>
    /// Gets the <c>;</c> written after statements, as <see cref="Block.Semicolons"/> does.
    /// </summary>
    public ImmutableArray<Token> Semicolons { get; } = semicolons;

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
