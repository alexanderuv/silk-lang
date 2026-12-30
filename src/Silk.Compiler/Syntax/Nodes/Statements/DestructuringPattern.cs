using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// The names that a value is taken apart into: the <c>(key, value)</c> in <c>for (key, value) in pairs</c>.
/// </summary>
internal sealed class DestructuringPattern(
    Token openParen,
    ImmutableArray<Token> names,
    ImmutableArray<Token> commas,
    Token closeParen) : SyntaxNode
{
    public Token OpenParen { get; } = openParen;

    public ImmutableArray<Token> Names { get; } = names;

    public ImmutableArray<Token> Commas { get; } = commas;

    public Token CloseParen { get; } = closeParen;

    public override TextSpan Span => TextSpan.FromBounds(OpenParen.Span.Start, CloseParen.Span.End);

    public override string Description => "destructuring pattern";
}
