using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Base class for function body types.
/// </summary>
internal abstract class FunctionBody : SyntaxNode
{
}

/// <summary>
/// Represents a function body that is a block of statements.
/// </summary>
internal sealed class BlockFunctionBody : FunctionBody
{
    public BlockFunctionBody(Block block)
    {
        Block = block;
    }

    public Block Block { get; }

    public override TextSpan Span => Block.Span;
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Block };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBlockFunctionBody(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitBlockFunctionBody(this);
}

/// <summary>
/// Represents a function body that is a single expression (= expr).
/// </summary>
internal sealed class ExpressionFunctionBody : FunctionBody
{
    public ExpressionFunctionBody(Token equalsToken, Expression expression)
    {
        EqualsToken = equalsToken;
        Expression = expression;
    }

    public Token EqualsToken { get; }
    public Expression Expression { get; }

    public override TextSpan Span => TextSpan.FromBounds(EqualsToken.Span.Start, Expression.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Expression };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitExpressionFunctionBody(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitExpressionFunctionBody(this);
}
