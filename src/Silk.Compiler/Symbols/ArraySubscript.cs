namespace Silk.Compiler.Symbols;

/// <summary>
/// Indexed access to an array as a function of the index, so that the index is checked like an argument of an indexer.
/// It stands for no method.
/// </summary>
internal sealed class ArraySubscript(ArrayTypeSymbol array)
    : FunctionSymbol("subscript", [new ParameterSymbol("index", TypeSymbol.Int)], array.ElementValueType)
{
    public override string DisplayName { get; } = $"{array.Name}.subscript";

    public override bool IsStatic => false;
}
