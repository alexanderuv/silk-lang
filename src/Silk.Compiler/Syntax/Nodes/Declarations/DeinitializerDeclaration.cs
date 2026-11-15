using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a deinitializer (destructor) declaration.
/// </summary>
internal sealed class DeinitializerDeclaration(Token deinitKeyword, Block body) : Declaration
{
    public Token DeinitKeyword { get; } = deinitKeyword;
    public Block Body { get; } = body;

    public override TextSpan Span => TextSpan.FromBounds(DeinitKeyword.Span.Start, Body.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Body];

    public override string Description => "deinitializer declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitDeinitializerDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitDeinitializerDeclaration(this);
}
