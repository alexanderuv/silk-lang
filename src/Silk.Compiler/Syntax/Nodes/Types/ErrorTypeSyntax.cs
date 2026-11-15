using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents an error in type syntax parsing.
/// </summary>
internal sealed class ErrorTypeSyntax(TextSpan span, string message, ImmutableArray<Token> skippedTokens) : TypeSyntax
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "invalid type";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitErrorTypeSyntax(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorTypeSyntax(this);
}
