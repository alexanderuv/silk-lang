using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a primary constructor on a class or struct.
/// </summary>
internal sealed class PrimaryConstructor(
    Token openParen,
    SeparatedList<PrimaryConstructorParameter> parameters,
    Token closeParen) : SyntaxNode
{
    public Token OpenParen { get; } = openParen;
    public SeparatedList<PrimaryConstructorParameter> Parameters { get; } = parameters;
    public Token CloseParen { get; } = closeParen;

    public override TextSpan Span => TextSpan.FromBounds(OpenParen.Span.Start, CloseParen.Span.End);

    public override IEnumerable<SyntaxNode> Children => Parameters.Nodes;

    public override string Description => "primary constructor";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPrimaryConstructor(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPrimaryConstructor(this);
}

/// <summary>
/// Represents a parameter in a primary constructor.
/// </summary>
internal sealed class PrimaryConstructorParameter(
    ImmutableArray<Modifier> modifiers,
    Token? letOrVar,
    Token name,
    Token colon,
    TypeSyntax type,
    Token? equalsToken,
    Expression? defaultValue) : SyntaxNode
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token? LetOrVar { get; } = letOrVar;
    public Token Name { get; } = name;
    public Token Colon { get; } = colon;
    public TypeSyntax Type { get; } = type;
    public Token? EqualsToken { get; } = equalsToken;
    public Expression? DefaultValue { get; } = defaultValue;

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
            if (DefaultValue is not null)
                yield return DefaultValue;
        }
    }

    public override string Description => "primary constructor parameter";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPrimaryConstructorParameter(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPrimaryConstructorParameter(this);
}
