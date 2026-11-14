using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function with its body.
/// </summary>
internal sealed class BoundFunction
{
    public BoundFunction(FunctionSymbol symbol, IReadOnlyList<ParameterSymbol> parameters, BoundBlockStatement body)
    {
        Symbol = symbol;
        Parameters = parameters;
        Body = body;
    }

    /// <summary>
    /// Gets the function symbol.
    /// </summary>
    public FunctionSymbol Symbol { get; }

    /// <summary>
    /// Gets the parameters.
    /// </summary>
    public IReadOnlyList<ParameterSymbol> Parameters { get; }

    /// <summary>
    /// Gets the bound body of the function.
    /// </summary>
    public BoundBlockStatement Body { get; }
}
