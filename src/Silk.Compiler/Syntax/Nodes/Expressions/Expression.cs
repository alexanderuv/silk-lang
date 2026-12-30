using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Base class for all expression nodes.
/// </summary>
internal abstract class Expression : SyntaxNode
{
    /// <summary>
    /// Gets the expression in the parentheses around it, which mean nothing themselves.
    /// </summary>
    public Expression WithoutParentheses()
    {
        var syntax = this;
        while (syntax is ParenthesizedExpression parenthesized)
            syntax = parenthesized.Expression;
        return syntax;
    }
}
