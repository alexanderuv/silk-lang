using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents member access (e.g., a.b, a?.b).
/// </summary>
internal sealed class MemberAccessExpression(
    Expression target,
    Token operatorToken,
    Token memberName) : Expression
{
    public Expression Target { get; } = target;

    /// <summary>Gets the <c>.</c> or <c>?.</c> token.</summary>
    public Token OperatorToken { get; } = operatorToken;
    public Token MemberName { get; } = memberName;
    public bool IsSafeNavigation => OperatorToken.Kind == TokenKind.QuestionDot;
    public string Name => MemberName.Value as string ?? string.Empty;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, MemberName.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Target];

    public override string Description => "member access";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitMemberAccessExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitMemberAccessExpression(this);
}
