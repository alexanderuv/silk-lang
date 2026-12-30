using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// The <c>self(...)</c> or <c>super(...)</c> in the header of a constructor, which calls another one of the type or one
/// of the base class.
/// </summary>
internal sealed class ConstructorCall(
    Token keyword,
    Token openParen,
    SeparatedList<Argument> arguments,
    Token closeParen) : SyntaxNode
{
    public Token Keyword { get; } = keyword;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<Argument> Arguments { get; } = arguments;
    public Token CloseParen { get; } = closeParen;

    /// <summary>Gets whether another constructor of the type initializes the object, and not this one.</summary>
    public bool IsDelegation => Keyword.Kind == TokenKind.SelfKeyword;

    public override TextSpan Span => TextSpan.FromBounds(Keyword.Span.Start, CloseParen.Span.End);

    public override string Description => "constructor call";
}
