using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a parenthesized type (for grouping).
/// </summary>
internal sealed class ParenthesizedTypeSyntax : TypeSyntax
{
    public ParenthesizedTypeSyntax(Token openParen, TypeSyntax innerType, Token closeParen)
    {
        OpenParen = openParen;
        InnerType = innerType;
        CloseParen = closeParen;
    }

    public Token OpenParen { get; }
    public TypeSyntax InnerType { get; }
    public Token CloseParen { get; }

    public override TextSpan Span => TextSpan.FromBounds(OpenParen.Span.Start, CloseParen.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { InnerType };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitParenthesizedTypeSyntax(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitParenthesizedTypeSyntax(this);
}
