using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The object <see cref="Operand"/> refers to as one of <see cref="Type"/>: the same object, or, for a
/// value type, the value in the box. It is an <c>as</c> of the program, which is checked, or one that
/// the lowerer makes after a <see cref="BoundTypeTestExpression"/>, of an object that is known to be of
/// the type. The lowerer also makes one of a variable of a nullable value type <c>T?</c> that holds a
/// <c>T</c>, to get that. An implicit conversion is a <see cref="BoundConversionExpression"/>.
/// </summary>
internal sealed class BoundCastExpression : BoundExpression, ILoweredNode
{
    /// <summary>
    /// Creates the cast of <paramref name="operand"/> to <paramref name="type"/>.
    /// </summary>
    /// <param name="syntax">The syntax of the expression that needs the cast.</param>
    /// <param name="operand">The object, of a reference type, or a variable of the type <c>T?</c> for a value type <c>T</c>.</param>
    /// <param name="type">The type of the result.</param>
    /// <param name="isChecked">Whether the cast fails for null and for an object of another type (see <see cref="IsChecked"/>).</param>
    /// <exception cref="ArgumentException"><paramref name="operand"/> is of another value type.</exception>
    public BoundCastExpression(SyntaxNode syntax, BoundExpression operand, TypeSymbol type, bool isChecked = false)
    {
        if (operand.Type.IsValueType && operand.Type != new NullableTypeSymbol(type))
            throw new ArgumentException($"A value of type '{operand.Type.Name}' is not an object.", nameof(operand));

        Syntax = syntax;
        Operand = operand;
        Type = type;
        IsChecked = isChecked;
    }

    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitCastExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitCastExpression(this);

    /// <summary>
    /// Gets the reference to cast, or the nullable value.
    /// </summary>
    public BoundExpression Operand { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type { get; }

    /// <summary>
    /// Gets whether the cast throws <c>System.NullReferenceException</c> for null and
    /// <c>System.InvalidCastException</c> for an object that is not one of <see cref="Type"/> (rule 3.15.1).
    /// </summary>
    public bool IsChecked { get; }

    /// <summary>
    /// Gets whether the object must be tested before the value is taken out of its box, because .NET takes a boxed enum
    /// for a value of its underlying integer type, and the reverse. The IL of the test branches.
    /// </summary>
    public bool NeedsTypeTest
        => IsChecked && (Type.IsInteger || Type == TypeSymbol.NInt || Type == TypeSymbol.NUInt || Type is MetadataTypeSymbol { Kind: MetadataTypeKind.Enum });
}
