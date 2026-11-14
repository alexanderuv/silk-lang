using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a resolved unary operator does, which decides how it is emitted.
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
internal sealed class BoundUnaryOperator
{
    internal BoundUnaryOperator(UnaryOperatorKind syntaxKind, BoundUnaryOperatorKind kind, TypeSymbol operandType, TypeSymbol resultType)
    {
        SyntaxKind = syntaxKind;
        Kind = kind;
        OperandType = operandType;
        ResultType = resultType;
    }

    /// <summary>
    /// Gets the operator as written in source.
    /// </summary>
    public UnaryOperatorKind SyntaxKind { get; }

    /// <summary>
    /// Gets what the operator does.
    /// </summary>
    public BoundUnaryOperatorKind Kind { get; }

    /// <summary>
    /// Gets the type the operand is converted to before the operator applies.
    /// </summary>
    public TypeSymbol OperandType { get; }

    /// <summary>
    /// Gets the type of the result.
    /// </summary>
    public TypeSymbol ResultType { get; }
}
