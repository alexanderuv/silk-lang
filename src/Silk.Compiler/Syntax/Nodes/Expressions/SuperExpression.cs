using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents the 'super' keyword expression.
/// </summary>
internal sealed class SuperExpression : Expression
{
    public SuperExpression(Token superKeyword)
    {
        SuperKeyword = superKeyword;
    }

    public Token SuperKeyword { get; }

    public override TextSpan Span => SuperKeyword.Span;
    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitSuperExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitSuperExpression(this);
}
