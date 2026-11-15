using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a type cast expression (e.g., x as Int, x as? String).
/// </summary>
internal sealed class AsExpression(
    Expression expression,
    Token asKeyword,
    Token? questionToken,
    TypeSyntax type) : Expression
{
    public Expression Expression { get; } = expression;
    public Token AsKeyword { get; } = asKeyword;
    public Token? QuestionToken { get; } = questionToken;
    public TypeSyntax Type { get; } = type;
    public bool IsSafe => QuestionToken.HasValue;

    public override TextSpan Span => TextSpan.FromBounds(Expression.Span.Start, Type.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Expression, Type];

    public override string Description => IsSafe ? "'as?' cast" : "'as' cast";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitAsExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitAsExpression(this);
}
