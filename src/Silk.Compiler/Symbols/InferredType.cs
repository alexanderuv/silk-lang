using System.Diagnostics;

namespace Silk.Compiler.Symbols;

/// <summary>
/// The type of a property, or of the value that a function returns, that is not written but inferred
/// from the expression that gives it, on the first read of <see cref="Type"/>.
/// </summary>
/// <param name="infer">Infers the type and gives it to <see cref="Complete"/>, if it does not depend on one that is still being inferred.</param>
/// <param name="typeOnCycle">
/// The type if it depends on itself and nothing else shows another, or <see langword="null"/> if it cannot be inferred then.
/// </param>
internal sealed class InferredType(Action<InferredType> infer, TypeSymbol? typeOnCycle = null)
{
    private TypeSymbol? _type;

    /// <summary>
    /// Gets the type if it depends on itself and nothing else shows another, or <see langword="null"/> if it cannot be inferred then.
    /// </summary>
    public TypeSymbol? TypeOnCycle { get; } = typeOnCycle;

    /// <summary>
    /// Gets the type. While it depends on itself through what is being inferred, it reads as the error type.
    /// </summary>
    public TypeSymbol Type
    {
        get
        {
            if (_type is null)
                infer(this);
            return _type ?? TypeSymbol.Error;
        }
    }

    /// <summary>Gets whether the type has been inferred.</summary>
    public bool IsKnown => _type is not null;

    /// <summary>
    /// Sets the type, which does not change any more.
    /// </summary>
    public void Complete(TypeSymbol type)
    {
        Debug.Assert(_type is null, "The type is known already.");
        _type = type;
    }
}
