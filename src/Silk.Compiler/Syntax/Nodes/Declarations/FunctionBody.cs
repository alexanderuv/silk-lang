using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

internal abstract class FunctionBody : SyntaxNode
{
}

internal sealed class BlockFunctionBody(Block block) : FunctionBody
{
    public Block Block { get; } = block;

    public override TextSpan Span => Block.Span;

    public override string Description => "function body";
}

internal sealed class ExpressionFunctionBody(Token equalsToken, Expression expression) : FunctionBody
{
    public Token EqualsToken { get; } = equalsToken;
    public Expression Expression { get; } = expression;

    public override TextSpan Span => TextSpan.FromBounds(EqualsToken.Span.Start, Expression.Span.End);

    public override string Description => "expression body";
}
