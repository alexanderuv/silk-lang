using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// An <c>init { ... }</c>, which runs while an object is created. It can't have modifiers, which the binder reports.
/// </summary>
internal sealed class InitializerBlock(ImmutableArray<Modifier> modifiers, Token initKeyword, Block body) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token InitKeyword { get; } = initKeyword;
    public Block Body { get; } = body;

    public override TextSpan Span
        => TextSpan.FromBounds(Modifiers.Length > 0 ? Modifiers[0].Span.Start : InitKeyword.Span.Start, Body.Span.End);

    public override string Description => "initializer block";
}
