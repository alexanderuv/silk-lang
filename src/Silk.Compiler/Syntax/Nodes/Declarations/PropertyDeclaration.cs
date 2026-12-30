using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

internal sealed class PropertyDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token keyword,
    ExplicitInterface? explicitInterface,
    Token name,
    Token? colon,
    TypeSyntax? type,
    Token? equalsToken,
    Expression? initializer,
    Token? byKeyword,
    Expression? delegateTarget,
    PropertyAccessors? accessors) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token Keyword { get; } = keyword;
    public bool IsLet => Keyword.Kind == TokenKind.LetKeyword;
    public bool IsVar => Keyword.Kind == TokenKind.VarKeyword;

    public ExplicitInterface? ExplicitInterface { get; } = explicitInterface;
    public Token Name { get; } = name;
    public Token? Colon { get; } = colon;
    public TypeSyntax? Type { get; } = type;
    public Token? EqualsToken { get; } = equalsToken;
    public Expression? Initializer { get; } = initializer;
    public Token? ByKeyword { get; } = byKeyword;
    public Expression? DelegateTarget { get; } = delegateTarget;
    public PropertyAccessors? Accessors { get; } = accessors;

    /// <summary>Gets the number of levels in the property, itself included.</summary>
    public int NestingDepth { get; init; }

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : Keyword.Span.Start;
            var end = Accessors?.Span.End ?? DelegateTarget?.Span.End ?? Initializer?.Span.End ?? Type?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(start, end);
        }
    }

    public override string Description => "property declaration";
}

/// <summary>
/// The accessors of a property or a subscript. Only those of a subscript have braces, and only they can be empty.
/// </summary>
internal sealed class PropertyAccessors(
    Token? openBrace,
    ImmutableArray<PropertyAccessor> accessors,
    Token? closeBrace) : SyntaxNode
{
    public Token? OpenBrace { get; } = openBrace;

    public ImmutableArray<PropertyAccessor> Accessors { get; } = accessors;
    public Token? CloseBrace { get; } = closeBrace;

    // These are not public: a node in a public property is a child, and Accessors already has both.
    internal PropertyAccessor? Getter => Accessors.FirstOrDefault(static accessor => accessor.IsGetter);
    internal PropertyAccessor? Setter => Accessors.FirstOrDefault(static accessor => accessor.IsSetter);

    public override TextSpan Span
        => TextSpan.FromBounds((OpenBrace?.Span ?? Accessors[0].Span).Start, (CloseBrace?.Span ?? Accessors[^1].Span).End);

    public override string Description => "property accessor list";
}

/// <summary>A <c>get</c> or <c>set</c>. One without parentheses and a body is generated.</summary>
internal sealed class PropertyAccessor(
    ImmutableArray<Modifier> modifiers,
    Token keyword,
    Token? openParen,
    SetterParameter? parameter,
    Token? closeParen,
    FunctionBody? body) : SyntaxNode
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token Keyword { get; } = keyword;
    public bool IsGetter => Keyword.Kind == TokenKind.GetKeyword;
    public bool IsSetter => Keyword.Kind == TokenKind.SetKeyword;
    public Token? OpenParen { get; } = openParen;

    public SetterParameter? Parameter { get; } = parameter;
    public Token? CloseParen { get; } = closeParen;
    public FunctionBody? Body { get; } = body;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : Keyword.Span.Start;
            var end = Body?.Span.End ?? Keyword.Span.End;
            return TextSpan.FromBounds(start, end);
        }
    }

    public override string Description => "property accessor";
}

/// <summary>The parameter of a setter. Its type may be left out, because it is that of the property.</summary>
internal sealed class SetterParameter(Token name, Token? colon, TypeSyntax? type) : SyntaxNode
{
    public Token Name { get; } = name;
    public Token? Colon { get; } = colon;
    public TypeSyntax? Type { get; } = type;

    public override TextSpan Span => TextSpan.FromBounds(Name.Span.Start, Type?.Span.End ?? Name.Span.End);

    public override string Description => "setter parameter";
}
