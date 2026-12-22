namespace Silk.Compiler.Symbols;

/// <summary>
/// The type of a property, or of the value that a function returns, that is not written but inferred
/// by binding the expression that gives it, on the first read of <see cref="Type"/>.
/// </summary>
/// <param name="infer">Binds the expression and returns its type; called once.</param>
/// <param name="recordCycle">Records a cycle: a read of the type while it is being inferred.</param>
internal sealed class InferredType(Func<TypeSymbol> infer, Action recordCycle)
{
    private TypeSymbol? _type;
    private bool _isBeingInferred;

    /// <summary>
    /// Gets the type, which the first read infers. A read while that inference is under way is a
    /// cycle, which is recorded and reads as the error type.
    /// </summary>
    public TypeSymbol Type => _type ?? Infer();

    /// <summary>Gets whether the type has been inferred.</summary>
    public bool IsKnown => _type is not null;

    private TypeSymbol Infer()
    {
        if (_isBeingInferred)
        {
            recordCycle();
            return TypeSymbol.Error;
        }

        _isBeingInferred = true;
        _type = infer();
        _isBeingInferred = false;
        return _type;
    }
}
