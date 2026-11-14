using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function call expression.
/// </summary>
/// <param name="syntax">The call's syntax.</param>
/// <param name="function">The function being called.</param>
/// <param name="arguments">The bound arguments, in source order.</param>
/// <param name="parameterForArgument">
/// For each argument, the index of the parameter it fills, or <see langword="null"/>
/// when argument <c>i</c> fills parameter <c>i</c> for every <c>i</c>.
/// </param>
internal sealed class BoundCallExpression(
    SyntaxNode syntax,
    FunctionSymbol function,
    IReadOnlyList<BoundExpression> arguments,
    IReadOnlyList<int>? parameterForArgument = null) : BoundExpression
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitCallExpression(this);

    /// <summary>
    /// Gets the function being called.
    /// </summary>
    public FunctionSymbol Function { get; } = function;

    /// <summary>
    /// Gets the bound arguments, in source order, which is the order they are evaluated
    /// in. They fill the leading parameters, as <see cref="ParameterForArgument"/> maps
    /// them; each remaining parameter takes its default.
    /// </summary>
    public IReadOnlyList<BoundExpression> Arguments { get; } = arguments;

    /// <summary>
    /// Gets, for each argument, the index of the parameter it fills, or
    /// <see langword="null"/> when the arguments are in parameter order.
    /// </summary>
    public IReadOnlyList<int>? ParameterForArgument { get; } = parameterForArgument;

    /// <summary>
    /// Gets whether argument <c>i</c> fills parameter <c>i</c> for every <c>i</c>, so
    /// evaluating the arguments in source order passes them in parameter order. The
    /// lowerer rewrites every call that is not into one that is.
    /// </summary>
    public bool IsInParameterOrder => ParameterForArgument is null;

    /// <summary>
    /// Gets whether the call leaves parameters to their defaults, and so goes through
    /// the function's <c>$default</c> stub.
    /// </summary>
    public bool UsesDefaults => Arguments.Count < Function.Parameters.Count;

    /// <inheritdoc/>
    public override TypeSymbol Type => Function.ReturnType;
}
