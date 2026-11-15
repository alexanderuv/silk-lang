using System.Diagnostics;
using System.Globalization;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound literal expression. <see cref="Value"/> has the CLR type of <see cref="Type"/>.
/// </summary>
internal sealed class BoundLiteralExpression(
    SyntaxNode syntax,
    object value,
    TypeSymbol type,
    bool adaptsToTargetType = false) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitLiteralExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitLiteralExpression(this);

    /// <summary>
    /// Gets the literal value.
    /// </summary>
    public object Value { get; } = value;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;

    /// <inheritdoc/>
    public override object? ConstantValue => Value;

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
        var clrType = type.ClrType ?? throw new UnreachableException($"'{type.Name}' has no CLR type.");
        var value = Convert.ChangeType(Convert.ToInt64(Value), clrType, CultureInfo.InvariantCulture);
        return new BoundLiteralExpression(Syntax, value, type);
    }
}
