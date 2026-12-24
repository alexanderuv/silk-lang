using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The object or struct that a method is called on: <c>self</c>, or what an unqualified member
/// belongs to. The method of a struct receives its address, so a member is used on the struct
/// itself, and any other use copies it.
/// </summary>
/// <param name="syntax">The <c>self</c>, or the name of the member.</param>
/// <param name="type">The type whose member the code is in.</param>
/// <param name="isMutable">Whether it is a struct that the code may change: in the body of a <c>mutating</c> member or in code that creates it.</param>
internal sealed class BoundSelfExpression(SyntaxNode syntax, DeclaredTypeSymbol type, bool isMutable) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitSelfExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitSelfExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;

    /// <summary>
    /// Gets whether this is a place: a struct is in one, and an object is only a reference, which nothing assigns.
    /// </summary>
    public override bool IsPlace => Type.IsValueType;

    /// <inheritdoc/>
    public override bool IsMutablePlace { get; } = isMutable;

    /// <summary>
    /// Gets the base class whose member is used if this is written <c>super</c>, and <see langword="null"/> for
    /// <c>self</c>. A call on <c>super</c> runs the method that it names and no override of it (rule 5.5.9).
    /// </summary>
    public TypeSymbol? SuperType { get; init; }

    /// <summary>
    /// Gets whether this is only compared with another reference, in code that the program does not
    /// write (see <see cref="PropertyCopies"/>). It is then no use of the object, whose properties
    /// need not all be assigned.
    /// </summary>
    public bool IsOnlyCompared { get; init; }
}
