using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Stores a value in a <c>var</c> local. Assignments are statements, not expressions.
/// Compound assignments (<c>x += e</c>) are bound as <c>x = x + e</c>.
/// </summary>
internal sealed class BoundAssignmentStatement(
    SyntaxNode syntax,
    VariableSymbol variable,
    BoundExpression value) : BoundStatement, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitAssignmentStatement(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitAssignmentStatement(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitAssignmentStatement(this);

    /// <summary>
    /// Gets the variable being assigned to.
    /// </summary>
    public VariableSymbol Variable { get; } = variable;

    /// <summary>
    /// Gets the value being stored, already of the variable's type.
    /// </summary>
    public BoundExpression Value { get; } = value;
}
