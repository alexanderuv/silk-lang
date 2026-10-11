using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>do-while</c> loop: the body runs once, then again for as long as the
/// condition, tested after each iteration, holds.
/// </summary>
public sealed class BoundDoWhileStatement : BoundStatement
{
    public BoundDoWhileStatement(SyntaxNode syntax, BoundBlockStatement body, BoundExpression condition)
    {
        Syntax = syntax;
        Body = body;
        Condition = condition;
    }

    public override SyntaxNode? Syntax { get; }

    /// <summary>
    /// Gets the loop body.
    /// </summary>
    public BoundBlockStatement Body { get; }

    /// <summary>
    /// Gets the condition, of type <c>Bool</c>. The body's locals are not in scope in it.
    /// </summary>
    public BoundExpression Condition { get; }
}
