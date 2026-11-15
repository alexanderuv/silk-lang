using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function with its body and the default values of its parameters.
/// </summary>
internal sealed class BoundFunction
{
    /// <summary>
    /// Creates a bound function.
    /// </summary>
    /// <param name="symbol">The function symbol.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="body">The body.</param>
    /// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
    /// <param name="defaultConstants">
    /// For each parameter, the constant of its default as the binder bound it, or
    /// <see langword="null"/>. The lowerer passes on the bound function's, so lowering
    /// a default never makes it a constant.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="defaults"/> or <paramref name="defaultConstants"/> does not have
    /// one entry per parameter, or a parameter has a default constant but no default.
    /// </exception>
    public BoundFunction(
        FunctionSymbol symbol,
        IReadOnlyList<ParameterSymbol> parameters,
        BoundBlockStatement body,
        IReadOnlyList<BoundExpression?> defaults,
        IReadOnlyList<ConstantValue?> defaultConstants)
    {
        if (defaults.Count != parameters.Count)
            throw new ArgumentException("A function has one default entry per parameter.", nameof(defaults));
        if (defaultConstants.Count != parameters.Count)
            throw new ArgumentException("A function has one default constant entry per parameter.", nameof(defaultConstants));
        for (var i = 0; i < parameters.Count; i++)
        {
            if (defaultConstants[i] is not null && defaults[i] is null)
                throw new ArgumentException($"Parameter {i} has a default constant but no default.", nameof(defaultConstants));
        }

        Symbol = symbol;
        Parameters = parameters;
        Body = body;
        Defaults = defaults;
        DefaultConstants = defaultConstants;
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

    /// <summary>
    /// Gets, for each parameter, its default value converted to the parameter type, or
    /// <see langword="null"/> when it has none.
    /// </summary>
    public IReadOnlyList<BoundExpression?> Defaults { get; }

    /// <summary>
    /// Gets, for each parameter, the compile-time constant of its default as the source
    /// wrote it (a literal, possibly converted to the parameter type), or
    /// <see langword="null"/> when it has no default or the default is not a constant.
    /// Only these defaults are visible to C#.
    /// </summary>
    public IReadOnlyList<ConstantValue?> DefaultConstants { get; }
}
