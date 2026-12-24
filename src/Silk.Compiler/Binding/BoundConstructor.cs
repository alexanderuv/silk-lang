using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A constructor of a class or struct with the default values of its parameters. One that
/// <see cref="Delegates"/> runs its <see cref="Call"/>. Any other gives each property that it declares the value
/// of its parameter, and runs its <see cref="Call"/> and the <see cref="BoundDeclaredType.Initializers"/> of the
/// type (rule 4.7.3). Then it runs its <see cref="Body"/>.
/// </summary>
/// <param name="symbol">The constructor.</param>
/// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
/// <param name="defaultConstants">For each parameter, the constant of its default, or <see langword="null"/>.</param>
/// <param name="call">The call of another constructor on the same object, or <see langword="null"/>.</param>
/// <param name="body">The body.</param>
/// <param name="delegates">Whether another constructor of the type initializes the object.</param>
/// <exception cref="ArgumentException">
/// <paramref name="defaults"/> and <paramref name="defaultConstants"/> do not fit the parameters (see <see cref="BoundCallable"/>).
/// </exception>
internal sealed class BoundConstructor(
    ConstructorSymbol symbol,
    IReadOnlyList<BoundExpression?> defaults,
    IReadOnlyList<ConstantValue?> defaultConstants,
    BoundBlockStatement? call,
    BoundBlockStatement body,
    bool delegates)
    : BoundCallable(symbol.Parameters, defaults, defaultConstants)
{
    /// <summary>
    /// Gets the constructor.
    /// </summary>
    public ConstructorSymbol Symbol { get; } = symbol;

    /// <summary>
    /// Gets the call of the constructor that the header calls, the only statement of the block. For one that
    /// <see cref="Delegates"/> it is <c>self(...)</c> (rule 4.6). For the others it is the call of the base
    /// constructor, which the header of the class has for the primary constructor, and <c>super(...)</c> for an
    /// additional one, also where it is left out (rule 4.7.2). It is <see langword="null"/> where there is none,
    /// as in a type that lists no base class, and after an error that has been reported.
    /// </summary>
    public BoundBlockStatement? Call { get; } = call;

    /// <summary>
    /// Gets the body of an additional constructor. That of the primary constructor is empty.
    /// </summary>
    public BoundBlockStatement Body { get; } = body;

    /// <summary>
    /// Gets whether the constructor has <c>self(...)</c> in its header, and so leaves it to another one to
    /// run the initializers and assign the properties (rule 4.6). It is also <see langword="true"/> for one
    /// that is meant to delegate, or must, and does not, which has been reported.
    /// </summary>
    public bool Delegates { get; } = delegates;
}
