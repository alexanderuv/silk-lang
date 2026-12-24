using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A constructor of a class or struct with the default values of its parameters. Unless it
/// <see cref="Delegates"/>, it gives each property that it declares the value of its parameter, and runs its
/// <see cref="BaseCall"/> and the <see cref="BoundDeclaredType.Initializers"/> of the type (rule 4.7.3).
/// Then it runs its <see cref="Body"/>.
/// </summary>
/// <param name="symbol">The constructor.</param>
/// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
/// <param name="defaultConstants">For each parameter, the constant of its default, or <see langword="null"/>.</param>
/// <param name="baseCall">The call of the constructor of the base class, or <see langword="null"/>.</param>
/// <param name="body">The body, without <paramref name="baseCall"/>.</param>
/// <param name="delegates">Whether another constructor of the type initializes the object.</param>
/// <exception cref="ArgumentException">
/// <paramref name="defaults"/> and <paramref name="defaultConstants"/> do not fit the parameters (see <see cref="BoundCallable"/>).
/// </exception>
internal sealed class BoundConstructor(
    ConstructorSymbol symbol,
    IReadOnlyList<BoundExpression?> defaults,
    IReadOnlyList<ConstantValue?> defaultConstants,
    BoundBlockStatement? baseCall,
    BoundBlockStatement body,
    bool delegates)
    : BoundCallable(symbol.Parameters, defaults, defaultConstants)
{
    /// <summary>
    /// Gets the constructor.
    /// </summary>
    public ConstructorSymbol Symbol { get; } = symbol;

    /// <summary>
    /// Gets the call of the constructor of the base class, the only statement of the block: the one in the header for
    /// the primary constructor, and <c>super.init(...)</c> for an additional one, also where it is left out
    /// (rule 4.7.2). It is <see langword="null"/> in a type that lists no base class, in a constructor that starts with
    /// <c>self.init(...)</c>, and after an error that has been reported. One that <see cref="Delegates"/> has it only if
    /// it starts with <c>super.init(...)</c> and has a <c>self.init(...)</c> somewhere else, which is an error.
    /// </summary>
    public BoundBlockStatement? BaseCall { get; } = baseCall;

    /// <summary>
    /// Gets the body of an additional constructor, without the <see cref="BaseCall"/>. That of the primary constructor is empty.
    /// </summary>
    public BoundBlockStatement Body { get; } = body;

    /// <summary>
    /// Gets whether the constructor starts with <c>self.init(...)</c>, and so leaves it to another one to
    /// run the initializers and assign the properties (rule 4.6). It is also <see langword="true"/> for
    /// one that has the call somewhere else, or that must delegate and has none, which has been reported.
    /// </summary>
    public bool Delegates { get; } = delegates;
}
