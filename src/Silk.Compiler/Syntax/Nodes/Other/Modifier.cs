using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a modifier on a declaration.
/// </summary>
internal sealed class Modifier : SyntaxNode
{
    public Modifier(Token token, ModifierKind kind)
    {
        Token = token;
        Kind = kind;
    }

    public Token Token { get; }
    public ModifierKind Kind { get; }

    public override TextSpan Span => Token.Span;
    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitModifier(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitModifier(this);
}
