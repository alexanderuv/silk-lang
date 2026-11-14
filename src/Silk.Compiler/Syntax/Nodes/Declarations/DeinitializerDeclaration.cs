using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a deinitializer (destructor) declaration.
/// </summary>
internal sealed class DeinitializerDeclaration : Declaration
{
    public DeinitializerDeclaration(Token deinitKeyword, Block body)
    {
        DeinitKeyword = deinitKeyword;
        Body = body;
    }

    public Token DeinitKeyword { get; }
    public Block Body { get; }

    public override TextSpan Span => TextSpan.FromBounds(DeinitKeyword.Span.Start, Body.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Body };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitDeinitializerDeclaration(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitDeinitializerDeclaration(this);
}
