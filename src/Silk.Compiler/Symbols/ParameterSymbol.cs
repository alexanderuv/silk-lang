namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a function parameter in the symbol table.
/// </summary>
internal sealed class ParameterSymbol(string name, TypeSymbol type, int ordinal = 0, bool hasDefault = false) : ValueSymbol
{
    /// <inheritdoc/>
    public override string Name { get; } = name;

    /// <summary>
    /// Gets the type of this parameter.
    /// </summary>
    public TypeSymbol Type { get; } = type;

    /// <summary>
    /// Gets the zero-based position of this parameter in the parameter list.
    /// </summary>
    public int Ordinal { get; } = ordinal;

    /// <summary>
    /// Gets whether this parameter declares a default value, so a call may omit its argument.
    /// </summary>
    public bool HasDefault { get; } = hasDefault;
}
