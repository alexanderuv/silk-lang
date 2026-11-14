using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a primary constructor on a class or struct.
/// </summary>
internal sealed class PrimaryConstructor : SyntaxNode
{
    public PrimaryConstructor(Token openParen, SeparatedList<PrimaryConstructorParameter> parameters, Token closeParen)
    {
        OpenParen = openParen;
        Parameters = parameters;
        CloseParen = closeParen;
    }

    public Token OpenParen { get; }
    public SeparatedList<PrimaryConstructorParameter> Parameters { get; }
    public Token CloseParen { get; }

    public override TextSpan Span => TextSpan.FromBounds(OpenParen.Span.Start, CloseParen.Span.End);

    public override IEnumerable<SyntaxNode> Children => Parameters;

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPrimaryConstructor(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitPrimaryConstructor(this);
}

/// <summary>
/// Represents a parameter in a primary constructor.
/// </summary>
internal sealed class PrimaryConstructorParameter : SyntaxNode
{
    public PrimaryConstructorParameter(
        ImmutableArray<Modifier> modifiers,
        Token? letOrVar,
        Token name,
        Token colon,
        TypeSyntax type,
        Token? equalsToken,
        Expression? defaultValue)
    {
        Modifiers = modifiers;
        LetOrVar = letOrVar;
        Name = name;
        Colon = colon;
        Type = type;
        EqualsToken = equalsToken;
        DefaultValue = defaultValue;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token? LetOrVar { get; }
    public Token Name { get; }
    public Token Colon { get; }
    public TypeSyntax Type { get; }
    public Token? EqualsToken { get; }
    public Expression? DefaultValue { get; }

    public bool IsProperty => LetOrVar.HasValue;
    public bool IsLet => LetOrVar?.Kind == TokenKind.LetKeyword;
    public bool IsVar => LetOrVar?.Kind == TokenKind.VarKeyword;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : LetOrVar?.Span.Start ?? Name.Span.Start;
            var end = DefaultValue?.Span.End ?? Type.Span.End;
            return TextSpan.FromBounds(start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var mod in Modifiers)
                yield return mod;
            yield return Type;
            if (DefaultValue != null)
                yield return DefaultValue;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPrimaryConstructorParameter(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitPrimaryConstructorParameter(this);
}
