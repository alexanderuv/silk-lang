using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents an error in type syntax parsing.
/// </summary>
internal sealed class ErrorTypeSyntax : TypeSyntax
{
    public ErrorTypeSyntax(TextSpan span, string message, ImmutableArray<Token> skippedTokens)
    {
        Span = span;
        Message = message;
        SkippedTokens = skippedTokens;
    }

    public override TextSpan Span { get; }
    public string Message { get; }
    public ImmutableArray<Token> SkippedTokens { get; }

    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitErrorTypeSyntax(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitErrorTypeSyntax(this);
}
