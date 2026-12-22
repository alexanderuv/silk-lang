using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents member access (e.g., a.b, a?.b, a.b&lt;Int&gt;).
/// </summary>
internal sealed class MemberAccessExpression(
    Expression target,
    Token operatorToken,
    Token memberName,
    TypeArgumentList? typeArguments) : Expression
{
    public Expression Target { get; } = target;

    /// <summary>Gets the <c>.</c> or <c>?.</c> token.</summary>
    public Token OperatorToken { get; } = operatorToken;
    public Token MemberName { get; } = memberName;

    /// <summary>Gets the type arguments written after the member's name (rule 5.5.12), if any.</summary>
    public TypeArgumentList? TypeArguments { get; } = typeArguments;
    public bool IsSafeNavigation => OperatorToken.Kind == TokenKind.QuestionDot;
    public string Name => MemberName.Value as string ?? string.Empty;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, TypeArguments?.Span.End ?? MemberName.Span.End);

    public override string Description => "member access";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitMemberAccessExpression(this);
}
