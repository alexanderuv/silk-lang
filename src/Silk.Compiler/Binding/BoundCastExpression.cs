using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The object <see cref="Operand"/> refers to as one of <see cref="Type"/>: the same object, or, for a
/// value type, the value in the box. It is an <c>as</c> or <c>as?</c> of the program, or one that
/// the lowerer makes after a <see cref="BoundTypeTestExpression"/>, of an object that is known to be of
/// the type. The lowerer also makes one of a variable of a nullable value type <c>T?</c> that holds a
/// <c>T</c>, to get that. The binder makes one of a value that tests have proved to be of the type
/// (rule 7.12), and one of the object that such a value is in, for a member that runs on it (rule 7.12.2).
/// An implicit conversion is a <see cref="BoundConversionExpression"/>.
/// </summary>
internal sealed class BoundCastExpression : BoundExpression, ILoweredNode
{
    /// <summary>
    /// Creates the cast of <paramref name="operand"/> to <paramref name="type"/>.
    /// </summary>
    /// <param name="syntax">The syntax of the expression that needs the cast.</param>
    /// <param name="operand">The object, of a reference type, or a variable of the type <c>T</c> or <c>T?</c> for a value type <c>T</c>.</param>
    /// <param name="type">The type of the result.</param>
    /// <param name="kind">What the cast does with null and an object of another type.</param>
    /// <exception cref="ArgumentException"><paramref name="operand"/> is of another value type.</exception>
    public BoundCastExpression(SyntaxNode syntax, BoundExpression operand, TypeSymbol type, CastKind kind = CastKind.Known)
    {
        if (operand.Type.IsValueType && operand.Type.NonNullable != type)
            throw new ArgumentException($"A value of type '{operand.Type.Name}' is not an object.", nameof(operand));

        Syntax = syntax;
        Operand = operand;
        Type = type;
        Kind = kind;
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
    /// Gets the other types that a value has which tests have proved to be of <see cref="Type"/> (rule 7.12.2), without their
    /// <c>?</c>, in the order in which they count: those that a test names, the last one first, then the declared one, and then
    /// those that only an <c>as</c> proves.
    /// </summary>
    public ImmutableArray<TypeSymbol> OtherTypes { get; init; } = [];

    /// <summary>
    /// Gets whether <see cref="Type"/> has no <c>?</c> only because one of the <see cref="SmartCasts.UnknownTests"/> may have tested the value.
    /// </summary>
    public bool IsAssumedPresent { get; init; }

    /// <summary>
    /// Gets what the cast does with null and with an object that is not one of <see cref="Type"/>.
    /// </summary>
    public CastKind Kind { get; }

    /// <inheritdoc/>
    public override bool IsPlace => Kind == CastKind.InPlace;

    /// <inheritdoc/>
    public override bool IsMutablePlace => IsPlace;

    /// <summary>
    /// Gets whether the object must be tested before the value is taken out of its box, because .NET takes a boxed enum
    /// for a value of its underlying integer type, and the reverse. The IL of the test branches.
    /// </summary>
    public bool NeedsTypeTest
        => Kind == CastKind.Checked
            && Type.NonNullable is var type
            && (type.IsInteger || type == TypeSymbol.NInt || type == TypeSymbol.NUInt || type is MetadataTypeSymbol { Kind: MetadataTypeKind.Enum });
}
