using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an enum declaration.
/// </summary>
internal sealed class EnumDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token enumKeyword,
    Token name,
    Token? colon,
    TypeSyntax? underlyingType,
    Token openBrace,
    SeparatedList<EnumMember> members,
    Token closeBrace) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token EnumKeyword { get; } = enumKeyword;
    public Token Name { get; } = name;
    public Token? Colon { get; } = colon;
    public TypeSyntax? UnderlyingType { get; } = underlyingType;
    public Token OpenBrace { get; } = openBrace;
    public SeparatedList<EnumMember> Members { get; } = members;
    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : EnumKeyword.Span.Start;
            return TextSpan.FromBounds(start, CloseBrace.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var mod in Modifiers)
                yield return mod;
            if (UnderlyingType is not null)
                yield return UnderlyingType;
            foreach (var member in Members.Nodes)
                yield return member;
        }
    }

    public override string Description => "enum declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitEnumDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitEnumDeclaration(this);
}

/// <summary>
/// Represents a member of an enum.
/// </summary>
internal sealed class EnumMember(Token name, Token? equalsToken, Expression? value) : SyntaxNode
{
    public Token Name { get; } = name;
    public Token? EqualsToken { get; } = equalsToken;
    public Expression? Value { get; } = value;

    public override TextSpan Span
    {
        get
        {
            var end = Value?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(Name.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Value is not null)
                yield return Value;
        }
    }

    public override string Description => "enum member";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitEnumMember(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitEnumMember(this);
}
