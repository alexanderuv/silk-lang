using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a nullable type (e.g., Int?, String?).
/// </summary>
internal sealed class NullableTypeSyntax : TypeSyntax
{
    public NullableTypeSyntax(TypeSyntax elementType, Token questionToken)
    {
        ElementType = elementType;
        QuestionToken = questionToken;
    }

    public TypeSyntax ElementType { get; }
    public Token QuestionToken { get; }

    public override TextSpan Span => TextSpan.FromBounds(ElementType.Span.Start, QuestionToken.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { ElementType };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitNullableTypeSyntax(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitNullableTypeSyntax(this);
}
