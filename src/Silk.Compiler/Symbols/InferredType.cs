namespace Silk.Compiler.Symbols;

/// <summary>
/// The type of a property, or of the value that a function returns, that is not written but inferred
/// from the expression that gives it, on the first read of <see cref="Type"/>.
/// </summary>
/// <param name="infer">Infers the type, or returns <see langword="null"/> while it depends on itself and so is not known yet.</param>
internal sealed class InferredType(Func<TypeSymbol?> infer)
{
    private TypeSymbol? _type;

    /// <summary>
    /// Gets the type. While it depends on itself through what is being inferred, it reads as the error type.
    /// </summary>
    public TypeSymbol Type => (_type ??= infer()) ?? TypeSymbol.Error;

    /// <summary>Gets whether the type has been inferred.</summary>
    public bool IsKnown => _type is not null;
}
