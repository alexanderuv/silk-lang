using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents member access (e.g., a.b, a?.b).
/// </summary>
internal sealed class MemberAccessExpression(
    Expression target,
    Token dotToken,
    Token? questionToken,
    Token memberName) : Expression
{
    public Expression Target { get; } = target;
    public Token DotToken { get; } = dotToken;
    public Token? QuestionToken { get; } = questionToken;
    public Token MemberName { get; } = memberName;
    public bool IsSafeNavigation => QuestionToken.HasValue;
    public string Name => MemberName.Value as string ?? string.Empty;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, MemberName.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Target];

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitMemberAccessExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitMemberAccessExpression(this);
}
