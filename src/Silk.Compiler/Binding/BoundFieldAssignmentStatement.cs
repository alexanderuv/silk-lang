using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Stores a value in a field. An assignment of a property is a call of its setter, or, in the body
/// of the struct that declares it, one of its backing field (rule 4.4.2.2).
/// </summary>
/// <param name="syntax">The syntax of the assignment.</param>
/// <param name="field">The field.</param>
/// <param name="receiver">
/// The object whose field is assigned, or the struct, which is a mutable place
/// (<see cref="BoundExpression.IsMutablePlace"/>), or <see langword="null"/> for a static field.
/// </param>
/// <param name="value">The value being stored, already of the field's type.</param>
internal sealed class BoundFieldAssignmentStatement(
    SyntaxNode syntax,
    IFieldSymbol field,
    BoundExpression? receiver,
    BoundExpression value) : BoundStatement, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitFieldAssignmentStatement(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitFieldAssignmentStatement(this);

    /// <summary>
    /// Gets the field being assigned.
    /// </summary>
    public IFieldSymbol Field { get; } = field;

    /// <summary>
    /// Gets the object or struct whose field is assigned, which is evaluated before the value,
    /// or <see langword="null"/> for a static field.
    /// </summary>
    public BoundExpression? Receiver { get; } = receiver;

    /// <summary>
    /// Gets the value being stored, already of the field's type.
    /// </summary>
    public BoundExpression Value { get; } = value;
}
