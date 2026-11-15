using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an initializer (constructor) declaration.
/// </summary>
internal sealed class InitializerDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token initKeyword,
    Token openParen,
    SeparatedList<Parameter> parameters,
    Token closeParen,
    InitializerDelegation? delegation,
    Block? body) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token InitKeyword { get; } = initKeyword;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<Parameter> Parameters { get; } = parameters;
    public Token CloseParen { get; } = closeParen;
    public InitializerDelegation? Delegation { get; } = delegation;
    public Block? Body { get; } = body;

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
            foreach (var param in Parameters.Nodes)
                yield return param;
            if (Delegation is not null)
                yield return Delegation;
            if (Body is not null)
                yield return Body;
        }
    }

    public override string Description => "initializer declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInitializerDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInitializerDeclaration(this);
}

/// <summary>
/// Represents a delegation to self or super initializer.
/// </summary>
internal sealed class InitializerDelegation(
    Token colon,
    Token target,
    Token openParen,
    SeparatedList<Expressions.Argument> arguments,
    Token closeParen) : SyntaxNode
{
    public Token Colon { get; } = colon;
    public Token Target { get; } = target;
    public bool IsSelf => Target.Kind == TokenKind.SelfKeyword;
    public bool IsSuper => Target.Kind == TokenKind.SuperKeyword;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<Expressions.Argument> Arguments { get; } = arguments;
    public Token CloseParen { get; } = closeParen;

    public override TextSpan Span => TextSpan.FromBounds(Colon.Span.Start, CloseParen.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var arg in Arguments)
                yield return arg;
        }
    }

    public override string Description => "initializer delegation";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInitializerDelegation(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInitializerDelegation(this);
}
