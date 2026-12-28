namespace Silk.Compiler.Binding;

/// <summary>
/// Visits bound nodes, with one abstract method per concrete bound node type. A
/// subclass handles every node type or does not compile, so adding a node type
/// shows every pass that must handle it.
/// </summary>
/// <remarks>
/// <see cref="Visit"/> dispatches through <see cref="BoundNode.Accept{TResult}"/> to
/// the method for the node's type. Passes that only care about a few node types
/// derive from <see cref="BoundTreeWalker"/> or <see cref="BoundTreeRewriter"/> instead.
/// </remarks>
/// <typeparam name="TResult">The result of visiting a node.</typeparam>
internal abstract class BoundTreeVisitor<TResult>
{
    /// <summary>
    /// Visits <paramref name="node"/> with the method for its type.
    /// </summary>
    protected internal virtual TResult Visit(BoundNode node) => node.Accept(this);

    // ---- Statements ----

    /// <summary>Visits a block statement.</summary>
    protected internal abstract TResult VisitBlockStatement(BoundBlockStatement node);

    /// <summary>Visits an expression statement.</summary>
    protected internal abstract TResult VisitExpressionStatement(BoundExpressionStatement node);

    /// <summary>Visits a local declaration.</summary>
    protected internal abstract TResult VisitVariableDeclaration(BoundVariableDeclaration node);

    /// <summary>Visits an assignment to a local.</summary>
    protected internal abstract TResult VisitAssignmentStatement(BoundAssignmentStatement node);

    /// <summary>Visits an assignment to a .NET field.</summary>
    protected internal abstract TResult VisitFieldAssignmentStatement(BoundFieldAssignmentStatement node);

    /// <summary>Visits an assignment of <c>self</c>.</summary>
    protected internal abstract TResult VisitSelfAssignmentStatement(BoundSelfAssignmentStatement node);

    /// <summary>Visits an assignment of an array element.</summary>
    protected internal abstract TResult VisitElementAssignmentStatement(BoundElementAssignmentStatement node);

    /// <summary>Visits a <c>while</c> loop.</summary>
    protected internal abstract TResult VisitWhileStatement(BoundWhileStatement node);

    /// <summary>Visits a <c>do-while</c> loop.</summary>
    protected internal abstract TResult VisitDoWhileStatement(BoundDoWhileStatement node);

    /// <summary>Visits a <c>for</c> loop over a range.</summary>
    protected internal abstract TResult VisitForRangeStatement(BoundForRangeStatement node);

    /// <summary>Visits the unreachable end the lowerer gives a function that returns a value.</summary>
    protected internal abstract TResult VisitUnreachableStatement(BoundUnreachableStatement node);

    // ---- Expressions ----

    /// <summary>Visits a literal.</summary>
    protected internal abstract TResult VisitLiteralExpression(BoundLiteralExpression node);

    /// <summary>Visits a default value from metadata that no literal has the type of.</summary>
    protected internal abstract TResult VisitTypedConstantExpression(BoundTypedConstantExpression node);

    /// <summary>Visits a reference to a local.</summary>
    protected internal abstract TResult VisitVariableExpression(BoundVariableExpression node);

    /// <summary>Visits a reference to a parameter.</summary>
    protected internal abstract TResult VisitParameterExpression(BoundParameterExpression node);

    /// <summary>Visits the object or struct that a method is called on.</summary>
    protected internal abstract TResult VisitSelfExpression(BoundSelfExpression node);

    /// <summary>Visits a read of a .NET field or constant.</summary>
    protected internal abstract TResult VisitFieldExpression(BoundFieldExpression node);

    /// <summary>Visits a read of an array element.</summary>
    protected internal abstract TResult VisitElementExpression(BoundElementExpression node);

    /// <summary>Visits the creation of an array.</summary>
    protected internal abstract TResult VisitArrayCreationExpression(BoundArrayCreationExpression node);

    /// <summary>Visits a function call.</summary>
    protected internal abstract TResult VisitCallExpression(BoundCallExpression node);

    /// <summary>Visits a unary operator.</summary>
    protected internal abstract TResult VisitUnaryExpression(BoundUnaryExpression node);

    /// <summary>Visits a binary operator.</summary>
    protected internal abstract TResult VisitBinaryExpression(BoundBinaryExpression node);

    /// <summary>Visits an increment or decrement of a local.</summary>
    protected internal abstract TResult VisitIncrementExpression(BoundIncrementExpression node);

    /// <summary>Visits a string template.</summary>
    protected internal abstract TResult VisitStringTemplateExpression(BoundStringTemplateExpression node);

    /// <summary>Visits a conversion, implicit or by a member such as <c>ToInt()</c>.</summary>
    protected internal abstract TResult VisitConversionExpression(BoundConversionExpression node);

    /// <summary>Visits the concatenation of strings the lowerer makes.</summary>
    protected internal abstract TResult VisitConcatenationExpression(BoundConcatenationExpression node);

    /// <summary>Visits a test for null or for the type of an object.</summary>
    protected internal abstract TResult VisitTypeTestExpression(BoundTypeTestExpression node);

    /// <summary>Visits a cast of an object, checked or to a type it is known to have.</summary>
    protected internal abstract TResult VisitCastExpression(BoundCastExpression node);

    /// <summary>Visits a <c>!!</c>.</summary>
    protected internal abstract TResult VisitNotNullExpression(BoundNotNullExpression node);

    /// <summary>Visits the choice of another string than null, which the lowerer makes.</summary>
    protected internal abstract TResult VisitCoalesceExpression(BoundCoalesceExpression node);

    /// <summary>Visits a safe call.</summary>
    protected internal abstract TResult VisitSafeCallExpression(BoundSafeCallExpression node);

    /// <summary>Visits a <c>??</c>.</summary>
    protected internal abstract TResult VisitNullCoalescingExpression(BoundNullCoalescingExpression node);

    /// <summary>Visits an <c>if</c>.</summary>
    protected internal abstract TResult VisitIfExpression(BoundIfExpression node);

    /// <summary>Visits a block used as a branch.</summary>
    protected internal abstract TResult VisitBlockExpression(BoundBlockExpression node);

    /// <summary>Visits a <c>when</c>.</summary>
    protected internal abstract TResult VisitWhenExpression(BoundWhenExpression node);

    /// <summary>Visits an entry of a <c>when</c>.</summary>
    protected internal abstract TResult VisitWhenEntry(BoundWhenEntry node);

    /// <summary>Visits a range test.</summary>
    protected internal abstract TResult VisitRangeTestExpression(BoundRangeTestExpression node);

    /// <summary>Visits a <c>try</c>.</summary>
    protected internal abstract TResult VisitTryExpression(BoundTryExpression node);

    /// <summary>Visits a <c>catch</c> block.</summary>
    protected internal abstract TResult VisitCatchClause(BoundCatchClause node);

    /// <summary>Visits a <c>throw</c>.</summary>
    protected internal abstract TResult VisitThrowExpression(BoundThrowExpression node);

    /// <summary>Visits a <c>return</c>.</summary>
    protected internal abstract TResult VisitReturnExpression(BoundReturnExpression node);

    /// <summary>Visits a <c>break</c>.</summary>
    protected internal abstract TResult VisitBreakExpression(BoundBreakExpression node);

    /// <summary>Visits a <c>continue</c>.</summary>
    protected internal abstract TResult VisitContinueExpression(BoundContinueExpression node);

    /// <summary>Visits the placeholder for an expression that failed to bind.</summary>
    protected internal abstract TResult VisitErrorExpression(BoundErrorExpression node);
}
