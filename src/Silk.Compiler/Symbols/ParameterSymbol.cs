namespace Silk.Compiler.Symbols;

internal sealed class ParameterSymbol(
    string name,
    TypeSymbol type,
    int ordinal = 0,
    bool hasDefault = false,
    bool isVararg = false,
    ReferenceKind referenceKind = ReferenceKind.None) : ValueSymbol
{
    public override string Name { get; } = name;

    public TypeSymbol Type { get; } = type;

    /// <summary>Gets whether this may be null only because its .NET method says nothing about that.</summary>
    public bool IsUnannotated { get; init; }

    /// <summary>
    /// Gets the results of a call after which the argument is not null, as the attributes of the .NET method say.
    /// </summary>
    public CallResults NotNullAfter { get; init; }

    public int Ordinal { get; } = ordinal;

    /// <summary>Gets whether this parameter has a default value, its own or an inherited one.</summary>
    public bool HasDefault { get; private set; } = hasDefault;

    /// <summary>Gives this parameter of an override the default value that the overridden method has.</summary>
    public void InheritDefault() => HasDefault = true;

    public bool IsVararg { get; } = isVararg;

    public ReferenceKind ReferenceKind { get; } = referenceKind;

    public bool IsRef => ReferenceKind == ReferenceKind.Ref;

    public bool IsOut => ReferenceKind == ReferenceKind.Out;

    /// <summary>
    /// Gets whether this is an <c>in</c> or <c>ref readonly</c> parameter of a .NET method. It takes an ordinary
    /// argument, whose address the call passes.
    /// </summary>
    public bool IsIn => ReferenceKind == ReferenceKind.In;

    /// <summary>
    /// Gets whether this parameter takes a variable, marked with <c>&amp;</c>, instead of a value.
    /// </summary>
    public bool TakesVariable => IsRef || IsOut;
}
