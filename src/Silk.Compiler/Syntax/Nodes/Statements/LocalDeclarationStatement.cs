using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a local variable declared in a block (<c>let x = 1</c>, <c>var y: Int</c>).
/// The grammar spells it as a property declaration, so it keeps the same parts.
/// </summary>
internal sealed class LocalDeclarationStatement(
    ImmutableArray<Modifier> modifiers,
    Token keyword,
    Token name,
    Token? colon,
    TypeSyntax? type,
    Token? equalsToken,
    Expression? initializer,
    PropertyAccessors? accessors) : Statement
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
            foreach (var modifier in Modifiers)
                yield return modifier;
            if (Type is not null)
                yield return Type;
            if (Initializer is not null)
                yield return Initializer;
            if (Accessors is not null)
                yield return Accessors;
        }
    }

    public override string Description => "local variable declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitLocalDeclarationStatement(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitLocalDeclarationStatement(this);
}
