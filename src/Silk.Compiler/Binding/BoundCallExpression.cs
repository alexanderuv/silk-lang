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
/// when argument <c>i</c> fills parameter <c>i</c> for every <c>i</c>. A map that does
/// is stored as <see langword="null"/>.
/// </param>
/// <remarks>
/// A parameter that no argument fills takes its default. A <c>vararg</c> parameter, which
/// is reported as not yet supported, may be filled by several arguments or by none, so such
/// a call is bound but never emitted.
/// </remarks>
internal sealed class BoundCallExpression(
    SyntaxNode syntax,
    FunctionSymbol function,
    IReadOnlyList<BoundExpression> arguments,
    IReadOnlyList<int>? parameterForArgument = null) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitCallExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitCallExpression(this);

    /// <summary>
    /// Gets the function being called.
    /// </summary>
    public FunctionSymbol Function { get; } = function;

    /// <summary>
    /// Gets the bound arguments, in source order, which is the order they are evaluated
    /// in. They fill the parameters <see cref="ParameterForArgument"/> maps them to, or
    /// the leading parameters when it is <see langword="null"/>; each remaining
    /// parameter takes its default.
    /// </summary>
    public IReadOnlyList<BoundExpression> Arguments { get; } = arguments;

    /// <summary>
    /// Gets, for each argument, the index of the parameter it fills, or
    /// <see langword="null"/> when argument <c>i</c> fills parameter <c>i</c> for every <c>i</c>.
    /// </summary>
    public IReadOnlyList<int>? ParameterForArgument { get; } =
        FillsLeadingParameters(parameterForArgument) ? null : parameterForArgument;

    /// <summary>
    /// Gets whether each argument fills a later parameter than the argument before it,
    /// so evaluating the arguments in source order passes them in parameter order, with
    /// the zero values of skipped parameters passed between them. The lowerer rewrites
    /// every call that is not into one that is.
    /// </summary>
    public bool IsInParameterOrder { get; } = IsIncreasing(parameterForArgument);

    /// <summary>
    /// Gets whether the call leaves parameters to their defaults, and so goes through
    /// the function's <c>$default</c> stub.
    /// </summary>
    public bool UsesDefaults => Arguments.Count < Function.Parameters.Count;

    /// <inheritdoc/>
    public override TypeSymbol Type => Function.ReturnType;

    private static bool FillsLeadingParameters(IReadOnlyList<int>? parameterForArgument)
    {
        if (parameterForArgument is null)
            return true;

        for (var i = 0; i < parameterForArgument.Count; i++)
        {
            if (parameterForArgument[i] != i)
                return false;
        }

        return true;
    }

    private static bool IsIncreasing(IReadOnlyList<int>? parameterForArgument)
    {
        if (parameterForArgument is null)
            return true;

        for (var i = 1; i < parameterForArgument.Count; i++)
        {
            if (parameterForArgument[i] <= parameterForArgument[i - 1])
                return false;
        }

        return true;
    }
}
