namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a local variable in the symbol table.
/// </summary>
public sealed class VariableSymbol : Symbol
{
    public VariableSymbol(string name, TypeSymbol type, bool isMutable = false)
    {
        Name = name;
        Type = type;
        IsMutable = isMutable;
    }

    /// <inheritdoc/>
    public override string Name { get; }

    /// <summary>
    /// Gets the type of this variable.
    /// </summary>
    public TypeSymbol Type { get; }

    /// <summary>
    /// Gets whether this variable is mutable (var vs let).
    /// </summary>
    public bool IsMutable { get; }

    /// <summary>
    /// Gets or sets the local variable index for IL emission.
    /// </summary>
    public int LocalIndex { get; set; }
}
