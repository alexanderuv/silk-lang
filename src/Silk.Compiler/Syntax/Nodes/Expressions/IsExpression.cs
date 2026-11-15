using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a type check expression (e.g., x is Int, x !is String).
/// </summary>
internal sealed class IsExpression(Expression expression, Token? bangToken, Token isKeyword, TypeSyntax type) : Expression
{
    public Expression Expression { get; } = expression;
    public Token? BangToken { get; } = bangToken;
    public Token IsKeyword { get; } = isKeyword;
    public TypeSyntax Type { get; } = type;
    public bool IsNegated => BangToken.HasValue;

    public override TextSpan Span => TextSpan.FromBounds(Expression.Span.Start, Type.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Expression, Type];

    public override string Description => IsNegated ? "'!is' type test" : "'is' type test";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitIsExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitIsExpression(this);
}
