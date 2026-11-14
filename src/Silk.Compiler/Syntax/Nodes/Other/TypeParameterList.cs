using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a list of type parameters (e.g., &lt;T, U&gt;).
/// </summary>
internal sealed class TypeParameterList : SyntaxNode
{
    public TypeParameterList(Token lessThan, SeparatedList<TypeParameter> parameters, Token greaterThan)
    {
        LessThan = lessThan;
        Parameters = parameters;
        GreaterThan = greaterThan;
    }

    public Token LessThan { get; }
    public SeparatedList<TypeParameter> Parameters { get; }
    public Token GreaterThan { get; }

    public override TextSpan Span => TextSpan.FromBounds(LessThan.Span.Start, GreaterThan.Span.End);

    public override IEnumerable<SyntaxNode> Children => Parameters;

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeParameterList(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitTypeParameterList(this);
}
