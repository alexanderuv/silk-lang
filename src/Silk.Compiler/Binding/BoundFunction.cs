using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function with its body.
/// </summary>
internal sealed class BoundFunction(
    FunctionSymbol symbol,
    IReadOnlyList<ParameterSymbol> parameters,
    BoundBlockStatement body)
{
    /// <summary>
    /// Gets the function symbol.
    /// </summary>
    public FunctionSymbol Symbol { get; } = symbol;

    /// <summary>
    /// Gets the parameters.
    /// </summary>
    public IReadOnlyList<ParameterSymbol> Parameters { get; } = parameters;

    /// <summary>
    /// Gets the bound body of the function.
    /// </summary>
    public BoundBlockStatement Body { get; } = body;
}
