using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents member access (e.g., a.b, a?.b).
/// </summary>
internal sealed class MemberAccessExpression : Expression
{
    public MemberAccessExpression(Expression target, Token dotToken, Token? questionToken, Token memberName)
    {
        Target = target;
        DotToken = dotToken;
        QuestionToken = questionToken;
        MemberName = memberName;
    }

    public Expression Target { get; }
    public Token DotToken { get; }
    public Token? QuestionToken { get; }
    public Token MemberName { get; }
    public bool IsSafeNavigation => QuestionToken.HasValue;
    public string Name => MemberName.Value as string ?? string.Empty;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, MemberName.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Target };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitMemberAccessExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitMemberAccessExpression(this);
}
