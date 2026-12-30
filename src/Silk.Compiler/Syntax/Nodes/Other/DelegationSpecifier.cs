using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>A base type in the header of a type.</summary>
internal abstract class DelegationSpecifier : SyntaxNode
{
    public abstract TypeSyntax Type { get; }
}

/// <summary>A base class with the arguments for its constructor: <c>Base(1)</c>.</summary>
internal sealed class ConstructorDelegation(
    TypeSyntax type,
    Token openParen,
    SeparatedList<Argument> arguments,
    Token closeParen) : DelegationSpecifier
{
    public override TypeSyntax Type { get; } = type;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<Argument> Arguments { get; } = arguments;
    public Token CloseParen { get; } = closeParen;

    public override TextSpan Span => TextSpan.FromBounds(Type.Span.Start, CloseParen.Span.End);

    public override string Description => "constructor delegation";
}

/// <summary>
/// A base type without constructor arguments, which may be a class: <c>Shape</c>, or <c>Comparable by field</c>.
/// </summary>
internal sealed class InterfaceDelegation(
    TypeSyntax type,
    Token? byKeyword,
    Expression? delegateTarget) : DelegationSpecifier
{
    public override TypeSyntax Type { get; } = type;
    public Token? ByKeyword { get; } = byKeyword;
    public Expression? DelegateTarget { get; } = delegateTarget;

    public override TextSpan Span
    {
        get
        {
            var end = DelegateTarget?.Span.End ?? Type.Span.End;
            return TextSpan.FromBounds(Type.Span.Start, end);
        }
    }

    public override string Description => "interface delegation";
}
