using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>while</c> loop: the condition is tested before each iteration.
/// </summary>
public sealed class BoundWhileStatement : BoundStatement
{
    public BoundWhileStatement(SyntaxNode syntax, BoundExpression condition, BoundBlockStatement body)
    {
        Syntax = syntax;
        Condition = condition;
        Body = body;
    }

    public override SyntaxNode? Syntax { get; }

    /// <summary>
    /// Gets the condition, of type <c>Bool</c>.
    /// </summary>
    public BoundExpression Condition { get; }

    /// <summary>
    /// Gets the loop body.
    /// </summary>
    public BoundBlockStatement Body { get; }
}
