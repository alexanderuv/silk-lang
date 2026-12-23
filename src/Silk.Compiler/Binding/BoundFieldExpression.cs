using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Reads a field, or a .NET constant. A constant is not a literal: its <see cref="BoundExpression.ConstantValue"/>
/// is <see langword="null"/>, so it keeps its type and is known only where it is emitted (rule 10.5.1).
/// </summary>
/// <param name="syntax">The syntax of the read.</param>
/// <param name="field">The field.</param>
/// <param name="receiver">The value whose field is read, or <see langword="null"/> for a static field.</param>
internal sealed class BoundFieldExpression(SyntaxNode syntax, IFieldSymbol field, BoundExpression? receiver) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitFieldExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitFieldExpression(this);

    /// <summary>
    /// Gets the field being read.
    /// </summary>
    public IFieldSymbol Field { get; } = field;

    /// <summary>
    /// Gets the value whose field is read, or <see langword="null"/> for a static field.
    /// </summary>
    public BoundExpression? Receiver { get; } = receiver;

    /// <inheritdoc/>
    public override TypeSymbol Type => Field.Type;

    /// <summary>
    /// Gets whether this is a place: the field is in an object, in a struct that is a place, or
    /// static. The address of a read-only .NET field may not be taken, and a <c>volatile</c> one must
    /// be read as such, so neither is. The backing field of a <c>let</c> in an object or a struct is a
    /// place, where nothing changes, but that of one at the top level is not: IL verification allows the
    /// address of a read-only static field only in the static constructor.
    /// </summary>
    public override bool IsPlace
        => Field is { IsConstant: false, IsVolatile: false } and (BackingFieldSymbol { IsStatic: false } or { IsReadOnly: false })
            && (Receiver is null || !Receiver.Type.IsValueType || Receiver.IsPlace);

    /// <inheritdoc/>
    public override bool IsMutablePlace => IsPlace && !Field.IsReadOnly && (Receiver is null || !Receiver.Type.IsValueType || Receiver.IsMutablePlace);
}
