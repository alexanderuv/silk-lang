using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal sealed class LambdaExpression(
    Token openBrace,
    SeparatedList<LambdaParameter> parameters,
    ImmutableArray<Token> arrowTokens,
    ImmutableArray<Statement> statements,
    ImmutableArray<Token> semicolons,
    Token closeBrace) : Expression
{
    public Token OpenBrace { get; } = openBrace;

    public SeparatedList<LambdaParameter> Parameters { get; } = parameters;

    /// <summary>Gets the <c>-</c> and <c>&gt;</c> after the parameters, or none if the lambda has no arrow.</summary>
    public ImmutableArray<Token> ArrowTokens { get; } = arrowTokens;

    public ImmutableArray<Statement> Statements { get; } = statements;

    public ImmutableArray<Token> Semicolons { get; } = semicolons;

    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(OpenBrace.Span.Start, CloseBrace.Span.End);

    public override string Description => "lambda expression";
}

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
}
