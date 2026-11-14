using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a function parameter.
/// </summary>
internal sealed class Parameter : SyntaxNode
{
    public Parameter(
        ImmutableArray<Modifier> modifiers,
        Token? label,
        Token name,
        Token colon,
        TypeSyntax type,
        Token? equalsToken,
        Expression? defaultValue)
    {
        Modifiers = modifiers;
        Label = label;
        Name = name;
        Colon = colon;
        Type = type;
        EqualsToken = equalsToken;
        DefaultValue = defaultValue;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token? Label { get; }
    public Token Name { get; }
    public Token Colon { get; }
    public TypeSyntax Type { get; }
    public Token? EqualsToken { get; }
    public Expression? DefaultValue { get; }

    public bool HasLabel => Label.HasValue;
    public bool IsUnlabeled => Label.HasValue && Label.Value.Value as string == "_";

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : Label?.Span.Start ?? Name.Span.Start;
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
            if (DefaultValue != null)
                yield return DefaultValue;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitParameter(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitParameter(this);
}
