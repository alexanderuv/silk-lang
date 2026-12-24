using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a static member of the expected type, whose name is left out (e.g., .Monday, or the
/// callee of .Parse("1.2")).
/// </summary>
internal sealed class ImplicitMemberExpression(Token dot, Token memberName, TypeArgumentList? typeArguments) : MemberExpression
{
    /// <summary>Gets the <c>.</c> token.</summary>
    public Token Dot { get; } = dot;

    /// <inheritdoc/>
    public override Token MemberName { get; } = memberName;

    /// <inheritdoc/>
    public override TypeArgumentList? TypeArguments { get; } = typeArguments;

    public override TextSpan Span => TextSpan.FromBounds(Dot.Span.Start, TypeArguments?.Span.End ?? MemberName.Span.End);

    public override string Description => "member of the expected type";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitImplicitMemberExpression(this);
}
