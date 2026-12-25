using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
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

    public override string Description => "primary constructor";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPrimaryConstructor(this);
}

/// <summary>
/// Represents a parameter in a primary constructor.
/// </summary>
internal sealed class PrimaryConstructorParameter(
    ImmutableArray<Modifier> modifiers,
    Modifier? varargModifier,
    Token? letOrVar,
    ExplicitInterface? explicitInterface,
    Token name,
    Token colon,
    TypeSyntax type,
    Token? equalsToken,
    Expression? defaultValue) : SyntaxNode
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;

    /// <summary>Gets the <c>vararg</c> after the other modifiers, or null.</summary>
    public Modifier? VarargModifier { get; } = varargModifier;
    public Token? LetOrVar { get; } = letOrVar;

    /// <summary>Gets the interface before the name of a property, which only a member of the body can have (rule 4.10.6).</summary>
    public ExplicitInterface? ExplicitInterface { get; } = explicitInterface;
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
            var start = Modifiers.Length > 0
                ? Modifiers[0].Span.Start
                : VarargModifier?.Span.Start ?? LetOrVar?.Span.Start ?? Name.Span.Start;
            var end = DefaultValue?.Span.End ?? Type.Span.End;
            return TextSpan.FromBounds(start, end);
        }
    }

    public override string Description => "primary constructor parameter";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPrimaryConstructorParameter(this);
}
