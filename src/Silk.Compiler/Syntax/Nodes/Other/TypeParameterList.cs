using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a list of type parameters (e.g., &lt;T, U&gt;).
/// </summary>
internal sealed class TypeParameterList(
    Token lessThan,
    SeparatedList<TypeParameter> parameters,
    Token greaterThan) : SyntaxNode
{
    public Token LessThan { get; } = lessThan;
    public SeparatedList<TypeParameter> Parameters { get; } = parameters;
    public Token GreaterThan { get; } = greaterThan;

    public override TextSpan Span => TextSpan.FromBounds(LessThan.Span.Start, GreaterThan.Span.End);

    public override IEnumerable<SyntaxNode> Children => Parameters;

    public override string Description => "type parameter list";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeParameterList(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitTypeParameterList(this);
}
