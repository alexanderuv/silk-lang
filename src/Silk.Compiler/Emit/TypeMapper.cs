using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Maps Silk types to .NET types.
/// </summary>
public static class TypeMapper
{
    /// <summary>
    /// Gets the .NET type corresponding to a Silk type.
    /// </summary>
    public static Type GetClrType(TypeSymbol type)
    {
        if (type == TypeSymbol.Int)
            return typeof(int);
        if (type == TypeSymbol.String)
            return typeof(string);
        if (type == TypeSymbol.Bool)
            return typeof(bool);
        if (type == TypeSymbol.Unit)
            return typeof(void);

        throw new ArgumentException($"Unknown type: {type.Name}");
    }

    /// <summary>
    /// Gets the type name string used in metadata for a Silk type.
    /// </summary>
    public static string GetTypeName(TypeSymbol type)
    {
        if (type == TypeSymbol.Int)
            return "System.Int32";
        if (type == TypeSymbol.String)
            return "System.String";
        if (type == TypeSymbol.Bool)
            return "System.Boolean";
        if (type == TypeSymbol.Unit)
            return "System.Void";

        throw new ArgumentException($"Unknown type: {type.Name}");
    }
}
