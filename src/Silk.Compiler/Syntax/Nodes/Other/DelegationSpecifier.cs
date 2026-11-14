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
}

/// <summary>
/// Represents a constructor delegation to a base class.
/// </summary>
internal sealed class ConstructorDelegation : DelegationSpecifier
{
    public ConstructorDelegation(TypeSyntax type, Token openParen, SeparatedList<Argument> arguments, Token closeParen)
    {
        Type = type;
        OpenParen = openParen;
        Arguments = arguments;
        CloseParen = closeParen;
    }

    public TypeSyntax Type { get; }
    public Token OpenParen { get; }
    public SeparatedList<Argument> Arguments { get; }
    public Token CloseParen { get; }

    public override TextSpan Span => TextSpan.FromBounds(Type.Span.Start, CloseParen.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            yield return Type;
            foreach (var arg in Arguments)
                yield return arg;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitConstructorDelegation(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitConstructorDelegation(this);
}

/// <summary>
/// Represents an interface delegation (e.g., : Comparable by field).
/// </summary>
internal sealed class InterfaceDelegation : DelegationSpecifier
{
    public InterfaceDelegation(TypeSyntax type, Token? byKeyword, Expression? delegateTarget)
    {
        Type = type;
        ByKeyword = byKeyword;
        DelegateTarget = delegateTarget;
    }

    public TypeSyntax Type { get; }
    public Token? ByKeyword { get; }
    public Expression? DelegateTarget { get; }

    public override TextSpan Span
    {
        get
        {
            var end = DelegateTarget?.Span.End ?? Type.Span.End;
            return TextSpan.FromBounds(Type.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            yield return Type;
            if (DelegateTarget != null)
                yield return DelegateTarget;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInterfaceDelegation(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitInterfaceDelegation(this);
}
