using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an error in expression parsing.
/// </summary>
internal sealed class ErrorExpression : Expression
{
    public ErrorExpression(TextSpan span, string message, ImmutableArray<Token> skippedTokens)
    {
        Span = span;
        Message = message;
        SkippedTokens = skippedTokens;
    }

    public override TextSpan Span { get; }
    public string Message { get; }
    public ImmutableArray<Token> SkippedTokens { get; }

    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitErrorExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitErrorExpression(this);
}
