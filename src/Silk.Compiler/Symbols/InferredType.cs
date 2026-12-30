using System.Diagnostics;

namespace Silk.Compiler.Symbols;

/// <summary>
/// The type of a property or the return type of a function that is inferred from an expression, on the first read of
/// <see cref="Type"/>.
/// </summary>
/// <param name="infer">Calls <see cref="Complete"/>, unless the type depends on one still being inferred.</param>
internal sealed class InferredType(Action<InferredType> infer)
{
    private TypeSymbol? _type;

    /// <summary>Gets the type, or the error type if it is read while it is being inferred.</summary>
    public TypeSymbol Type
    {
        get
        {
            if (_type is null)
                infer(this);
            return _type ?? TypeSymbol.Error;
        }
    }

    public bool IsKnown => _type is not null;

    public void Complete(TypeSymbol type)
    {
        Debug.Assert(_type is null, "The type is known already.");
        _type = type;
    }
}
