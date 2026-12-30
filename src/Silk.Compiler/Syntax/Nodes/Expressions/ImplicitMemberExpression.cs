using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// A static member of the expected type, whose name is left out: <c>.Monday</c>, or the callee of <c>.Parse("1.2")</c>.
/// </summary>
internal sealed class ImplicitMemberExpression(Token dot, Token memberName, TypeArgumentList? typeArguments) : MemberExpression
{
    public Token Dot { get; } = dot;

    public override Token MemberName { get; } = memberName;

    public override TypeArgumentList? TypeArguments { get; } = typeArguments;

    public override TextSpan Span => TextSpan.FromBounds(Dot.Span.Start, TypeArguments?.Span.End ?? MemberName.Span.End);

    public override string Description => "member of the expected type";
}
