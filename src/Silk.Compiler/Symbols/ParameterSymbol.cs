namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a function parameter in the symbol table.
/// </summary>
internal sealed class ParameterSymbol : Symbol
{
    public ParameterSymbol(string name, TypeSymbol type, int ordinal = 0)
    {
        Name = name;
        Type = type;
        Ordinal = ordinal;
    }

    /// <inheritdoc/>
    public override string Name { get; }

    /// <summary>
    /// Gets the type of this parameter.
    /// </summary>
    public TypeSymbol Type { get; }

    /// <summary>
    /// Gets the zero-based position of this parameter in the parameter list.
    /// </summary>
    public int Ordinal { get; }
}
