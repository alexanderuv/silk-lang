using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The struct that a method is called on: <c>self</c>, or what an unqualified member belongs to.
/// The method receives its address, so a member is used on the struct itself, and any other use
/// copies it.
/// </summary>
/// <param name="syntax">The <c>self</c>, or the name of the member.</param>
/// <param name="type">The struct whose method the code is in.</param>
/// <param name="isMutable">Whether the code may change it: the body of a <c>mutating</c> method.</param>
internal sealed class BoundSelfExpression(SyntaxNode syntax, StructSymbol type, bool isMutable) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitSelfExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitSelfExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;

    /// <inheritdoc/>
    public override bool IsPlace => true;

    /// <inheritdoc/>
    public override bool IsMutablePlace { get; } = isMutable;
}
