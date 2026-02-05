using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a type constraint clause (e.g., where T: Comparable).
/// </summary>
public sealed class TypeConstraintClause : SyntaxNode
{
    public TypeConstraintClause(Token whereKeyword, Token typeParameter, Token colon, SeparatedList<TypeConstraint> constraints)
    {
        WhereKeyword = whereKeyword;
        TypeParameter = typeParameter;
        Colon = colon;
        Constraints = constraints;
    }

    public Token WhereKeyword { get; }
    public Token TypeParameter { get; }
    public Token Colon { get; }
    public SeparatedList<TypeConstraint> Constraints { get; }

    public override TextSpan Span
    {
        get
        {
            var end = Constraints.Count > 0 ? Constraints[^1].Span.End : Colon.Span.End;
            return TextSpan.FromBounds(WhereKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => Constraints;

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeConstraintClause(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitTypeConstraintClause(this);
}

/// <summary>
/// Represents a single type constraint (e.g., Comparable, class, struct).
/// </summary>
public sealed class TypeConstraint : SyntaxNode
{
    public TypeConstraint(TypeSyntax? type, Token? classKeyword, Token? structKeyword)
    {
        Type = type;
        ClassKeyword = classKeyword;
        StructKeyword = structKeyword;
    }

    public TypeSyntax? Type { get; }
    public Token? ClassKeyword { get; }
    public Token? StructKeyword { get; }

    public bool IsClassConstraint => ClassKeyword.HasValue;
    public bool IsStructConstraint => StructKeyword.HasValue;
    public bool IsTypeConstraint => Type != null;

    public override TextSpan Span => Type?.Span ?? ClassKeyword?.Span ?? StructKeyword!.Value.Span;

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Type != null)
                yield return Type;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeConstraint(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitTypeConstraint(this);
}
