using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound variable declaration statement.
/// </summary>
internal sealed class BoundVariableDeclaration : BoundStatement
{
    public BoundVariableDeclaration(SyntaxNode syntax, VariableSymbol variable, BoundExpression? initializer)
    {
        Syntax = syntax;
        Variable = variable;
        Initializer = initializer;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitVariableDeclaration(this);

    /// <summary>
    /// Gets the declared variable.
    /// </summary>
    public VariableSymbol Variable { get; }

    /// <summary>
    /// Gets the initializer expression, if any.
    /// </summary>
    public BoundExpression? Initializer { get; }
}
