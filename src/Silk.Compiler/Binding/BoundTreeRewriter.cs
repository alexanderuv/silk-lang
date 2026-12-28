using System.Collections.Immutable;

namespace Silk.Compiler.Binding;

/// <summary>
/// Rewrites a bound tree bottom-up. Each method rewrites the node's children and
/// returns the node itself when none of them changed, or a copy with the rewritten
/// children otherwise, so only the path from the root to a change is rebuilt. A
/// pass overrides the node types it replaces.
/// </summary>
/// <remarks>
/// A statement must be rewritten to a statement and an expression to an
/// expression. A loop body must stay a <see cref="BoundBlockStatement"/>.
/// </remarks>
internal abstract class BoundTreeRewriter : BoundTreeVisitor<BoundNode>
{
    /// <summary>
    /// Rewrites <paramref name="node"/>, which must stay a statement.
    /// </summary>
    public BoundStatement RewriteStatement(BoundStatement node) => (BoundStatement)Visit(node);

    /// <summary>
    /// Rewrites <paramref name="node"/>, which must stay an expression.
    /// </summary>
    public BoundExpression RewriteExpression(BoundExpression node) => (BoundExpression)Visit(node);

    /// <summary>
    /// Rewrites <paramref name="node"/>, which must stay a block statement.
    /// </summary>
    public BoundBlockStatement RewriteBlock(BoundBlockStatement node) => (BoundBlockStatement)Visit(node);

    /// <summary>
    /// Rewrites <paramref name="node"/> if there is one.
    /// </summary>
    protected BoundExpression? RewriteOptional(BoundExpression? node)
        => node is null ? null : RewriteExpression(node);

    /// <summary>
    /// Rewrites each node of <paramref name="nodes"/>, returning the list itself when
    /// none of them changed.
    /// </summary>
    protected IReadOnlyList<T> RewriteList<T>(IReadOnlyList<T> nodes)
        where T : BoundNode
    {
        List<T>? rewritten = null;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = (T)Visit(nodes[i]);
            if (rewritten is null && node != nodes[i])
            {
                rewritten = new List<T>(nodes.Count);
                for (var j = 0; j < i; j++)
                    rewritten.Add(nodes[j]);
            }

            rewritten?.Add(node);
        }

        return rewritten ?? nodes;
    }

    /// <summary>
    /// Rewrites each node of <paramref name="nodes"/>, returning the array itself when
    /// none of them changed.
    /// </summary>
    protected ImmutableArray<T> RewriteList<T>(ImmutableArray<T> nodes)
        where T : BoundNode
    {
        ImmutableArray<T>.Builder? rewritten = null;
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = (T)Visit(nodes[i]);
            if (rewritten is null && node != nodes[i])
            {
                rewritten = ImmutableArray.CreateBuilder<T>(nodes.Length);
                rewritten.AddRange(nodes, i);
            }

            rewritten?.Add(node);
        }

        return rewritten?.MoveToImmutable() ?? nodes;
    }

    // ---- Statements ----

    /// <inheritdoc/>
    protected internal override BoundNode VisitBlockStatement(BoundBlockStatement node)
    {
        var statements = RewriteList(node.Statements);
        return statements == node.Statements ? node : new BoundBlockStatement(node.Syntax, statements);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitExpressionStatement(BoundExpressionStatement node)
    {
        var expression = RewriteExpression(node.Expression);
        return expression == node.Expression ? node : new BoundExpressionStatement(node.Syntax, expression);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitVariableDeclaration(BoundVariableDeclaration node)
    {
        var initializer = RewriteOptional(node.Initializer);
        return initializer == node.Initializer ? node : new BoundVariableDeclaration(node.Syntax, node.Variable, initializer);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitAssignmentStatement(BoundAssignmentStatement node)
    {
        var value = RewriteExpression(node.Value);
        return value == node.Value ? node : new BoundAssignmentStatement(node.Syntax, node.Variable, value);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitFieldAssignmentStatement(BoundFieldAssignmentStatement node)
    {
        var receiver = RewriteOptional(node.Receiver);
        var value = RewriteExpression(node.Value);
        return receiver == node.Receiver && value == node.Value
            ? node
            : new BoundFieldAssignmentStatement(node.Syntax, node.Field, receiver, value);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitSelfAssignmentStatement(BoundSelfAssignmentStatement node)
    {
        var value = RewriteExpression(node.Value);
        return value == node.Value ? node : new BoundSelfAssignmentStatement(node.Syntax, node.Type, value);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitElementAssignmentStatement(BoundElementAssignmentStatement node)
    {
        var array = RewriteExpression(node.Array);
        var index = RewriteExpression(node.Index);
        var value = RewriteExpression(node.Value);
        return array == node.Array && index == node.Index && value == node.Value
            ? node
            : new BoundElementAssignmentStatement(node.Syntax, array, index, value);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitWhileStatement(BoundWhileStatement node)
    {
        var condition = RewriteExpression(node.Condition);
        var body = RewriteBlock(node.Body);
        return condition == node.Condition && body == node.Body
            ? node
            : new BoundWhileStatement(node.Syntax, node.Target, condition, body);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitDoWhileStatement(BoundDoWhileStatement node)
    {
        var body = RewriteBlock(node.Body);
        var condition = RewriteExpression(node.Condition);
        return body == node.Body && condition == node.Condition
            ? node
            : new BoundDoWhileStatement(node.Syntax, node.Target, body, condition);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitForRangeStatement(BoundForRangeStatement node)
    {
        var lower = RewriteExpression(node.Lower);
        var upper = RewriteExpression(node.Upper);
        var body = RewriteBlock(node.Body);
        return lower == node.Lower && upper == node.Upper && body == node.Body
            ? node
            : new BoundForRangeStatement(node.Syntax, node.Target, node.Variable, lower, upper, node.IsInclusive, body);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitUnreachableStatement(BoundUnreachableStatement node) => node;

    // ---- Expressions ----

    /// <inheritdoc/>
    protected internal override BoundNode VisitLiteralExpression(BoundLiteralExpression node) => node;

    /// <inheritdoc/>
    protected internal override BoundNode VisitTypedConstantExpression(BoundTypedConstantExpression node) => node;

    /// <inheritdoc/>
    protected internal override BoundNode VisitVariableExpression(BoundVariableExpression node) => node;

    /// <inheritdoc/>
    protected internal override BoundNode VisitParameterExpression(BoundParameterExpression node) => node;

    /// <inheritdoc/>
    protected internal override BoundNode VisitSelfExpression(BoundSelfExpression node) => node;

    /// <inheritdoc/>
    protected internal override BoundNode VisitFieldExpression(BoundFieldExpression node)
    {
        var receiver = RewriteOptional(node.Receiver);
        return receiver == node.Receiver ? node : new BoundFieldExpression(node.Syntax, node.Field, receiver);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitArrayCreationExpression(BoundArrayCreationExpression node) => node;

    /// <inheritdoc/>
    protected internal override BoundNode VisitElementExpression(BoundElementExpression node)
    {
        var array = RewriteExpression(node.Array);
        var index = RewriteExpression(node.Index);
        return array == node.Array && index == node.Index ? node : new BoundElementExpression(node.Syntax, array, index);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitCallExpression(BoundCallExpression node)
    {
        var receiver = RewriteOptional(node.Receiver);
        var arguments = RewriteList(node.Arguments);
        return receiver == node.Receiver && arguments == node.Arguments
            ? node
            : node.With(arguments, node.ParameterForArgument, receiver);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitUnaryExpression(BoundUnaryExpression node)
    {
        var operand = RewriteExpression(node.Operand);
        return operand == node.Operand ? node : new BoundUnaryExpression(node.Syntax, node.Operator, operand);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitBinaryExpression(BoundBinaryExpression node)
    {
        var left = RewriteExpression(node.Left);
        var right = RewriteExpression(node.Right);
        return left == node.Left && right == node.Right
            ? node
            : new BoundBinaryExpression(node.Syntax, left, node.Operator, right);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitIncrementExpression(BoundIncrementExpression node) => node;

    /// <inheritdoc/>
    protected internal override BoundNode VisitStringTemplateExpression(BoundStringTemplateExpression node)
    {
        var parts = RewriteList(node.Parts);
        return parts == node.Parts ? node : new BoundStringTemplateExpression(node.Syntax, parts);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitConversionExpression(BoundConversionExpression node)
    {
        var operand = RewriteExpression(node.Operand);
        return operand == node.Operand ? node : new BoundConversionExpression(operand, node.Type, node.Syntax);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitConcatenationExpression(BoundConcatenationExpression node)
    {
        var operands = RewriteList(node.Operands);
        return operands == node.Operands ? node : new BoundConcatenationExpression(node.Syntax, operands);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitTypeTestExpression(BoundTypeTestExpression node)
    {
        var operand = RewriteExpression(node.Operand);
        return operand == node.Operand ? node : new BoundTypeTestExpression(node.Syntax, operand, node.TestedType);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitCastExpression(BoundCastExpression node)
    {
        var operand = RewriteExpression(node.Operand);
        return operand == node.Operand ? node : new BoundCastExpression(node.Syntax, operand, node.Type, node.Kind);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitNotNullExpression(BoundNotNullExpression node)
    {
        var operand = RewriteExpression(node.Operand);
        return operand == node.Operand ? node : new BoundNotNullExpression(node.Syntax, operand);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitCoalesceExpression(BoundCoalesceExpression node)
    {
        var left = RewriteExpression(node.Left);
        var right = RewriteExpression(node.Right);
        return left == node.Left && right == node.Right ? node : new BoundCoalesceExpression(node.Syntax, left, right);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitSafeCallExpression(BoundSafeCallExpression node)
    {
        var receiver = RewriteExpression(node.Receiver);
        var access = RewriteExpression(node.Access);
        return receiver == node.Receiver && access == node.Access ? node : new BoundSafeCallExpression(node.Syntax, receiver, node.Present, access);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitNullCoalescingExpression(BoundNullCoalescingExpression node)
    {
        var left = RewriteExpression(node.Left);
        var value = RewriteExpression(node.Value);
        var right = RewriteExpression(node.Right);
        return left == node.Left && value == node.Value && right == node.Right
            ? node
            : new BoundNullCoalescingExpression(node.Syntax, left, node.Present, value, right);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitIfExpression(BoundIfExpression node)
    {
        var condition = RewriteExpression(node.Condition);
        var then = RewriteExpression(node.Then);
        var @else = RewriteOptional(node.Else);
        return condition == node.Condition && then == node.Then && @else == node.Else
            ? node
            : new BoundIfExpression(node.Syntax, condition, then, @else, node.Type);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitBlockExpression(BoundBlockExpression node)
    {
        var statements = RewriteList(node.Statements);
        var value = RewriteOptional(node.Value);
        return statements == node.Statements && value == node.Value
            ? node
            : new BoundBlockExpression(node.Syntax, statements, value);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitWhenExpression(BoundWhenExpression node)
    {
        var subject = RewriteOptional(node.Subject);
        var entries = RewriteList(node.Entries);
        var @else = RewriteOptional(node.Else);
        return subject == node.Subject && entries == node.Entries && @else == node.Else
            ? node
            : new BoundWhenExpression(node.Syntax, subject, node.SubjectVariable, entries, @else, node.IsExhaustive, node.Type);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitWhenEntry(BoundWhenEntry node)
    {
        var conditions = RewriteList(node.Conditions);
        var body = RewriteExpression(node.Body);
        return conditions == node.Conditions && body == node.Body
            ? node
            : new BoundWhenEntry(node.Syntax, conditions, body);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitRangeTestExpression(BoundRangeTestExpression node)
    {
        var value = RewriteExpression(node.Value);
        var lower = RewriteExpression(node.Lower);
        var upper = RewriteExpression(node.Upper);
        return value == node.Value && lower == node.Lower && upper == node.Upper
            ? node
            : new BoundRangeTestExpression(node.Syntax, value, lower, upper, node.IsInclusive, node.IsNegated);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitTryExpression(BoundTryExpression node)
    {
        var body = RewriteExpression(node.Body);
        var catches = RewriteList(node.Catches);
        var last = node.Finally is null ? null : RewriteExpression(node.Finally);
        return body == node.Body && catches == node.Catches && last == node.Finally ? node : new BoundTryExpression(node.Syntax, body, catches, last, node.Type);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitCatchClause(BoundCatchClause node)
    {
        var body = RewriteExpression(node.Body);
        return body == node.Body ? node : new BoundCatchClause(node.Syntax, node.ExceptionType, node.Variable, body);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitThrowExpression(BoundThrowExpression node)
    {
        var exception = RewriteExpression(node.Exception);
        return exception == node.Exception ? node : new BoundThrowExpression(node.Syntax, exception, node.LacksException);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitReturnExpression(BoundReturnExpression node)
    {
        var value = RewriteOptional(node.Value);
        return value == node.Value ? node : new BoundReturnExpression(node.Syntax, value);
    }

    /// <inheritdoc/>
    protected internal override BoundNode VisitBreakExpression(BoundBreakExpression node) => node;

    /// <inheritdoc/>
    protected internal override BoundNode VisitContinueExpression(BoundContinueExpression node) => node;

    /// <inheritdoc/>
    protected internal override BoundNode VisitErrorExpression(BoundErrorExpression node) => node;
}
