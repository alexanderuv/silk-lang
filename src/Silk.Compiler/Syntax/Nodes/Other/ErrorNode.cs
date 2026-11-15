using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a general error node for error recovery.
/// </summary>
internal sealed class ErrorNode(
    TextSpan span,
    string message,
    ImmutableArray<SyntaxNode> partialChildren,
    ImmutableArray<Token> skippedTokens) : SyntaxNode
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;
    public ImmutableArray<SyntaxNode> PartialChildren { get; } = partialChildren;
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    public override IEnumerable<SyntaxNode> Children => PartialChildren;

    public override string Description => "invalid syntax";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitErrorNode(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorNode(this);
}
