using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a type constraints clause (e.g., where T: Comparable, U: Hashable).
/// Grammar: typeConstraints = "where" typeConstraint { "," typeConstraint } ;
/// </summary>
internal sealed class TypeConstraintClause : SyntaxNode
{
    public TypeConstraintClause(Token whereKeyword, SeparatedList<TypeConstraint> constraints)
    {
        WhereKeyword = whereKeyword;
        Constraints = constraints;
    }

    public Token WhereKeyword { get; }
    public SeparatedList<TypeConstraint> Constraints { get; }

    // For backwards compatibility - returns the first constraint's type parameter
    public Token TypeParameter => Constraints.Count > 0 ? Constraints[0].TypeParameter : default;

    public override TextSpan Span
    {
        get
        {
            var end = Constraints.Count > 0 ? Constraints[^1].Span.End : WhereKeyword.Span.End;
            return TextSpan.FromBounds(WhereKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => Constraints;

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeConstraintClause(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitTypeConstraintClause(this);
}

/// <summary>
/// Represents a single type constraint (e.g., T: Comparable, T: class).
/// Grammar: typeConstraint = IDENTIFIER ":" typeBound ;
///          typeBound = type { "&amp;" type } ;
/// </summary>
internal sealed class TypeConstraint : SyntaxNode
{
    public TypeConstraint(Token typeParameter, Token colon, ImmutableArray<TypeSyntax> typeBounds, ImmutableArray<Token> ampersands, Token? classKeyword, Token? structKeyword)
    {
        TypeParameter = typeParameter;
        Colon = colon;
        TypeBounds = typeBounds;
        Ampersands = ampersands;
        ClassKeyword = classKeyword;
        StructKeyword = structKeyword;
    }

    public Token TypeParameter { get; }
    public Token Colon { get; }
    /// <summary>Type bounds separated by &amp; (e.g., Comparable &amp; Hashable)</summary>
    public ImmutableArray<TypeSyntax> TypeBounds { get; }
    public ImmutableArray<Token> Ampersands { get; }
    public Token? ClassKeyword { get; }
    public Token? StructKeyword { get; }

    public bool IsClassConstraint => ClassKeyword.HasValue;
    public bool IsStructConstraint => StructKeyword.HasValue;
    public bool IsTypeConstraint => TypeBounds.Length > 0;

    // For backwards compatibility - returns the first type bound
    public TypeSyntax? Type => TypeBounds.Length > 0 ? TypeBounds[0] : null;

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

    public override IEnumerable<SyntaxNode> Children => TypeBounds;

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeConstraint(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitTypeConstraint(this);
}
