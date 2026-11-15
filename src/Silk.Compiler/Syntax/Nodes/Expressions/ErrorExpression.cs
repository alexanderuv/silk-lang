using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an error in expression parsing.
/// </summary>
internal sealed class ErrorExpression(TextSpan span, string message, ImmutableArray<Token> skippedTokens) : Expression
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "invalid expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitErrorExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorExpression(this);
}
