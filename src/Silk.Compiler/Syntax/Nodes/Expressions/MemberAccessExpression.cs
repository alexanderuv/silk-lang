using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal sealed class MemberAccessExpression(
    Expression target,
    Token operatorToken,
    Token memberName,
    TypeArgumentList? typeArguments) : MemberExpression
{
    public Expression Target { get; } = target;

    public Token OperatorToken { get; } = operatorToken;

    public override Token MemberName { get; } = memberName;

    public override TypeArgumentList? TypeArguments { get; } = typeArguments;
    public bool IsSafeNavigation => OperatorToken.Kind == TokenKind.QuestionDot;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, TypeArguments?.Span.End ?? MemberName.Span.End);

    public override string Description => "member access";
}
