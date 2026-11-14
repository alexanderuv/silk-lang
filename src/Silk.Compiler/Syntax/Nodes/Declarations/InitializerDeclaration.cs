using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an initializer (constructor) declaration.
/// </summary>
internal sealed class InitializerDeclaration : Declaration
{
    public InitializerDeclaration(
        ImmutableArray<Modifier> modifiers,
        Token initKeyword,
        Token openParen,
        SeparatedList<Parameter> parameters,
        Token closeParen,
        InitializerDelegation? delegation,
        Block? body)
    {
        Modifiers = modifiers;
        InitKeyword = initKeyword;
        OpenParen = openParen;
        Parameters = parameters;
        CloseParen = closeParen;
        Delegation = delegation;
        Body = body;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token InitKeyword { get; }
    public Token OpenParen { get; }
    public SeparatedList<Parameter> Parameters { get; }
    public Token CloseParen { get; }
    public InitializerDelegation? Delegation { get; }
    public Block? Body { get; }

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : InitKeyword.Span.Start;
            var end = Body?.Span.End ?? Delegation?.Span.End ?? CloseParen.Span.End;
            return TextSpan.FromBounds(start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var mod in Modifiers)
                yield return mod;
            foreach (var param in Parameters)
                yield return param;
            if (Delegation != null)
                yield return Delegation;
            if (Body != null)
                yield return Body;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInitializerDeclaration(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitInitializerDeclaration(this);
}

/// <summary>
/// Represents a delegation to self or super initializer.
/// </summary>
internal sealed class InitializerDelegation : SyntaxNode
{
    public InitializerDelegation(Token colon, Token target, Token openParen, SeparatedList<Expressions.Argument> arguments, Token closeParen)
    {
        Colon = colon;
        Target = target;
        OpenParen = openParen;
        Arguments = arguments;
        CloseParen = closeParen;
    }

    public Token Colon { get; }
    public Token Target { get; }
    public bool IsSelf => Target.Kind == TokenKind.SelfKeyword;
    public bool IsSuper => Target.Kind == TokenKind.SuperKeyword;
    public Token OpenParen { get; }
    public SeparatedList<Expressions.Argument> Arguments { get; }
    public Token CloseParen { get; }

    public override TextSpan Span => TextSpan.FromBounds(Colon.Span.Start, CloseParen.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var arg in Arguments)
                yield return arg;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInitializerDelegation(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitInitializerDelegation(this);
}
