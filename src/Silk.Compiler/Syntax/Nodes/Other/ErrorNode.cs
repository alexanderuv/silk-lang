using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents text that is no declaration or type member, because of a syntax error in it. What it was meant to declare is not known.
/// </summary>
internal sealed class ErrorNode(TextSpan span, string message, ImmutableArray<Token> skippedTokens) : SyntaxNode
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;

    /// <summary>
    /// Gets the tokens of the text, which only say what the node covers.
    /// </summary>
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    public override string Description => "invalid syntax";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorNode(this);
}
