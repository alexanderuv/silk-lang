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
    Token name,
    Token? colon,
    TypeSyntax? type,
    Token? equalsToken,
    Expression? initializer,
    PropertyAccessors? accessors) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token Keyword { get; } = keyword;
    public bool IsLet => Keyword.Kind == TokenKind.LetKeyword;
    public bool IsVar => Keyword.Kind == TokenKind.VarKeyword;
    public Token Name { get; } = name;
    public Token? Colon { get; } = colon;
    public TypeSyntax? Type { get; } = type;
    public Token? EqualsToken { get; } = equalsToken;
    public Expression? Initializer { get; } = initializer;
    public PropertyAccessors? Accessors { get; } = accessors;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : Keyword.Span.Start;
            var end = Accessors?.Span.End ?? Initializer?.Span.End ?? Type?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var mod in Modifiers)
                yield return mod;
            if (Type is not null)
                yield return Type;
            if (Initializer is not null)
                yield return Initializer;
            if (Accessors is not null)
                yield return Accessors;
        }
    }

    public override string Description => "property declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPropertyDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPropertyDeclaration(this);
}

/// <summary>
/// Represents property accessors (get/set).
/// </summary>
internal sealed class PropertyAccessors(
    Token openBrace,
    PropertyAccessor? getter,
    PropertyAccessor? setter,
    ErrorNode? skipped,
    Token closeBrace) : SyntaxNode
{
    public Token OpenBrace { get; } = openBrace;
    public PropertyAccessor? Getter { get; } = getter;
    public PropertyAccessor? Setter { get; } = setter;

    /// <summary>
    /// Gets the tokens recovery skipped before the closer, as one error node, or
    /// <see langword="null"/> when none were skipped.
    /// </summary>
    public ErrorNode? Skipped { get; } = skipped;

    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(OpenBrace.Span.Start, CloseBrace.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Getter is not null)
                yield return Getter;
            if (Setter is not null)
                yield return Setter;
            if (Skipped is not null)
                yield return Skipped;
        }
    }

    public override string Description => "property accessor list";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPropertyAccessors(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPropertyAccessors(this);
}

/// <summary>
/// Represents a single property accessor (get or set).
/// </summary>
internal sealed class PropertyAccessor(ImmutableArray<Modifier> modifiers, Token keyword, FunctionBody? body) : SyntaxNode
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token Keyword { get; } = keyword;
    public bool IsGetter => Keyword.Kind == TokenKind.GetKeyword;
    public bool IsSetter => Keyword.Kind == TokenKind.SetKeyword;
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

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var mod in Modifiers)
                yield return mod;
            if (Body is not null)
                yield return Body;
        }
    }

    public override string Description => "property accessor";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPropertyAccessor(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitPropertyAccessor(this);
}
