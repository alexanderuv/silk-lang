using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a general error node for error recovery.
/// </summary>
internal sealed class ErrorNode : SyntaxNode
{
    public ErrorNode(TextSpan span, string message, ImmutableArray<SyntaxNode> partialChildren, ImmutableArray<Token> skippedTokens)
    {
        Span = span;
        Message = message;
        PartialChildren = partialChildren;
        SkippedTokens = skippedTokens;
    }

    public override TextSpan Span { get; }
    public string Message { get; }
    public ImmutableArray<SyntaxNode> PartialChildren { get; }
    public ImmutableArray<Token> SkippedTokens { get; }

    public override IEnumerable<SyntaxNode> Children => PartialChildren;

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitErrorNode(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitErrorNode(this);
}
