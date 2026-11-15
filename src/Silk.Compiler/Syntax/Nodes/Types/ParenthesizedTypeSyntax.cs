using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a parenthesized type (for grouping).
/// </summary>
internal sealed class ParenthesizedTypeSyntax(Token openParen, TypeSyntax innerType, ErrorNode? skipped, Token closeParen) : TypeSyntax
{
    public Token OpenParen { get; } = openParen;
    public TypeSyntax InnerType { get; } = innerType;

    /// <summary>
    /// Gets the tokens recovery skipped before the closer, as one error node, or
    /// <see langword="null"/> when none were skipped.
    /// </summary>
    public ErrorNode? Skipped { get; } = skipped;

    public Token CloseParen { get; } = closeParen;

    public override TextSpan Span => TextSpan.FromBounds(OpenParen.Span.Start, CloseParen.Span.End);
    public override IEnumerable<SyntaxNode> Children => Skipped is null ? [InnerType] : [InnerType, Skipped];

    public override string Description => "parenthesized type";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitParenthesizedTypeSyntax(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitParenthesizedTypeSyntax(this);
}
