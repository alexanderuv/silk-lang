using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a block of statements.
/// </summary>
internal sealed class Block : SyntaxNode
{
    public Block(Token openBrace, ImmutableArray<SyntaxNode> statements, Token closeBrace)
    {
        OpenBrace = openBrace;
        Statements = statements;
        CloseBrace = closeBrace;
    }

    public Token OpenBrace { get; }
    public ImmutableArray<SyntaxNode> Statements { get; }
    public Token CloseBrace { get; }

    public override TextSpan Span => TextSpan.FromBounds(OpenBrace.Span.Start, CloseBrace.Span.End);
    public override IEnumerable<SyntaxNode> Children => Statements;

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBlock(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitBlock(this);
}
