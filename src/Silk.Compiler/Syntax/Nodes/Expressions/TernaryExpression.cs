using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal sealed class TernaryExpression(
    Expression condition,
    Token questionToken,
    Expression whenTrue,
    Token colonToken,
    Expression whenFalse) : Expression
{
    public Expression Condition { get; } = condition;

    public Token QuestionToken { get; } = questionToken;

    public Expression WhenTrue { get; } = whenTrue;

    /// <summary>Gets the <c>:</c>, or the token found in its place when it is missing.</summary>
    public Token ColonToken { get; } = colonToken;

    public Expression WhenFalse { get; } = whenFalse;

    public override TextSpan Span => TextSpan.FromBounds(Condition.Span.Start, WhenFalse.Span.End);

    public override string Description => "ternary expression";
}
