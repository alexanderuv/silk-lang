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
    /// Gets whether this parameter of a .NET method may be null only because the method says nothing about that (rule 7.16).
    /// </summary>
    public bool IsUnannotated { get; init; }

    /// <summary>
    /// Gets the results of a call after which an argument for this parameter of a .NET method is not null, as its attributes say (rule 10.1.1).
    /// </summary>
    public CallResults NotNullAfter { get; init; }

    /// <summary>
    /// Gets the zero-based position of this parameter in the parameter list.
    /// </summary>
    public int Ordinal { get; } = ordinal;

    /// <summary>
    /// Gets whether this parameter has a default value, so a call may omit its argument: it declares one, or
    /// that of the overridden method does (see <see cref="InheritDefault"/>).
    /// </summary>
    public bool HasDefault { get; private set; } = hasDefault;

    /// <summary>
    /// Gives this parameter, one of an override, the default value of the same one of the overridden method (rule 4.9.3).
    /// </summary>
    public void InheritDefault() => HasDefault = true;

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
