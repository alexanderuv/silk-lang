using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A static .NET method an operator calls with its operands.
/// </summary>
/// <param name="DeclaringType">The type that declares the method.</param>
/// <param name="Name">The method's metadata name, e.g. <c>op_Equality</c>.</param>
/// <param name="Left">The type of the first parameter.</param>
/// <param name="Right">The type of the second parameter.</param>
/// <param name="Result">The return type.</param>
internal sealed record OperatorMethod(PrimitiveTypeSymbol DeclaringType, string Name, TypeSymbol Left, TypeSymbol Right, TypeSymbol Result);

/// <summary>
/// The IL a resolved operator emits once its operands are on the stack: its constant,
/// method or comparer, instruction, result conversion and negation, in that order, or, as a
/// condition, one of its branches. Only a comparer is also pushed before the operands. The
/// <see cref="OperatorTable"/> chooses it from the operand type, so the emitter only reads it.
/// </summary>
/// <remarks>
/// Unary <c>+</c> emits nothing, <c>&amp;&amp;</c> and <c>||</c> are emitted from the
/// shape of their operands, and the lowerer rewrites string concatenation, so their IL
/// shape is <see cref="None"/>.
/// </remarks>
internal sealed record OperatorIL
{
    /// <summary>
    /// Gets the shape of an operator that emits nothing of its own, such as unary <c>+</c>.
    /// </summary>
    public static OperatorIL None { get; } = new();

    /// <summary>
    /// Gets the constant pushed after the operands and before <see cref="OpCode"/>, such
    /// as the <c>1</c> of the variable's type that <c>++</c> adds, or <see langword="null"/>.
    /// </summary>
    public ConstantValue? Constant { get; init; }

    /// <summary>
    /// Gets the static method that computes the result in place of an instruction
    /// (e.g. <c>String.op_Equality</c>), or <see langword="null"/>.
    /// </summary>
    public OperatorMethod? Method { get; init; }

    /// <summary>
    /// Gets the type <c>T</c> whose <c>EqualityComparer&lt;T&gt;.Default</c> is pushed before the
    /// operands and compares them in place of an instruction, or <see langword="null"/>.
    /// </summary>
    public TypeSymbol? ComparedType { get; init; }

    /// <summary>
    /// Gets the instruction that computes the result, with the signedness and the
    /// unordered (NaN-safe) form already chosen, or <see langword="null"/> if there is none.
    /// </summary>
    public ILOpCode? OpCode { get; init; }

    /// <summary>
    /// Gets the conversion that brings the result back to the operand's 8- or
    /// 16-bit type, so it wraps around like that type, or <see langword="null"/>.
    /// </summary>
    public ILOpCode? ResultConversion { get; init; }

    /// <summary>
    /// Gets whether the <c>Bool</c> the instruction leaves is then negated, as for
    /// <c>!=</c>, <c>!</c>, and <c>&lt;=</c> emitted as "not greater than".
    /// </summary>
    public bool NegatesResult { get; init; }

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
