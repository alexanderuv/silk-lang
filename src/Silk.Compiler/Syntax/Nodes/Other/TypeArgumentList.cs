using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a list of type arguments (e.g., &lt;Int, String&gt;).
/// </summary>
internal sealed class TypeArgumentList(
    Token lessThan,
    SeparatedList<TypeSyntax> arguments,
    Token greaterThan) : SyntaxNode
{
    public Token LessThan { get; } = lessThan;
    public SeparatedList<TypeSyntax> Arguments { get; } = arguments;
    public Token GreaterThan { get; } = greaterThan;

    public override TextSpan Span => TextSpan.FromBounds(LessThan.Span.Start, GreaterThan.Span.End);

    public override IEnumerable<SyntaxNode> Children => Arguments;

    public override string Description => "type argument list";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeArgumentList(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitTypeArgumentList(this);
}
