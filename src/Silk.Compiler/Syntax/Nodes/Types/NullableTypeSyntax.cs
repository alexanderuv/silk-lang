using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a nullable type (e.g., Int?, String?).
/// </summary>
internal sealed class NullableTypeSyntax(TypeSyntax elementType, Token questionToken) : TypeSyntax
{
    public TypeSyntax ElementType { get; } = elementType;
    public Token QuestionToken { get; } = questionToken;

    public override TextSpan Span => TextSpan.FromBounds(ElementType.Span.Start, QuestionToken.Span.End);
    public override IEnumerable<SyntaxNode> Children => [ElementType];

    public override string Description => "nullable type";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitNullableTypeSyntax(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitNullableTypeSyntax(this);
}
