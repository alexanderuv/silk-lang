using System.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function with its body and the default values of its parameters.
/// </summary>
/// <param name="symbol">The function symbol.</param>
/// <param name="parameters">The parameters.</param>
/// <param name="body">The body, or <see langword="null"/> for an <c>abstract</c> method.</param>
/// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
/// <param name="defaultConstants">For each parameter, the constant of its default, or <see langword="null"/>.</param>
/// <exception cref="ArgumentException">
/// <paramref name="defaults"/> and <paramref name="defaultConstants"/> do not fit the parameters (see <see cref="BoundCallable"/>).
/// </exception>
internal sealed class BoundFunction(
    FunctionSymbol symbol,
    IReadOnlyList<ParameterSymbol> parameters,
    BoundBlockStatement? body,
    IReadOnlyList<BoundExpression?> defaults,
    IReadOnlyList<ConstantValue?> defaultConstants) : BoundCallable(parameters, defaults, defaultConstants)
{
    /// <summary>
    /// Gets the function symbol.
    /// </summary>
    public FunctionSymbol Symbol { get; } = symbol;

    /// <summary>
    /// Gets whether the function has a body: every one but an <c>abstract</c> method does.
    /// </summary>
    public bool HasBody => body is not null;

    /// <summary>
    /// Gets the bound body of the function, which <see cref="HasBody"/> says that it has.
    /// </summary>
    public BoundBlockStatement Body => body ?? throw new UnreachableException($"The abstract method '{Symbol.Name}' has no body.");
}
