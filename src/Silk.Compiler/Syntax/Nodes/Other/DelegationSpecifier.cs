using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Base class for delegation specifiers in class/struct declarations.
/// </summary>
internal abstract class DelegationSpecifier : SyntaxNode
{
    /// <summary>Gets the type that is listed.</summary>
    public abstract TypeSyntax Type { get; }
}

/// <summary>
/// Represents a constructor delegation to a base class.
/// </summary>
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

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitConstructorDelegation(this);
}

/// <summary>
/// Represents an interface delegation (e.g., : Comparable by field).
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

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInterfaceDelegation(this);
}
