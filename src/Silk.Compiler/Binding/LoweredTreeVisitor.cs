using System.Diagnostics;

namespace Silk.Compiler.Binding;

/// <summary>
/// Visits a lowered tree, with one abstract method per bound node type the lowerer
/// leaves in place or makes: those that implement <see cref="ILoweredNode"/>. It has
/// no method for a kind the lowerer rewrites, so a pass deriving from it cannot
/// handle one, and adding such a kind changes no such pass.
/// </summary>
internal abstract class LoweredTreeVisitor
{
    /// <summary>
    /// Visits <paramref name="node"/> with the method for its type.
    /// </summary>
    /// <exception cref="UnreachableException"><paramref name="node"/> is of a kind the lowerer rewrites.</exception>
    protected internal void Visit(BoundNode node)
    {
        if (node is not ILoweredNode lowered)
            throw new UnreachableException($"'{node.GetType().Name}' is not expected after lowering.");

        lowered.Accept(this);
    }

    // ---- Statements ----

    /// <summary>Visits a block statement.</summary>
    protected internal abstract void VisitBlockStatement(BoundBlockStatement node);

    /// <summary>Visits an expression statement.</summary>
    protected internal abstract void VisitExpressionStatement(BoundExpressionStatement node);

    /// <summary>Visits a local declaration.</summary>
    protected internal abstract void VisitVariableDeclaration(BoundVariableDeclaration node);

    /// <summary>Visits an assignment to a local.</summary>
    protected internal abstract void VisitAssignmentStatement(BoundAssignmentStatement node);

    /// <summary>Visits an assignment to a .NET field.</summary>
    protected internal abstract void VisitFieldAssignmentStatement(BoundFieldAssignmentStatement node);

    /// <summary>Visits an assignment of <c>self</c>.</summary>
    protected internal abstract void VisitSelfAssignmentStatement(BoundSelfAssignmentStatement node);

    /// <summary>Visits an assignment of an array element.</summary>
    protected internal abstract void VisitElementAssignmentStatement(BoundElementAssignmentStatement node);

    /// <summary>Visits a <c>while</c> loop.</summary>
    protected internal abstract void VisitWhileStatement(BoundWhileStatement node);

    /// <summary>Visits a <c>do-while</c> loop.</summary>
    protected internal abstract void VisitDoWhileStatement(BoundDoWhileStatement node);

    /// <summary>Visits the unreachable end the lowerer gives a function that returns a value.</summary>
    protected internal abstract void VisitUnreachableStatement(BoundUnreachableStatement node);

    // ---- Expressions ----

    /// <summary>Visits a literal.</summary>
    protected internal abstract void VisitLiteralExpression(BoundLiteralExpression node);

    /// <summary>Visits a default value from metadata that no literal has the type of.</summary>
    protected internal abstract void VisitTypedConstantExpression(BoundTypedConstantExpression node);

    /// <summary>Visits a reference to a local.</summary>
    protected internal abstract void VisitVariableExpression(BoundVariableExpression node);

    /// <summary>Visits a reference to a parameter.</summary>
    protected internal abstract void VisitParameterExpression(BoundParameterExpression node);

    /// <summary>Visits the object or struct that a method is called on.</summary>
    protected internal abstract void VisitSelfExpression(BoundSelfExpression node);

    /// <summary>Visits a read of a .NET field or constant.</summary>
    protected internal abstract void VisitFieldExpression(BoundFieldExpression node);

    /// <summary>Visits the creation of an array.</summary>
    protected internal abstract void VisitArrayCreationExpression(BoundArrayCreationExpression node);

    /// <summary>Visits a read of an array element.</summary>
    protected internal abstract void VisitElementExpression(BoundElementExpression node);

    /// <summary>Visits a function call, whose arguments are in parameter order.</summary>
    protected internal abstract void VisitCallExpression(BoundCallExpression node);

    /// <summary>Visits a unary operator.</summary>
    protected internal abstract void VisitUnaryExpression(BoundUnaryExpression node);

    /// <summary>Visits a binary operator.</summary>
    protected internal abstract void VisitBinaryExpression(BoundBinaryExpression node);

    /// <summary>Visits an increment or decrement of a local.</summary>
    protected internal abstract void VisitIncrementExpression(BoundIncrementExpression node);

    /// <summary>Visits a conversion, implicit or by a member such as <c>ToInt()</c>.</summary>
    protected internal abstract void VisitConversionExpression(BoundConversionExpression node);

    /// <summary>Visits the concatenation of strings.</summary>
    protected internal abstract void VisitConcatenationExpression(BoundConcatenationExpression node);

    /// <summary>Visits a test for null or for the type of an object.</summary>
    protected internal abstract void VisitTypeTestExpression(BoundTypeTestExpression node);

    /// <summary>Visits a cast of an object, checked or to a type it is known to have.</summary>
    protected internal abstract void VisitCastExpression(BoundCastExpression node);

    /// <summary>Visits a check that a value is not null.</summary>
    protected internal abstract void VisitNotNullExpression(BoundNotNullExpression node);

    /// <summary>Visits the choice of another string than null.</summary>
    protected internal abstract void VisitCoalesceExpression(BoundCoalesceExpression node);

    /// <summary>Visits an <c>if</c>.</summary>
    protected internal abstract void VisitIfExpression(BoundIfExpression node);

    /// <summary>Visits a block used as a branch.</summary>
    protected internal abstract void VisitBlockExpression(BoundBlockExpression node);

    /// <summary>Visits a <c>try</c>.</summary>
    protected internal abstract void VisitTryExpression(BoundTryExpression node);

    /// <summary>Visits a <c>catch</c> block.</summary>
    protected internal abstract void VisitCatchClause(BoundCatchClause node);

    /// <summary>Visits a <c>throw</c>.</summary>
    protected internal abstract void VisitThrowExpression(BoundThrowExpression node);

    /// <summary>Visits a <c>return</c>.</summary>
    protected internal abstract void VisitReturnExpression(BoundReturnExpression node);

    /// <summary>Visits a <c>break</c>.</summary>
    protected internal abstract void VisitBreakExpression(BoundBreakExpression node);

    /// <summary>Visits a <c>continue</c>.</summary>
    protected internal abstract void VisitContinueExpression(BoundContinueExpression node);

    /// <summary>
    /// Visits an error, which only a program that bound with errors has. Such a program is never emitted, and flow analysis leaves out
    /// the code with the error.
    /// </summary>
    protected internal abstract void VisitErrorExpression(BoundErrorExpression node);
}
