namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a local variable in the symbol table.
/// </summary>
public sealed class VariableSymbol : Symbol
{
    public VariableSymbol(string name, TypeSymbol type, bool isMutable = false, bool hasInitializer = true, bool isLoopVariable = false)
    {
        Name = name;
        Type = type;
        IsMutable = isMutable;
        HasInitializer = hasInitializer;
        IsLoopVariable = isLoopVariable;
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
    /// Gets whether the variable is given a value where it is declared. A <c>let</c>
    /// declared without one may be assigned once later, on each path (rule 6.2).
    /// </summary>
    public bool HasInitializer { get; }

    /// <summary>
    /// Gets whether this is the (immutable) variable of a <c>for</c> loop.
    /// </summary>
    public bool IsLoopVariable { get; }

    /// <summary>
    /// Gets or sets the local variable index for IL emission.
    /// </summary>
    public int LocalIndex { get; set; }
}
