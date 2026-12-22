using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The primary constructor of a class or struct with the default values of its parameters. It has no body:
/// all it does is give each property the value of its parameter.
/// </summary>
/// <param name="symbol">The constructor.</param>
/// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
/// <param name="defaultConstants">For each parameter, the constant of its default, or <see langword="null"/>.</param>
/// <exception cref="ArgumentException">
/// <paramref name="defaults"/> and <paramref name="defaultConstants"/> do not fit the parameters (see <see cref="BoundCallable"/>).
/// </exception>
internal sealed class BoundConstructor(
    ConstructorSymbol symbol, IReadOnlyList<BoundExpression?> defaults, IReadOnlyList<ConstantValue?> defaultConstants)
    : BoundCallable(symbol.Parameters, defaults, defaultConstants)
{
    /// <summary>
    /// Gets the constructor.
    /// </summary>
    public ConstructorSymbol Symbol { get; } = symbol;
}
