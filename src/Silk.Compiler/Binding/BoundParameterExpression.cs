using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a reference to a function parameter. Emitted as <c>ldarg</c>
/// using the parameter's ordinal (all Silk functions are static, so there is
/// no implicit <c>this</c> argument).
/// </summary>
internal sealed class BoundParameterExpression(SyntaxNode syntax, ParameterSymbol parameter) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitParameterExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitParameterExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitParameterExpression(this);

    /// <summary>
    /// Gets the parameter being referenced.
    /// </summary>
    public ParameterSymbol Parameter { get; } = parameter;

    /// <inheritdoc/>
    public override TypeSymbol Type => Parameter.Type;
}
