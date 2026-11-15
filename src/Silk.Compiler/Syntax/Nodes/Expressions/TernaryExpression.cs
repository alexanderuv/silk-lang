using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a ternary conditional (e.g., <c>n &lt;= 1 ? 1 : n * f(n - 1)</c>). Only the
/// branch the condition selects is evaluated.
/// </summary>
internal sealed class TernaryExpression(
    Expression condition,
    Token questionToken,
    Expression whenTrue,
    Token colonToken,
    Expression whenFalse) : Expression
{
    /// <summary>Gets the condition, which must be a <c>Bool</c>.</summary>
    public Expression Condition { get; } = condition;

    /// <summary>Gets the <c>?</c> token.</summary>
    public Token QuestionToken { get; } = questionToken;

    /// <summary>Gets the branch evaluated when the condition is true.</summary>
    public Expression WhenTrue { get; } = whenTrue;

    /// <summary>Gets the <c>:</c> token, which is a zero-width <see cref="Token.IsMissing"/> token when the source lacks it.</summary>
    public Token ColonToken { get; } = colonToken;

    /// <summary>Gets the branch evaluated when the condition is false.</summary>
    public Expression WhenFalse { get; } = whenFalse;

    public override TextSpan Span => TextSpan.FromBounds(Condition.Span.Start, WhenFalse.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Condition, WhenTrue, WhenFalse];

    public override string Description => "ternary expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTernaryExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitTernaryExpression(this);
}
