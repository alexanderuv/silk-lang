using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents the interface before the name of a member that implements one of its members explicitly (rule 4.10.6), with the
/// dot after it: <c>Outer.A.</c> in <c>override func Outer.A.F()</c>.
/// </summary>
internal sealed class ExplicitInterface(TypeSyntax type, Token dot) : SyntaxNode
{
    public TypeSyntax Type { get; } = type;
    public Token Dot { get; } = dot;

    public override TextSpan Span => TextSpan.FromBounds(Type.Span.Start, Dot.Span.End);

    public override string Description => "explicit interface";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitExplicitInterface(this);
}
