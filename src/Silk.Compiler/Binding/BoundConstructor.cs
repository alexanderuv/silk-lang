using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The primary constructor of a class or struct with the default values of its parameters. It gives
/// each property that it declares the value of its parameter, and then runs <see cref="Body"/>.
/// </summary>
/// <param name="symbol">The constructor.</param>
/// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
/// <param name="defaultConstants">For each parameter, the constant of its default, or <see langword="null"/>.</param>
/// <param name="body">What the constructor runs, which stores the initializers of the other properties.</param>
/// <exception cref="ArgumentException">
/// <paramref name="defaults"/> and <paramref name="defaultConstants"/> do not fit the parameters (see <see cref="BoundCallable"/>).
/// </exception>
internal sealed class BoundConstructor(
    ConstructorSymbol symbol, IReadOnlyList<BoundExpression?> defaults, IReadOnlyList<ConstantValue?> defaultConstants, BoundBlockStatement body)
    : BoundCallable(symbol.Parameters, defaults, defaultConstants)
{
    /// <summary>
    /// Gets the constructor.
    /// </summary>
    public ConstructorSymbol Symbol { get; } = symbol;

    /// <summary>
    /// Gets what the constructor runs once the properties that it declares have their values. It is
    /// empty if no property has an initializer.
    /// </summary>
    public BoundBlockStatement Body { get; } = body;
}
