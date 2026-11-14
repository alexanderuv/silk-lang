using System.Diagnostics;
using Silk.Compiler.Binding;

namespace Silk.Compiler.Emit;

/// <summary>
/// Computes an upper bound on the evaluation-stack depth a method body needs, for
/// the method header's <c>maxstack</c>. Over-estimating is safe; under-estimating
/// makes the method unverifiable.
/// </summary>
/// <remarks>
/// Visiting a statement gives the peak depth while it runs; visiting an expression
/// gives the peak depth while it is evaluated, plus the helper slots its own
/// instructions may push.
/// </remarks>
internal sealed class MaxStackEstimator : BoundTreeVisitor<int>
{
    /// <summary>
    /// Extra slots any single expression may use for the emitter's helper sequences
    /// (e.g. the culture argument of a to-string conversion, or a comparison constant).
    /// </summary>
    private const int HelperSlots = 2;

    private static readonly MaxStackEstimator Instance = new();

    private MaxStackEstimator()
    {
    }

    public static int Estimate(BoundBlockStatement body)
        => Instance.Visit(body) + HelperSlots;

    private int Max(IEnumerable<BoundNode> nodes)
        => nodes.Select(Visit).DefaultIfEmpty(0).Max();

    private int Optional(BoundNode? node)
        => node is null ? 0 : Visit(node);

    /// <summary>
    /// A loop body's depth. It counts the helper slots once more, as the estimate
    /// always has, so that emitted <c>maxstack</c> values stay the same.
    /// </summary>
    private int LoopBody(BoundBlockStatement body)
        => Visit(body) + HelperSlots;

    // ---- Statements ----

    protected internal override int VisitBlockStatement(BoundBlockStatement node) => Max(node.Statements);

    protected internal override int VisitExpressionStatement(BoundExpressionStatement node) => Visit(node.Expression);

    protected internal override int VisitVariableDeclaration(BoundVariableDeclaration node) => Optional(node.Initializer);

    protected internal override int VisitAssignmentStatement(BoundAssignmentStatement node) => Visit(node.Value);

    protected internal override int VisitWhileStatement(BoundWhileStatement node)
        => Math.Max(Visit(node.Condition), LoopBody(node.Body));

    protected internal override int VisitDoWhileStatement(BoundDoWhileStatement node)
        => Math.Max(LoopBody(node.Body), Visit(node.Condition));

    // The variable and the end are compared, or the variable and 1 added.
    protected internal override int VisitForRangeStatement(BoundForRangeStatement node)
        => Math.Max(Math.Max(Visit(node.Lower), Visit(node.Upper)), Math.Max(2, LoopBody(node.Body)));

    // ---- Expressions ----

    protected internal override int VisitLiteralExpression(BoundLiteralExpression node) => 1;

    protected internal override int VisitVariableExpression(BoundVariableExpression node) => 1;

    protected internal override int VisitParameterExpression(BoundParameterExpression node) => 1;

    protected internal override int VisitUnaryExpression(BoundUnaryExpression node) => Visit(node.Operand) + HelperSlots;

    // Loaded value, an optional duplicate, and the constant 1.
    protected internal override int VisitIncrementExpression(BoundIncrementExpression node) => 3;

    protected internal override int VisitConversionExpression(BoundConversionExpression node) => Visit(node.Operand);

    // At most: the array, its duplicate and an index, below the part being converted.
    protected internal override int VisitStringTemplateExpression(BoundStringTemplateExpression node)
        => Max(node.Parts) + 3 + HelperSlots;

    // The left value stays on the stack while the right operand is evaluated.
    protected internal override int VisitBinaryExpression(BoundBinaryExpression node)
        => Math.Max(Visit(node.Left), 1 + Visit(node.Right)) + HelperSlots;

    // Each argument is evaluated with the previous ones already on the stack.
    protected internal override int VisitCallExpression(BoundCallExpression node)
        => node.Arguments.Select((a, i) => i + Visit(a)).DefaultIfEmpty(0).Max() + HelperSlots;

    // Each branch starts from the depth the condition left behind (none).
    protected internal override int VisitIfExpression(BoundIfExpression node)
        => Math.Max(Visit(node.Condition), Math.Max(Visit(node.Then), Optional(node.Else)));

    protected internal override int VisitBlockExpression(BoundBlockExpression node)
        => Math.Max(Max(node.Statements), Optional(node.Value));

    // The values below are popped before the returned value is pushed.
    protected internal override int VisitReturnExpression(BoundReturnExpression node) => Optional(node.Value);

    protected internal override int VisitBreakExpression(BoundBreakExpression node) => 0;

    protected internal override int VisitContinueExpression(BoundContinueExpression node) => 0;

    // Each operand is stored before two of them are compared.
    protected internal override int VisitRangeTestExpression(BoundRangeTestExpression node)
        => Math.Max(Math.Max(Visit(node.Value), 2), Math.Max(Visit(node.Lower), Visit(node.Upper)));

    protected internal override int VisitErrorExpression(BoundErrorExpression node)
        => throw new UnreachableException("Cannot emit an expression that failed to bind.");
}
