using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Whether the object <see cref="Operand"/> refers to is one of <see cref="TestedType"/>, boxed if
/// that is a value type. Null is of no type, so a test for <c>Any</c> is one for null, but it passes a test for a nullable
/// type, which the lowerer replaces (rule 3.15.1). It is an <c>is</c>
/// of the program, or one that the lowerer makes to find the text form of an object, to compare a reference with
/// <c>null</c>, or to find out whether a variable of a nullable value type <c>T?</c> holds a <c>T</c>.
/// </summary>
internal sealed class BoundTypeTestExpression : BoundExpression, ILoweredNode
{
    /// <summary>
    /// Creates the test of <paramref name="operand"/> for <paramref name="testedType"/>.
    /// </summary>
    /// <param name="syntax">The syntax of the expression that needs the test.</param>
    /// <param name="operand">The object, of a reference type, or a variable of the type <c>T?</c> for a value type <c>T</c>.</param>
    /// <param name="testedType">The type to test for.</param>
    /// <exception cref="ArgumentException"><paramref name="operand"/> is of another value type.</exception>
    public BoundTypeTestExpression(SyntaxNode syntax, BoundExpression operand, TypeSymbol testedType)
    {
        if (operand.Type.IsValueType && !(operand.Type is NullableTypeSymbol { UnderlyingType: var underlying } && underlying == testedType))
            throw new ArgumentException($"A value of type '{operand.Type.Name}' is not an object.", nameof(operand));

        Syntax = syntax;
        Operand = operand;
        TestedType = testedType;
    }

    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitTypeTestExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitTypeTestExpression(this);

    /// <summary>
    /// Gets the reference or the nullable value to test.
    /// </summary>
    public BoundExpression Operand { get; }

    /// <summary>
    /// Gets the type to test for.
    /// </summary>
    public TypeSymbol TestedType { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.Bool;
}
