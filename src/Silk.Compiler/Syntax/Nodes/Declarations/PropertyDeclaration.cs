using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a property declaration (let/var).
/// </summary>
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

    /// <summary>Gets the interface whose member this one implements explicitly, or <see langword="null"/> if the program names none.</summary>
    public ExplicitInterface? ExplicitInterface { get; } = explicitInterface;
    public Token Name { get; } = name;
    public Token? Colon { get; } = colon;
    public TypeSyntax? Type { get; } = type;
    public Token? EqualsToken { get; } = equalsToken;
    public Expression? Initializer { get; } = initializer;
    public Token? ByKeyword { get; } = byKeyword;
    public Expression? DelegateTarget { get; } = delegateTarget;
    public PropertyAccessors? Accessors { get; } = accessors;

    /// <summary>Gets the number of levels in the property, itself included (see <see cref="Nesting.MaxDepth"/>).</summary>
    public int NestingDepth { get; init; }

    /// <summary>
    /// Gets whether broken text after the property may be an accessor of it, so that it is not known which
    /// ones it has besides <see cref="Accessors"/>.
    /// </summary>
    public bool HasUnknownAccessors { get; private init; }

    /// <summary>
    /// Returns the same property with <see cref="HasUnknownAccessors"/> set.
    /// </summary>
    public PropertyDeclaration WithUnknownAccessors()
        => new(Modifiers, Keyword, ExplicitInterface, Name, Colon, Type, EqualsToken, Initializer, ByKeyword, DelegateTarget, Accessors)
        {
            NestingDepth = NestingDepth,
            HasUnknownAccessors = true,
            HasUnknownModifier = HasUnknownModifier,
        };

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

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPropertyDeclaration(this);
}

/// <summary>
/// Represents the accessors of a property, or those of a subscript, which have braces around them. There
/// is at least one, except in the braces of a subscript.
/// </summary>
internal sealed class PropertyAccessors(
    Token? openBrace,
    ImmutableArray<PropertyAccessor> accessors,
    Token? closeBrace) : SyntaxNode
{
    public Token? OpenBrace { get; } = openBrace;

    /// <summary>Gets the getter, the setter or both, in source order.</summary>
    public ImmutableArray<PropertyAccessor> Accessors { get; } = accessors;
    public Token? CloseBrace { get; } = closeBrace;

    // These are not public, because a node in a public property is a child (see SyntaxNodeChildren),
    // and Accessors already has both.
    internal PropertyAccessor? Getter => Accessors.FirstOrDefault(static accessor => accessor.IsGetter);
    internal PropertyAccessor? Setter => Accessors.FirstOrDefault(static accessor => accessor.IsSetter);

    public override TextSpan Span
        => TextSpan.FromBounds((OpenBrace?.Span ?? Accessors[0].Span).Start, (CloseBrace?.Span ?? Accessors[^1].Span).End);

    public override string Description => "property accessor list";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPropertyAccessors(this);
}

/// <summary>
/// Represents a single property accessor (get or set). One without parentheses and a body is the
/// generated accessor (rule 4.22.5).
/// </summary>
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

    /// <summary>Gets the parameter of a setter with a body.</summary>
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

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPropertyAccessor(this);
}

/// <summary>
/// Represents the parameter of a setter, whose type is that of the property and may be left out.
/// </summary>
internal sealed class SetterParameter(Token name, Token? colon, TypeSyntax? type) : SyntaxNode
{
    public Token Name { get; } = name;
    public Token? Colon { get; } = colon;
    public TypeSyntax? Type { get; } = type;

    public override TextSpan Span => TextSpan.FromBounds(Name.Span.Start, Type?.Span.End ?? Name.Span.End);

    public override string Description => "setter parameter";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitSetterParameter(this);
}
