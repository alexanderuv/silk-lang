using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents the call in the header of an additional constructor: <c>self(...)</c>, which calls another
/// constructor of the type (rule 4.6), or <c>super(...)</c>, which calls one of the base class (rule 4.7.2).
/// </summary>
internal sealed class ConstructorCall(
    Token keyword,
    Token openParen,
    SeparatedList<Argument> arguments,
    Token closeParen) : SyntaxNode
{
    /// <summary>Gets the <c>self</c> or <c>super</c>.</summary>
    public Token Keyword { get; } = keyword;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<Argument> Arguments { get; } = arguments;
    public Token CloseParen { get; } = closeParen;

    /// <summary>
    /// Gets whether it is <c>self(...)</c>, so that the constructor leaves it to another one of the type to
    /// initialize the object.
    /// </summary>
    public bool IsDelegation => Keyword.Kind == TokenKind.SelfKeyword;

    public override TextSpan Span => TextSpan.FromBounds(Keyword.Span.Start, CloseParen.Span.End);

    public override string Description => "constructor call";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitConstructorCall(this);
}
