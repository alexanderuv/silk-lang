using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Replaces the whole struct that a <c>mutating</c> member is called on, <c>let</c> properties
/// included (rule 4.4.4).
/// </summary>
/// <param name="syntax">The syntax of the assignment.</param>
/// <param name="type">The struct whose member the code is in.</param>
/// <param name="value">The value being stored, already of the struct's type.</param>
internal sealed class BoundSelfAssignmentStatement(SyntaxNode syntax, StructSymbol type, BoundExpression value) : BoundStatement, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitSelfAssignmentStatement(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitSelfAssignmentStatement(this);

    /// <summary>
    /// Gets the struct that <c>self</c> is.
    /// </summary>
    public StructSymbol Type { get; } = type;

    /// <summary>
    /// Gets the value being stored, already of the struct's type.
    /// </summary>
    public BoundExpression Value { get; } = value;
}
