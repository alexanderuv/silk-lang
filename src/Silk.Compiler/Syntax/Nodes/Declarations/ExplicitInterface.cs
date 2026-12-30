using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// The <c>Outer.A.</c> in <c>override func Outer.A.F()</c>, which implements a member of <c>Outer.A</c> explicitly.
/// </summary>
internal sealed class ExplicitInterface(TypeSyntax type, Token dot) : SyntaxNode
{
    public TypeSyntax Type { get; } = type;
    public Token Dot { get; } = dot;

    public override TextSpan Span => TextSpan.FromBounds(Type.Span.Start, Dot.Span.End);

    public override string Description => "explicit interface";
}
