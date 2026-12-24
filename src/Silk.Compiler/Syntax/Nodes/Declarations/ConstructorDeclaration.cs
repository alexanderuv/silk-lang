using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an additional constructor, <c>init(...) { ... }</c>, in the body of a type (rule 4.6.1), which may
/// call another constructor in its header, as in <c>init(...) : self(...) { ... }</c>.
/// </summary>
internal sealed class ConstructorDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token initKeyword,
    Token openParen,
    SeparatedList<Parameter> parameters,
    Token closeParen,
    Token? colon,
    ConstructorCall? call,
    Block body) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token InitKeyword { get; } = initKeyword;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<Parameter> Parameters { get; } = parameters;
    public Token CloseParen { get; } = closeParen;
    public Token? Colon { get; } = colon;
    public ConstructorCall? Call { get; } = call;
    public Block Body { get; } = body;

    public override TextSpan Span
        => TextSpan.FromBounds(Modifiers.Length > 0 ? Modifiers[0].Span.Start : InitKeyword.Span.Start, Body.Span.End);

    public override string Description => "constructor declaration";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitConstructorDeclaration(this);
}
