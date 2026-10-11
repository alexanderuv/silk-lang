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
    /// The argument types accepted by <see cref="Print"/>. Print is overloaded
    /// over these types (it maps to the matching Console.WriteLine overload);
    /// its single declared parameter type is not used for checking.
    /// </summary>
    public static IReadOnlyList<TypeSymbol> PrintArgumentTypes { get; } =
        new[] { TypeSymbol.Int, TypeSymbol.String, TypeSymbol.Bool };

    /// <summary>
    /// Gets all built-in functions.
    /// </summary>
    public static IEnumerable<FunctionSymbol> GetAll()
    {
        yield return Print;
    }
}
