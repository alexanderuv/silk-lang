using Silk.Compiler.Binding;

namespace Silk.Compiler.Emit;

/// <summary>
/// A chain of <c>String + value</c> concatenations, which the emitter emits as one
/// <c>String.Concat</c> call.
/// </summary>
internal static class Concatenation
{
    /// <summary>
    /// The operands of the chain of concatenations ending in <paramref name="concatenation"/>
    /// (<c>a + b + c</c> is <c>(a + b) + c</c>), left to right, without empty string
    /// literals, which add no text.
    /// </summary>
    public static IReadOnlyList<BoundExpression> Operands(BoundBinaryExpression concatenation)
    {
        var operands = new List<BoundExpression>();
        BoundExpression node = concatenation;
        while (node is BoundBinaryExpression { Operator.Kind: BoundBinaryOperatorKind.StringConcatenation } binary)
        {
            operands.Add(binary.Right);
            node = binary.Left;
        }

        operands.Add(node);
        operands.Reverse();
        operands.RemoveAll(operand => operand is BoundLiteralExpression { Value: "" });
        return operands;
    }
}
