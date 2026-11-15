using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound variable declaration statement.
/// </summary>
internal sealed class BoundVariableDeclaration(
    SyntaxNode syntax,
    VariableSymbol variable,
    BoundExpression? initializer) : BoundStatement, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitVariableDeclaration(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitVariableDeclaration(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitVariableDeclaration(this);

    /// <summary>
    /// Gets the declared variable.
    /// </summary>
    public VariableSymbol Variable { get; } = variable;

    /// <summary>
    /// Gets the initializer expression, if any.
    /// </summary>
    public BoundExpression? Initializer { get; } = initializer;
}
