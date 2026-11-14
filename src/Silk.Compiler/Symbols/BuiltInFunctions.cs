namespace Silk.Compiler.Symbols;

/// <summary>
/// Contains definitions for all built-in functions.
/// </summary>
internal static class BuiltInFunctions
{
    /// <summary>
    /// The Print function: writes the text form of a value of any type to the
    /// console. Its declared String parameter documents what is printed; the binder
    /// accepts any value, and the emitter converts it to text.
    /// </summary>
    public static readonly FunctionSymbol Print = new(
        name: "Print",
        parameters: [new ParameterSymbol("value", TypeSymbol.String, ordinal: 0)],
        returnType: TypeSymbol.Unit,
        isBuiltIn: true);

    private static readonly IReadOnlyList<FunctionSymbol> All = [Print];

    /// <summary>
    /// Gets all built-in functions.
    /// </summary>
    public static IReadOnlyList<FunctionSymbol> GetAll() => All;
}
