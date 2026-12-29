using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an abandoned statement, or the rest of a line skipped after a statement, as the expression of an
/// expression statement; or an expression parsed on its own that failed.
/// </summary>
internal sealed class ErrorExpression(TextSpan span, string message, ImmutableArray<Token> skippedTokens) : Expression
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;

    /// <summary>
    /// Gets the tokens the abandoned construct consumed and skipped, which only say what text the node covers.
    /// </summary>
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    public override string Description => "invalid expression";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorExpression(this);
}
