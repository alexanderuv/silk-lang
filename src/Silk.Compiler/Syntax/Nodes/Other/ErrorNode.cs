using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents an abandoned declaration or type member, or a run of tokens that starts none.
/// </summary>
internal sealed class ErrorNode(
    TextSpan span,
    string message,
    ImmutableArray<Token> skippedTokens) : SyntaxNode
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;

    /// <summary>
    /// Gets the tokens the abandoned construct consumed and skipped.
    /// </summary>
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    /// <summary>
    /// Gets the declaration the abandoned construct started, if it started one.
    /// </summary>
    public AbandonedDeclaration? Declaration => AbandonedDeclaration.From(SkippedTokens);

    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "invalid syntax";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitErrorNode(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorNode(this);
}
