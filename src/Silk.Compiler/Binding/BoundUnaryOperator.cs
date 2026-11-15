using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a resolved unary operator does. How it is emitted for its operand type is
/// its <see cref="BoundUnaryOperator.IL"/>.
/// </summary>
internal enum BoundUnaryOperatorKind
{
    /// <summary>Unary <c>+</c>: the value itself.</summary>
    Identity,

    /// <summary>Unary <c>-</c>.</summary>
    Negation,

    /// <summary>Logical <c>!</c>.</summary>
    LogicalNegation,

    /// <summary><c>++</c> on a variable (see <see cref="BoundIncrementExpression"/>).</summary>
    Increment,

    /// <summary><c>--</c> on a variable (see <see cref="BoundIncrementExpression"/>).</summary>
    Decrement,
}

/// <summary>
/// A unary operator resolved for a specific operand type: one entry of the
/// <see cref="OperatorTable"/>.
/// </summary>
internal sealed class BoundUnaryOperator(
    UnaryOperatorKind syntaxKind,
    BoundUnaryOperatorKind kind,
    TypeSymbol operandType,
    TypeSymbol resultType,
    OperatorIL il)
{
    /// <summary>
    /// Gets the operator as written in source.
    /// </summary>
    public UnaryOperatorKind SyntaxKind { get; } = syntaxKind;

    /// <summary>
    /// Gets what the operator does.
    /// </summary>
    public BoundUnaryOperatorKind Kind { get; } = kind;

    /// <summary>
    /// Gets the type the operand is converted to before the operator applies.
    /// </summary>
    public TypeSymbol OperandType { get; } = operandType;

    /// <summary>
    /// Gets the type of the result.
    /// </summary>
    public TypeSymbol ResultType { get; } = resultType;

    /// <summary>
    /// Gets the IL the operator emits once its operands are on the stack.
    /// </summary>
    public OperatorIL IL { get; } = il;
}
