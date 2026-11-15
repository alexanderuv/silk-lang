using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a block of statements.
/// </summary>
internal sealed class Block(
    Token openBrace,
    ImmutableArray<Statement> statements,
    ImmutableArray<Token> separators,
    Token closeBrace) : SyntaxNode
{
    public Token OpenBrace { get; } = openBrace;
    public ImmutableArray<Statement> Statements { get; } = statements;

    /// <summary>Gets the <c>;</c> tokens that end statements, in source order.</summary>
    public ImmutableArray<Token> Separators { get; } = separators;

    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(OpenBrace.Span.Start, CloseBrace.Span.End);
    public override IEnumerable<SyntaxNode> Children => Statements;

    public override string Description => "block";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBlock(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitBlock(this);
}
