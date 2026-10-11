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
        => Estimate(body.Statements) + HelperSlots;

    private static int Estimate(IReadOnlyList<BoundStatement> statements)
        => statements.Select(Estimate).DefaultIfEmpty(0).Max();

    private static int Estimate(BoundStatement statement) => statement switch
    {
        BoundExpressionStatement s => Depth(s.Expression),
        BoundVariableDeclaration s => s.Initializer is null ? 0 : Depth(s.Initializer),
        BoundAssignmentStatement s => Depth(s.Value),
        BoundBlockStatement s => Estimate(s.Statements),
        BoundWhileStatement s => Math.Max(Depth(s.Condition), Estimate(s.Body)),
        BoundDoWhileStatement s => Math.Max(Estimate(s.Body), Depth(s.Condition)),
        // The variable and the end are compared, or the variable and 1 added.
        BoundForRangeStatement s => Math.Max(Math.Max(Depth(s.Lower), Depth(s.Upper)), Math.Max(2, Estimate(s.Body))),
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
        // Each branch starts from the depth the condition left behind (none).
        BoundIfExpression e => Math.Max(Depth(e.Condition), Math.Max(Depth(e.Then), e.Else is null ? 0 : Depth(e.Else))),
        BoundBlockExpression e => Math.Max(Estimate(e.Statements), e.Value is null ? 0 : Depth(e.Value)),
        // The values below are popped before the returned value is pushed.
        BoundReturnExpression e => e.Value is null ? 0 : Depth(e.Value),
        BoundBreakExpression or BoundContinueExpression => 0,
        // Each operand is stored before two of them are compared.
        BoundRangeTestExpression e => Math.Max(Math.Max(Depth(e.Value), 2), Math.Max(Depth(e.Lower), Depth(e.Upper))),
        _ => throw new InvalidOperationException($"Unknown bound expression '{expression.GetType().Name}'."),
    };
}
