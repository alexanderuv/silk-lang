using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a list of type arguments (e.g., &lt;Int, String&gt;).
/// </summary>
internal sealed class TypeArgumentList : SyntaxNode
{
    public TypeArgumentList(Token lessThan, SeparatedList<TypeSyntax> arguments, Token greaterThan)
    {
        LessThan = lessThan;
        Arguments = arguments;
        GreaterThan = greaterThan;
    }

    public Token LessThan { get; }
    public SeparatedList<TypeSyntax> Arguments { get; }
    public Token GreaterThan { get; }

    public override TextSpan Span => TextSpan.FromBounds(LessThan.Span.Start, GreaterThan.Span.End);

    public override IEnumerable<SyntaxNode> Children => Arguments;

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeArgumentList(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitTypeArgumentList(this);
}
