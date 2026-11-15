using System.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound literal expression, whose type is that of its <see cref="Value"/>.
/// </summary>
internal sealed class BoundLiteralExpression(
    SyntaxNode syntax,
    ConstantValue value,
    bool adaptsToTargetType = false) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitLiteralExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitLiteralExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitLiteralExpression(this);

    /// <summary>
    /// Gets the literal value.
    /// </summary>
    public ConstantValue Value { get; } = value;

    /// <inheritdoc/>
    public override TypeSymbol Type => TypeSymbol.FromSpecialType(Value.Type);

    /// <inheritdoc/>
    public override ConstantValue ConstantValue => Value;

    /// <summary>
    /// Gets whether this is an integer literal without a suffix (possibly negated),
    /// whose type adapts to the integer type expected by its context when the value
    /// fits, e.g. <c>let b: Byte = 255</c>.
    /// </summary>
    public bool AdaptsToTargetType { get; } = adaptsToTargetType;

    /// <summary>
    /// Retypes this adaptable integer literal as <paramref name="type"/>, whose range
    /// the caller has checked.
    /// </summary>
    public BoundLiteralExpression AdaptTo(TypeSymbol type)
    {
        var primitive = type as PrimitiveTypeSymbol
            ?? throw new UnreachableException($"A literal cannot adapt to '{type.Name}'.");
        return new BoundLiteralExpression(Syntax, Value.ConvertTo(primitive.SpecialType));
    }
}
