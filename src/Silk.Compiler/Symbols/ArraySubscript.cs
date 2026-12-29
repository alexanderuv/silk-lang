namespace Silk.Compiler.Symbols;

/// <summary>
/// Indexed access to the elements of an array as a function of the index, so that the index is
/// bound and checked like the arguments of an indexer. It stands for no method.
/// </summary>
/// <param name="array">The type of the array.</param>
internal sealed class ArraySubscript(ArrayTypeSymbol array)
    : FunctionSymbol("subscript", [new ParameterSymbol("index", TypeSymbol.Int)], array.ElementValueType)
{
    /// <inheritdoc/>
    public override string DisplayName { get; } = $"{array.Name}.subscript";

    /// <inheritdoc/>
    public override bool IsStatic => false;
}
