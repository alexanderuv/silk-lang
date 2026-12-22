using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function with its body and the default values of its parameters.
/// </summary>
/// <param name="symbol">The function symbol.</param>
/// <param name="parameters">The parameters.</param>
/// <param name="body">The body.</param>
/// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
/// <param name="defaultConstants">For each parameter, the constant of its default, or <see langword="null"/>.</param>
/// <exception cref="ArgumentException">
/// <paramref name="defaults"/> and <paramref name="defaultConstants"/> do not fit the parameters (see <see cref="BoundCallable"/>).
/// </exception>
internal sealed class BoundFunction(
    FunctionSymbol symbol,
    IReadOnlyList<ParameterSymbol> parameters,
    BoundBlockStatement body,
    IReadOnlyList<BoundExpression?> defaults,
    IReadOnlyList<ConstantValue?> defaultConstants) : BoundCallable(parameters, defaults, defaultConstants)
{
    /// <summary>
    /// Gets the function symbol.
    /// </summary>
    public FunctionSymbol Symbol { get; } = symbol;

    /// <summary>
    /// Gets the bound body of the function.
    /// </summary>
    public BoundBlockStatement Body { get; } = body;
}
