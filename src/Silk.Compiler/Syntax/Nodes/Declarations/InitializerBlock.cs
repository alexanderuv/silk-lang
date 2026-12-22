using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an initializer block, <c>init { ... }</c>: code that runs while an object is created (rule 4.6.1).
/// </summary>
/// <param name="modifiers">The modifiers, which the block cannot have and the binder reports (rule 4.5.5).</param>
/// <param name="initKeyword">The <c>init</c>.</param>
/// <param name="body">The code.</param>
internal sealed class InitializerBlock(ImmutableArray<Modifier> modifiers, Token initKeyword, Block body) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token InitKeyword { get; } = initKeyword;
    public Block Body { get; } = body;

    public override TextSpan Span
        => TextSpan.FromBounds(Modifiers.Length > 0 ? Modifiers[0].Span.Start : InitKeyword.Span.Start, Body.Span.End);

    public override string Description => "initializer block";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInitializerBlock(this);
}
