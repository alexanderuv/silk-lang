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
internal sealed class BlockFunctionBody(Block block) : FunctionBody
{
    public Block Block { get; } = block;

    public override TextSpan Span => Block.Span;
    public override IEnumerable<SyntaxNode> Children => [Block];

    public override string Description => "function body";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBlockFunctionBody(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitBlockFunctionBody(this);
}

/// <summary>
/// Represents a function body that is a single expression (= expr).
/// </summary>
internal sealed class ExpressionFunctionBody(Token equalsToken, Expression expression) : FunctionBody
{
    public Token EqualsToken { get; } = equalsToken;
    public Expression Expression { get; } = expression;

    public override TextSpan Span => TextSpan.FromBounds(EqualsToken.Span.Start, Expression.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Expression];

    public override string Description => "expression body";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitExpressionFunctionBody(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitExpressionFunctionBody(this);
}
