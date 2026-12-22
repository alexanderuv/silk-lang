using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A constructor of a class or struct with the default values of its parameters. Unless it
/// <see cref="Delegates"/>, it gives each property that it declares the value of its parameter and runs
/// the <see cref="BoundDeclaredType.Initializers"/> of the type. Then it runs its <see cref="Body"/>.
/// </summary>
/// <param name="symbol">The constructor.</param>
/// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
/// <param name="defaultConstants">For each parameter, the constant of its default, or <see langword="null"/>.</param>
/// <param name="body">The body.</param>
/// <param name="delegates">Whether another constructor of the type initializes the object.</param>
/// <exception cref="ArgumentException">
/// <paramref name="defaults"/> and <paramref name="defaultConstants"/> do not fit the parameters (see <see cref="BoundCallable"/>).
/// </exception>
internal sealed class BoundConstructor(
    ConstructorSymbol symbol, IReadOnlyList<BoundExpression?> defaults, IReadOnlyList<ConstantValue?> defaultConstants, BoundBlockStatement body, bool delegates)
    : BoundCallable(symbol.Parameters, defaults, defaultConstants)
{
    /// <summary>
    /// Gets the constructor.
    /// </summary>
    public ConstructorSymbol Symbol { get; } = symbol;

    /// <summary>
    /// Gets the body of an additional constructor. That of the primary constructor is empty.
    /// </summary>
    public BoundBlockStatement Body { get; } = body;

    /// <summary>
    /// Gets whether the constructor starts with <c>self.init(...)</c>, and so leaves it to another one to
    /// run the initializers and assign the properties (rule 4.6). It is also <see langword="true"/> for
    /// one that has the call somewhere else, or that must delegate and has none, which has been reported.
    /// </summary>
    public bool Delegates { get; } = delegates;
}
