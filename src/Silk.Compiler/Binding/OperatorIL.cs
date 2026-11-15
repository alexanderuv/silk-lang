using System.Reflection.Metadata;

namespace Silk.Compiler.Binding;

/// <summary>
/// The IL a resolved operator emits once its operands are on the stack. The
/// <see cref="OperatorTable"/> chooses it from the operand type, so the emitter
/// only reads it.
/// </summary>
/// <remarks>
/// <c>&amp;&amp;</c>, <c>||</c> and string concatenation are emitted from the shape of
/// their operands rather than from one instruction, so their IL shape is empty.
/// </remarks>
internal sealed record OperatorIL
{
    /// <summary>
    /// Gets the shape of an operator that emits nothing of its own, such as unary <c>+</c>.
    /// </summary>
    public static OperatorIL None { get; } = new();

    /// <summary>
    /// Gets the instruction that computes the result, with the signedness and the
    /// unordered (NaN-safe) form already chosen, or <see langword="null"/> if there is none.
    /// </summary>
    public ILOpCode? OpCode { get; init; }

    /// <summary>
    /// Gets whether the <c>Bool</c> the instruction leaves is then negated, as for
    /// <c>!=</c>, <c>!</c>, and <c>&lt;=</c> emitted as "not greater than".
    /// </summary>
    public bool NegatesResult { get; init; }

    /// <summary>
    /// Gets the conversion that brings the result back to the operand's 8- or
    /// 16-bit type, so it wraps around like that type, or <see langword="null"/>.
    /// </summary>
    public ILOpCode? ResultConversion { get; init; }

    /// <summary>
    /// Gets the name of the static method of the left operand's .NET type that computes
    /// the result in place of an instruction (e.g. <c>op_Equality</c>), or <see langword="null"/>.
    /// It takes the two operands and returns the result.
    /// </summary>
    public string? MethodName { get; init; }

    /// <summary>
    /// Gets the branch that compares the operands and jumps when the result is true,
    /// or <see langword="null"/> if the result must be pushed and tested instead.
    /// </summary>
    public ILOpCode? BranchWhenTrue { get; init; }

    /// <summary>
    /// Gets the branch that compares the operands and jumps when the result is false,
    /// or <see langword="null"/> if the result must be pushed and tested instead.
    /// </summary>
    public ILOpCode? BranchWhenFalse { get; init; }
}
