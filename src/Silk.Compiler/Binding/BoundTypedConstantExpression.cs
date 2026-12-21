using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A default value from metadata that no literal has the type of: a value of an enum, an
/// <c>NInt</c> or an <c>NUInt</c>, or the zero value of any type.
/// </summary>
/// <param name="syntax">The syntax of the call that leaves out the argument.</param>
/// <param name="value">
/// The value, of the underlying type of an enum and of <c>Int</c> or <c>UInt32</c> for an
/// <c>NInt</c> or <c>NUInt</c>, or <see langword="null"/> for the zero value.
/// </param>
/// <param name="type">The type of the expression.</param>
internal sealed class BoundTypedConstantExpression(SyntaxNode syntax, ConstantValue? value, TypeSymbol type) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitTypedConstantExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitTypedConstantExpression(this);

    /// <summary>
    /// Gets the value, or <see langword="null"/> for the zero value of <see cref="Type"/>, which
    /// is <c>null</c> for a reference type.
    /// </summary>
    public ConstantValue? Value { get; } = value;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;
}
