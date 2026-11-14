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
internal sealed class EnumDeclaration : Declaration
{
    public EnumDeclaration(
        ImmutableArray<Modifier> modifiers,
        Token enumKeyword,
        Token name,
        Token? colon,
        TypeSyntax? underlyingType,
        Token openBrace,
        SeparatedList<EnumMember> members,
        Token closeBrace)
    {
        Modifiers = modifiers;
        EnumKeyword = enumKeyword;
        Name = name;
        Colon = colon;
        UnderlyingType = underlyingType;
        OpenBrace = openBrace;
        Members = members;
        CloseBrace = closeBrace;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token EnumKeyword { get; }
    public Token Name { get; }
    public Token? Colon { get; }
    public TypeSyntax? UnderlyingType { get; }
    public Token OpenBrace { get; }
    public SeparatedList<EnumMember> Members { get; }
    public Token CloseBrace { get; }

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
            if (UnderlyingType != null)
                yield return UnderlyingType;
            foreach (var member in Members)
                yield return member;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitEnumDeclaration(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitEnumDeclaration(this);
}

/// <summary>
/// Represents a member of an enum.
/// </summary>
internal sealed class EnumMember : SyntaxNode
{
    public EnumMember(Token name, Token? equalsToken, Expression? value)
    {
        Name = name;
        EqualsToken = equalsToken;
        Value = value;
    }

    public Token Name { get; }
    public Token? EqualsToken { get; }
    public Expression? Value { get; }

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
            if (Value != null)
                yield return Value;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitEnumMember(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitEnumMember(this);
}
