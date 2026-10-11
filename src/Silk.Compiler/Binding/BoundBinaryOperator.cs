using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a resolved binary operator does, which decides how it is emitted. The
/// operand type refines it (e.g. unsigned division emits <c>div.un</c>).
/// </summary>
public enum BoundBinaryOperatorKind
{
    Addition,
    Subtraction,
    Multiplication,
    Division,
    Remainder,
}

/// <summary>
/// A binary operator resolved for specific operand types: one entry of the
/// <see cref="OperatorTable"/>.
/// </summary>
public sealed class BoundBinaryOperator
{
    internal BoundBinaryOperator(
        BinaryOperatorKind syntaxKind,
        BoundBinaryOperatorKind kind,
        TypeSymbol leftType,
        TypeSymbol rightType,
        TypeSymbol resultType)
    {
        SyntaxKind = syntaxKind;
        Kind = kind;
        LeftType = leftType;
        RightType = rightType;
        ResultType = resultType;
    }

    /// <summary>
    /// Gets the operator as written in source.
    /// </summary>
    public BinaryOperatorKind SyntaxKind { get; }

    /// <summary>
    /// Gets what the operator does.
    /// </summary>
    public BoundBinaryOperatorKind Kind { get; }

    /// <summary>
    /// Gets the type the left operand is converted to before the operator applies.
    /// </summary>
    public TypeSymbol LeftType { get; }

    /// <summary>
    /// Gets the type the right operand is converted to before the operator applies.
    /// </summary>
    public TypeSymbol RightType { get; }

    /// <summary>
    /// Gets the type of the result.
    /// </summary>
    public TypeSymbol ResultType { get; }
}
