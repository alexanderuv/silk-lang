using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Stores a value in a <c>var</c> local. Assignments are statements, not expressions.
/// Compound assignments (<c>x += e</c>) are bound as <c>x = x + e</c>.
/// </summary>
internal sealed class BoundAssignmentStatement : BoundStatement
{
    public BoundAssignmentStatement(SyntaxNode syntax, VariableSymbol variable, BoundExpression value)
    {
        Syntax = syntax;
        Variable = variable;
        Value = value;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitAssignmentStatement(this);

    /// <summary>
    /// Gets the variable being assigned to.
    /// </summary>
    public VariableSymbol Variable { get; }

    /// <summary>
    /// Gets the value being stored, already of the variable's type.
    /// </summary>
    public BoundExpression Value { get; }
}
