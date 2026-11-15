using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function with its body and the default values of its parameters.
/// </summary>
/// <param name="symbol">The function symbol.</param>
/// <param name="parameters">The parameters.</param>
/// <param name="body">The body.</param>
/// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
/// <param name="defaultConstants">
/// For each parameter, the constant of its default as the binder bound it, or
/// <see langword="null"/> to take the constants of <paramref name="defaults"/>. The
/// lowerer passes the bound function's, so that lowering a default never makes it a
/// constant.
/// </param>
internal sealed class BoundFunction(
    FunctionSymbol symbol,
    IReadOnlyList<ParameterSymbol> parameters,
    BoundBlockStatement body,
    IReadOnlyList<BoundExpression?> defaults,
    IReadOnlyList<object?>? defaultConstants = null)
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

    /// <summary>
    /// Gets, for each parameter, its default value converted to the parameter type, or
    /// <see langword="null"/> when it has none.
    /// </summary>
    public IReadOnlyList<BoundExpression?> Defaults { get; } = defaults;

    /// <summary>
    /// Gets, for each parameter, the compile-time constant of its default as the source
    /// wrote it (a literal, possibly converted to the parameter type), or
    /// <see langword="null"/> when it has no default or the default is not a constant.
    /// Only these defaults are visible to C#.
    /// </summary>
    public IReadOnlyList<object?> DefaultConstants { get; } =
        defaultConstants ?? [.. defaults.Select(static value => value?.ConstantValue)];
}
