namespace Silk.Compiler.Symbols;

internal static class BuiltInFunctions
{
    public static readonly FunctionSymbol Print = new(
        name: "Print",
        parameters: [new ParameterSymbol("value", TypeSymbol.Any, ordinal: 0)],
        returnType: TypeSymbol.Unit,
        intrinsic: Intrinsic.Print);

    private static readonly IReadOnlyList<FunctionSymbol> All = [Print];

    public static IReadOnlyList<FunctionSymbol> GetAll() => All;
}
