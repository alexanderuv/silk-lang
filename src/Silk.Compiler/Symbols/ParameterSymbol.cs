namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a function parameter in the symbol table.
/// </summary>
internal sealed class ParameterSymbol(
    string name,
    TypeSymbol type,
    int ordinal = 0,
    bool hasDefault = false,
    bool isVararg = false,
    ReferenceKind referenceKind = ReferenceKind.None) : ValueSymbol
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

    /// <summary>
    /// Gets whether this parameter is declared <c>vararg</c>, so a call may pass any number
    /// of arguments for it, or none.
    /// </summary>
    public bool IsVararg { get; } = isVararg;

    /// <summary>
    /// Gets whether this parameter is a reference to a variable of the caller, and of which kind.
    /// </summary>
    public ReferenceKind ReferenceKind { get; } = referenceKind;

    /// <summary>
    /// Gets whether this parameter is declared <c>ref</c>.
    /// </summary>
    public bool IsRef => ReferenceKind == ReferenceKind.Ref;

    /// <summary>
    /// Gets whether this is an <c>out</c> parameter of a .NET method. A call assigns the variable
    /// that is passed for it (rule 4.19.2).
    /// </summary>
    public bool IsOut => ReferenceKind == ReferenceKind.Out;

    /// <summary>
    /// Gets whether this is an <c>in</c> or <c>ref readonly</c> parameter of a .NET method. It
    /// takes an ordinary argument, whose address the call passes (rule 10.4.2).
    /// </summary>
    public bool IsIn => ReferenceKind == ReferenceKind.In;

    /// <summary>
    /// Gets whether this parameter takes a variable, marked with <c>&amp;</c>, instead of a value
    /// (rule 4.19.1).
    /// </summary>
    public bool TakesVariable => IsRef || IsOut;
}
