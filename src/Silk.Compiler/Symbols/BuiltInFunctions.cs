namespace Silk.Compiler.Symbols;

/// <summary>
/// Contains definitions for all built-in functions.
/// </summary>
public static class BuiltInFunctions
{
    /// <summary>
    /// The Print function - writes a value to the console.
    /// </summary>
    public static readonly FunctionSymbol Print = new(
        name: "Print",
        parameters: new[] { new ParameterSymbol("value", TypeSymbol.String, ordinal: 0) },
        returnType: TypeSymbol.Unit,
        isBuiltIn: true);

    /// <summary>
    /// The argument types accepted by <see cref="Print"/>: every built-in type
    /// that has a value. Print is overloaded over these types; its single declared
    /// parameter type is not used for checking.
    /// </summary>
    public static IReadOnlyList<TypeSymbol> PrintArgumentTypes { get; } =
        TypeSymbol.BuiltInTypes.Where(t => t.HasValue).ToArray();

    /// <summary>
    /// Gets all built-in functions.
    /// </summary>
    public static IEnumerable<FunctionSymbol> GetAll()
    {
        yield return Print;
    }
}
