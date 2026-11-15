using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a modifier on a declaration.
/// </summary>
internal sealed class Modifier(Token token, ModifierKind kind) : SyntaxNode
{
    public Token Token { get; } = token;
    public ModifierKind Kind { get; } = kind;

    public override TextSpan Span => Token.Span;
    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "modifier";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitModifier(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitModifier(this);
}
