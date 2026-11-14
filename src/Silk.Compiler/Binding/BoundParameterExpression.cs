using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a reference to a function parameter. Emitted as <c>ldarg</c>
/// using the parameter's ordinal (all Silk functions are static, so there is
/// no implicit <c>this</c> argument).
/// </summary>
internal sealed class BoundParameterExpression : BoundExpression
{
    public BoundParameterExpression(SyntaxNode syntax, ParameterSymbol parameter)
    {
        Syntax = syntax;
        Parameter = parameter;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitParameterExpression(this);

    /// <summary>
    /// Gets the parameter being referenced.
    /// </summary>
    public ParameterSymbol Parameter { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type => Parameter.Type;
}
