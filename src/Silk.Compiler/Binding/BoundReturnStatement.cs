using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound return statement.
/// </summary>
public sealed class BoundReturnStatement : BoundStatement
{
    public BoundReturnStatement(SyntaxNode syntax, BoundExpression? expression)
    {
        Syntax = syntax;
        Expression = expression;
    }

    public override SyntaxNode? Syntax { get; }

    /// <summary>
    /// Gets the return expression, or null for Unit return.
    /// </summary>
    public BoundExpression? Expression { get; }
}
