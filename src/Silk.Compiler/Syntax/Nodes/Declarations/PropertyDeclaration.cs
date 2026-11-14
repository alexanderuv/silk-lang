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
internal sealed class PropertyDeclaration : Declaration
{
    public PropertyDeclaration(
        ImmutableArray<Modifier> modifiers,
        Token keyword,
        Token name,
        Token? colon,
        TypeSyntax? type,
        Token? equalsToken,
        Expression? initializer,
        PropertyAccessors? accessors)
    {
        Modifiers = modifiers;
        Keyword = keyword;
        Name = name;
        Colon = colon;
        Type = type;
        EqualsToken = equalsToken;
        Initializer = initializer;
        Accessors = accessors;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token Keyword { get; }
    public bool IsLet => Keyword.Kind == TokenKind.LetKeyword;
    public bool IsVar => Keyword.Kind == TokenKind.VarKeyword;
    public Token Name { get; }
    public Token? Colon { get; }
    public TypeSyntax? Type { get; }
    public Token? EqualsToken { get; }
    public Expression? Initializer { get; }
    public PropertyAccessors? Accessors { get; }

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
            if (Type != null)
                yield return Type;
            if (Initializer != null)
                yield return Initializer;
            if (Accessors != null)
                yield return Accessors;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPropertyDeclaration(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitPropertyDeclaration(this);
}

/// <summary>
/// Represents property accessors (get/set).
/// </summary>
internal sealed class PropertyAccessors : SyntaxNode
{
    public PropertyAccessors(Token openBrace, PropertyAccessor? getter, PropertyAccessor? setter, Token closeBrace)
    {
        OpenBrace = openBrace;
        Getter = getter;
        Setter = setter;
        CloseBrace = closeBrace;
    }

    public Token OpenBrace { get; }
    public PropertyAccessor? Getter { get; }
    public PropertyAccessor? Setter { get; }
    public Token CloseBrace { get; }

    public override TextSpan Span => TextSpan.FromBounds(OpenBrace.Span.Start, CloseBrace.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Getter != null)
                yield return Getter;
            if (Setter != null)
                yield return Setter;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPropertyAccessors(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitPropertyAccessors(this);
}

/// <summary>
/// Represents a single property accessor (get or set).
/// </summary>
internal sealed class PropertyAccessor : SyntaxNode
{
    public PropertyAccessor(ImmutableArray<Modifier> modifiers, Token keyword, FunctionBody? body)
    {
        Modifiers = modifiers;
        Keyword = keyword;
        Body = body;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token Keyword { get; }
    public bool IsGetter => Keyword.Kind == TokenKind.GetKeyword;
    public bool IsSetter => Keyword.Kind == TokenKind.SetKeyword;
    public FunctionBody? Body { get; }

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
            if (Body != null)
                yield return Body;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitPropertyAccessor(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitPropertyAccessor(this);
}
