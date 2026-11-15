using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an object declaration (singleton).
/// </summary>
internal sealed class ObjectDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token objectKeyword,
    Token name,
    Token? colon,
    SeparatedList<DelegationSpecifier> delegationSpecifiers,
    Token? openBrace,
    ImmutableArray<SyntaxNode> members,
    Token? closeBrace) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token ObjectKeyword { get; } = objectKeyword;
    public Token Name { get; } = name;
    public Token? Colon { get; } = colon;
    public SeparatedList<DelegationSpecifier> DelegationSpecifiers { get; } = delegationSpecifiers;
    public Token? OpenBrace { get; } = openBrace;
    public ImmutableArray<SyntaxNode> Members { get; } = members;
    public Token? CloseBrace { get; } = closeBrace;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : ObjectKeyword.Span.Start;
            var end = CloseBrace?.Span.End ??
                      (DelegationSpecifiers.Count > 0 ? DelegationSpecifiers[^1].Span.End : Name.Span.End);
            return TextSpan.FromBounds(start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var mod in Modifiers)
                yield return mod;
            foreach (var spec in DelegationSpecifiers)
                yield return spec;
            foreach (var member in Members)
                yield return member;
        }
    }

    public override string Description => "object declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitObjectDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitObjectDeclaration(this);
}
