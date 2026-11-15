using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents the 'super' keyword expression.
/// </summary>
internal sealed class SuperExpression(Token superKeyword) : Expression
{
    public Token SuperKeyword { get; } = superKeyword;

    public override TextSpan Span => SuperKeyword.Span;
    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "'super' expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitSuperExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitSuperExpression(this);
}
