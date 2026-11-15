using System.Diagnostics;

namespace Silk.Compiler.Binding;

/// <summary>
/// Visits a lowered tree, with one abstract method per bound node type the lowerer
/// leaves in place or makes: those that implement <see cref="ILoweredNode"/>. It has no method for a kind the lowerer
/// rewrites, so a pass deriving from it cannot handle one, and adding such a kind
/// changes no such pass.
/// </summary>
/// <typeparam name="TResult">The result of visiting a node.</typeparam>
internal abstract class LoweredTreeVisitor<TResult>
{
    /// <summary>
    /// Visits <paramref name="node"/> with the method for its type.
    /// </summary>
    /// <exception cref="UnreachableException"><paramref name="node"/> is of a kind the lowerer rewrites.</exception>
    protected internal TResult Visit(BoundNode node)
        => node is ILoweredNode lowered
            ? lowered.Accept(this)
            : throw new UnreachableException($"'{node.GetType().Name}' is not expected after lowering.");

    // ---- Statements ----

    /// <summary>Visits a block statement.</summary>
    protected internal abstract TResult VisitBlockStatement(BoundBlockStatement node);

    /// <summary>Visits an expression statement.</summary>
    protected internal abstract TResult VisitExpressionStatement(BoundExpressionStatement node);

    /// <summary>Visits a local declaration.</summary>
    protected internal abstract TResult VisitVariableDeclaration(BoundVariableDeclaration node);

    /// <summary>Visits an assignment to a local.</summary>
    protected internal abstract TResult VisitAssignmentStatement(BoundAssignmentStatement node);

    /// <summary>Visits a <c>while</c> loop.</summary>
    protected internal abstract TResult VisitWhileStatement(BoundWhileStatement node);

    /// <summary>Visits a <c>do-while</c> loop.</summary>
    protected internal abstract TResult VisitDoWhileStatement(BoundDoWhileStatement node);

    /// <summary>Visits the unreachable end the lowerer gives a function that returns a value.</summary>
    protected internal abstract TResult VisitUnreachableStatement(BoundUnreachableStatement node);

    // ---- Expressions ----

    /// <summary>Visits a literal.</summary>
    protected internal abstract TResult VisitLiteralExpression(BoundLiteralExpression node);

    /// <summary>Visits a reference to a local.</summary>
    protected internal abstract TResult VisitVariableExpression(BoundVariableExpression node);

    /// <summary>Visits a reference to a parameter.</summary>
    protected internal abstract TResult VisitParameterExpression(BoundParameterExpression node);

    /// <summary>Visits a function call, whose arguments are in parameter order.</summary>
    protected internal abstract TResult VisitCallExpression(BoundCallExpression node);

    /// <summary>Visits a unary operator.</summary>
    protected internal abstract TResult VisitUnaryExpression(BoundUnaryExpression node);

    /// <summary>Visits a binary operator.</summary>
    protected internal abstract TResult VisitBinaryExpression(BoundBinaryExpression node);

    /// <summary>Visits an increment or decrement of a local.</summary>
    protected internal abstract TResult VisitIncrementExpression(BoundIncrementExpression node);

    /// <summary>Visits an implicit numeric conversion.</summary>
    protected internal abstract TResult VisitConversionExpression(BoundConversionExpression node);

    /// <summary>Visits the concatenation of strings.</summary>
    protected internal abstract TResult VisitConcatenationExpression(BoundConcatenationExpression node);

    /// <summary>Visits the conversion of a number or a <c>Char</c> to text with the invariant culture.</summary>
    protected internal abstract TResult VisitConvertToStringExpression(BoundConvertToStringExpression node);

    /// <summary>Visits an <c>if</c>.</summary>
    protected internal abstract TResult VisitIfExpression(BoundIfExpression node);

    /// <summary>Visits a block used as a branch.</summary>
    protected internal abstract TResult VisitBlockExpression(BoundBlockExpression node);

    /// <summary>Visits a <c>return</c>.</summary>
    protected internal abstract TResult VisitReturnExpression(BoundReturnExpression node);

    /// <summary>Visits a <c>break</c>.</summary>
    protected internal abstract TResult VisitBreakExpression(BoundBreakExpression node);

    /// <summary>Visits a <c>continue</c>.</summary>
    protected internal abstract TResult VisitContinueExpression(BoundContinueExpression node);

    /// <summary>
    /// Visits an error, which only a program that bound with errors has. Such a program
    /// is lowered for flow analysis but never emitted.
    /// </summary>
    protected internal abstract TResult VisitErrorExpression(BoundErrorExpression node);
}
