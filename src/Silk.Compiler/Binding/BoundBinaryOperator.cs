using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a resolved binary operator does. How it is emitted for its operand type
/// (e.g. unsigned division as <c>div.un</c>) is its <see cref="BoundBinaryOperator.IL"/>.
/// </summary>
internal enum BoundBinaryOperatorKind
{
    Addition,
    Subtraction,
    Multiplication,
    Division,
    Remainder,

    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,

    /// <summary>Equality of primitive values and of the values of an enum (<c>ceq</c>).</summary>
    Equal,

    /// <summary>Inequality of primitive values and of the values of an enum.</summary>
    NotEqual,

    /// <summary>Structural string equality (<c>String.op_Equality</c>), not reference equality.</summary>
    StringEqual,

    /// <summary>Structural string inequality (<c>String.op_Inequality</c>).</summary>
    StringNotEqual,

    /// <summary>Equality of .NET values, structs and class objects, by the <c>Equals</c> of their type (rule 5.5.4).</summary>
    ObjectEqual,

    /// <summary>Inequality of .NET values, structs and class objects, by the <c>Equals</c> of their type.</summary>
    ObjectNotEqual,

    /// <summary>Whether two references are to the same object (rule 5.5.6).</summary>
    ReferenceEqual,

    /// <summary>Whether two references are to different objects.</summary>
    ReferenceNotEqual,

    /// <summary>
    /// <c>String + value</c>: the right operand, of any type, is converted with its
    /// value-to-string conversion and appended. The lowerer rewrites it into a
    /// <see cref="BoundConcatenationExpression"/>, or, when at most one part remains,
    /// into that part's text or the empty string.
    /// </summary>
    StringConcatenation,

    /// <summary>Short-circuiting <c>&amp;&amp;</c>: the right operand is evaluated only if the left is true.</summary>
    LogicalAnd,

    /// <summary>Short-circuiting <c>||</c>: the right operand is evaluated only if the left is false.</summary>
    LogicalOr,
}

/// <summary>
/// A binary operator resolved for specific operand types by the
/// <see cref="OperatorTable"/>.
/// </summary>
internal sealed class BoundBinaryOperator(
    BinaryOperatorKind syntaxKind,
    BoundBinaryOperatorKind kind,
    TypeSymbol leftType,
    TypeSymbol rightType,
    TypeSymbol resultType,
    OperatorIL il)
{
    /// <summary>
    /// Gets the operator as written in source.
    /// </summary>
    public BinaryOperatorKind SyntaxKind { get; } = syntaxKind;

    /// <summary>
    /// Gets what the operator does.
    /// </summary>
    public BoundBinaryOperatorKind Kind { get; } = kind;

    /// <summary>
    /// Gets the type the left operand is converted to before the operator applies.
    /// </summary>
    public TypeSymbol LeftType { get; } = leftType;

    /// <summary>
    /// Gets the type the right operand is converted to before the operator applies.
    /// </summary>
    public TypeSymbol RightType { get; } = rightType;

    /// <summary>
    /// Gets the type of the result.
    /// </summary>
    public TypeSymbol ResultType { get; } = resultType;

    /// <summary>
    /// Gets the IL the operator emits once its operands are on the stack.
    /// </summary>
    public OperatorIL IL { get; } = il;
}
