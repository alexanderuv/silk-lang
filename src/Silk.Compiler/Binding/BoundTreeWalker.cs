namespace Silk.Compiler.Binding;

/// <summary>
/// Visits every node of a bound tree, children in evaluation order. A pass
/// overrides only the node types it cares about, and calls the base method where
/// it still wants the node's children visited.
/// </summary>
internal abstract class BoundTreeWalker : BoundTreeVisitor<object?>
{
    /// <summary>
    /// Visits each node of <paramref name="nodes"/> in order.
    /// </summary>
    protected void VisitList(IEnumerable<BoundNode> nodes)
    {
        foreach (var node in nodes)
            Visit(node);
    }

    /// <summary>
    /// Visits <paramref name="node"/> if there is one.
    /// </summary>
    protected void VisitOptional(BoundNode? node)
    {
        if (node is not null)
            Visit(node);
    }

    // ---- Statements ----

    /// <inheritdoc/>
    protected internal override object? VisitBlockStatement(BoundBlockStatement node)
    {
        VisitList(node.Statements);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitExpressionStatement(BoundExpressionStatement node)
        => Visit(node.Expression);

    /// <inheritdoc/>
    protected internal override object? VisitVariableDeclaration(BoundVariableDeclaration node)
    {
        VisitOptional(node.Initializer);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitAssignmentStatement(BoundAssignmentStatement node)
        => Visit(node.Value);

    /// <inheritdoc/>
    protected internal override object? VisitFieldAssignmentStatement(BoundFieldAssignmentStatement node)
    {
        VisitOptional(node.Receiver);
        return Visit(node.Value);
    }

    /// <inheritdoc/>
    protected internal override object? VisitSelfAssignmentStatement(BoundSelfAssignmentStatement node)
        => Visit(node.Value);

    /// <inheritdoc/>
    protected internal override object? VisitElementAssignmentStatement(BoundElementAssignmentStatement node)
    {
        Visit(node.Array);
        Visit(node.Index);
        return Visit(node.Value);
    }

    /// <inheritdoc/>
    protected internal override object? VisitWhileStatement(BoundWhileStatement node)
    {
        Visit(node.Condition);
        return Visit(node.Body);
    }

    /// <inheritdoc/>
    protected internal override object? VisitDoWhileStatement(BoundDoWhileStatement node)
    {
        Visit(node.Body);
        return Visit(node.Condition);
    }

    /// <inheritdoc/>
    protected internal override object? VisitForRangeStatement(BoundForRangeStatement node)
    {
        Visit(node.Lower);
        Visit(node.Upper);
        return Visit(node.Body);
    }

    /// <inheritdoc/>
    protected internal override object? VisitUnreachableStatement(BoundUnreachableStatement node) => null;

    // ---- Expressions ----

    /// <inheritdoc/>
    protected internal override object? VisitLiteralExpression(BoundLiteralExpression node) => null;

    /// <inheritdoc/>
    protected internal override object? VisitTypedConstantExpression(BoundTypedConstantExpression node) => null;

    /// <inheritdoc/>
    protected internal override object? VisitVariableExpression(BoundVariableExpression node) => null;

    /// <inheritdoc/>
    protected internal override object? VisitParameterExpression(BoundParameterExpression node) => null;

    /// <inheritdoc/>
    protected internal override object? VisitSelfExpression(BoundSelfExpression node) => null;

    /// <inheritdoc/>
    protected internal override object? VisitFieldExpression(BoundFieldExpression node)
    {
        VisitOptional(node.Receiver);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitArrayCreationExpression(BoundArrayCreationExpression node) => null;

    /// <inheritdoc/>
    protected internal override object? VisitElementExpression(BoundElementExpression node)
    {
        Visit(node.Array);
        return Visit(node.Index);
    }

    /// <inheritdoc/>
    protected internal override object? VisitCallExpression(BoundCallExpression node)
    {
        VisitOptional(node.Receiver);
        VisitList(node.Arguments);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitUnaryExpression(BoundUnaryExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override object? VisitBinaryExpression(BoundBinaryExpression node)
    {
        Visit(node.Left);
        return Visit(node.Right);
    }

    /// <inheritdoc/>
    protected internal override object? VisitIncrementExpression(BoundIncrementExpression node) => null;

    /// <inheritdoc/>
    protected internal override object? VisitStringTemplateExpression(BoundStringTemplateExpression node)
    {
        VisitList(node.Parts);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitConversionExpression(BoundConversionExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override object? VisitConcatenationExpression(BoundConcatenationExpression node)
    {
        foreach (var operand in node.Operands)
            Visit(operand);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitTypeTestExpression(BoundTypeTestExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override object? VisitCastExpression(BoundCastExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override object? VisitNotNullExpression(BoundNotNullExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override object? VisitCoalesceExpression(BoundCoalesceExpression node)
    {
        Visit(node.Left);
        return Visit(node.Right);
    }

    /// <inheritdoc/>
    protected internal override object? VisitSafeCallExpression(BoundSafeCallExpression node)
    {
        Visit(node.Receiver);
        return Visit(node.Access);
    }

    /// <inheritdoc/>
    protected internal override object? VisitNullCoalescingExpression(BoundNullCoalescingExpression node)
    {
        Visit(node.Left);
        Visit(node.Value);
        return Visit(node.Right);
    }

    /// <inheritdoc/>
    protected internal override object? VisitIfExpression(BoundIfExpression node)
    {
        Visit(node.Condition);
        Visit(node.Then);
        VisitOptional(node.Else);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitBlockExpression(BoundBlockExpression node)
    {
        VisitList(node.Statements);
        VisitOptional(node.Value);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitWhenExpression(BoundWhenExpression node)
    {
        VisitOptional(node.Subject);
        VisitList(node.Entries);
        VisitOptional(node.Else);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitWhenEntry(BoundWhenEntry node)
    {
        VisitList(node.Conditions);
        return Visit(node.Body);
    }

    /// <inheritdoc/>
    protected internal override object? VisitRangeTestExpression(BoundRangeTestExpression node)
    {
        Visit(node.Value);
        Visit(node.Lower);
        return Visit(node.Upper);
    }

    /// <inheritdoc/>
    protected internal override object? VisitTryExpression(BoundTryExpression node)
    {
        Visit(node.Body);
        VisitList(node.Catches);
        return node.Finally is null ? null : Visit(node.Finally);
    }

    /// <inheritdoc/>
    protected internal override object? VisitCatchClause(BoundCatchClause node) => Visit(node.Body);

    /// <inheritdoc/>
    protected internal override object? VisitThrowExpression(BoundThrowExpression node)
    {
        VisitOptional(node.Exception);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitReturnExpression(BoundReturnExpression node)
    {
        VisitOptional(node.Value);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitBreakExpression(BoundBreakExpression node) => null;

    /// <inheritdoc/>
    protected internal override object? VisitContinueExpression(BoundContinueExpression node) => null;

    /// <inheritdoc/>
    protected internal override object? VisitErrorExpression(BoundErrorExpression node) => null;
}
