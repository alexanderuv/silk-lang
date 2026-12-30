using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>The constraints of type parameters: <c>where T: Comparable, U: Hashable</c>.</summary>
internal sealed class TypeConstraintClause(Token whereKeyword, SeparatedList<TypeConstraint> constraints) : SyntaxNode
{
    public Token WhereKeyword { get; } = whereKeyword;
    public SeparatedList<TypeConstraint> Constraints { get; } = constraints;

    public Token TypeParameter => Constraints.Count > 0 ? Constraints[0].TypeParameter : default;

    public override TextSpan Span
    {
        get
        {
            var end = Constraints.Count > 0 ? Constraints[^1].Span.End : WhereKeyword.Span.End;
            return TextSpan.FromBounds(WhereKeyword.Span.Start, end);
        }
    }

    public override string Description => "'where' clause";
}

internal sealed class TypeConstraint(
    Token typeParameter,
    Token colon,
    ImmutableArray<TypeSyntax> typeBounds,
    ImmutableArray<Token> ampersands,
    Token? classKeyword,
    Token? structKeyword) : SyntaxNode
{
    public Token TypeParameter { get; } = typeParameter;
    public Token Colon { get; } = colon;
    public ImmutableArray<TypeSyntax> TypeBounds { get; } = typeBounds;
    public ImmutableArray<Token> Ampersands { get; } = ampersands;
    public Token? ClassKeyword { get; } = classKeyword;
    public Token? StructKeyword { get; } = structKeyword;

    public bool IsClassConstraint => ClassKeyword.HasValue;
    public bool IsStructConstraint => StructKeyword.HasValue;
    public bool IsTypeConstraint => TypeBounds.Length > 0;

    public override TextSpan Span
    {
        get
        {
            var end = TypeBounds.Length > 0
                ? TypeBounds[^1].Span.End
                : ClassKeyword?.Span.End ?? StructKeyword?.Span.End ?? Colon.Span.End;
            return TextSpan.FromBounds(TypeParameter.Span.Start, end);
        }
    }

    public override string Description => "type constraint";
}
