using Silk.Compiler.Binding;

namespace Silk.Compiler.Emit;

/// <summary>
/// Computes an upper bound on the evaluation-stack depth a method body needs, for
/// the method header's <c>maxstack</c>. Over-estimating is safe; under-estimating
/// makes the method unverifiable.
/// </summary>
internal static class MaxStackEstimator
{
    /// <summary>
    /// Extra slots any single expression may use for the emitter's helper sequences
    /// (e.g. the culture argument of a to-string conversion, or a comparison constant).
    /// </summary>
    private const int HelperSlots = 2;

    public static int Estimate(BoundBlockStatement body)
        => body.Statements.Select(Estimate).DefaultIfEmpty(0).Max() + HelperSlots;

    private static int Estimate(BoundStatement statement) => statement switch
    {
        BoundExpressionStatement s => Depth(s.Expression),
        BoundVariableDeclaration s => s.Initializer is null ? 0 : Depth(s.Initializer),
        BoundReturnStatement s => s.Expression is null ? 0 : Depth(s.Expression),
        BoundAssignmentStatement s => Depth(s.Value),
        BoundBlockStatement s => s.Statements.Select(Estimate).DefaultIfEmpty(0).Max(),
        _ => throw new InvalidOperationException($"Unknown bound statement '{statement.GetType().Name}'."),
    };

    /// <summary>
    /// The peak stack depth while evaluating <paramref name="expression"/>, plus
    /// the helper slots its own instructions may push.
    /// </summary>
    private static int Depth(BoundExpression expression) => expression switch
    {
        BoundLiteralExpression or BoundVariableExpression or BoundParameterExpression => 1,
        BoundUnaryExpression e => Depth(e.Operand) + HelperSlots,
        // Loaded value, an optional duplicate, and the constant 1.
        BoundIncrementExpression => 3,
        BoundConversionExpression e => Depth(e.Operand),
        // At most: the array, its duplicate and an index, below the part being converted.
        BoundStringTemplateExpression e => e.Parts.Select(Depth).DefaultIfEmpty(0).Max() + 3 + HelperSlots,
        // The left value stays on the stack while the right operand is evaluated.
        BoundBinaryExpression e => Math.Max(Depth(e.Left), 1 + Depth(e.Right)) + HelperSlots,
        // Each argument is evaluated with the previous ones already on the stack.
        BoundCallExpression e => e.Arguments.Select((a, i) => i + Depth(a)).DefaultIfEmpty(0).Max() + HelperSlots,
        _ => throw new InvalidOperationException($"Unknown bound expression '{expression.GetType().Name}'."),
    };
}
