using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A property of a type that the program declares, which holds its value in a backing field. Code
/// uses it through its accessors, except code inside a struct, which uses the field (rule 4.4.2.2).
/// </summary>
internal sealed class PropertySymbol : ValueMemberSymbol
{
    /// <summary>
    /// Creates the property <paramref name="name"/> of <paramref name="declaringType"/>.
    /// </summary>
    /// <param name="declaringType">The type that declares the property.</param>
    /// <param name="name">The property's name.</param>
    /// <param name="type">The type of its value.</param>
    /// <param name="isMutable">Whether it is a <c>var</c>, which has a setter, and not a <c>let</c>.</param>
    /// <param name="declaredAt">Where the program names the property.</param>
    public PropertySymbol(DeclaredTypeSymbol declaringType, string name, TypeSymbol type, bool isMutable, TextSpan declaredAt)
    {
        DeclaredAt = declaredAt;
        DeclaringType = declaringType;
        Name = name;
        Type = type;
        Getter = new AccessorSymbol(this, $"get_{name}", [], type);
        Setter = isMutable ? new AccessorSymbol(this, $"set_{name}", [new ParameterSymbol("value", type)], TypeSymbol.Unit) : null;
        BackingField = new BackingFieldSymbol(this);
    }

    /// <summary>Gets the type that declares the property.</summary>
    public DeclaredTypeSymbol DeclaringType { get; }

    /// <summary>Gets where the program names the property that it declares.</summary>
    public TextSpan DeclaredAt { get; }

    /// <inheritdoc/>
    public override string Name { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type { get; }

    /// <inheritdoc/>
    public override bool IsStatic => false;

    /// <inheritdoc/>
    public override string KindName => "property";

    /// <summary>Gets the method that reads the property.</summary>
    public AccessorSymbol Getter { get; }

    /// <summary>Gets the method that assigns the property, or <see langword="null"/> for a <c>let</c>.</summary>
    public AccessorSymbol? Setter { get; }

    /// <summary>Gets the field that holds the value.</summary>
    public BackingFieldSymbol BackingField { get; }
}

/// <summary>
/// The private field that holds the value of a <see cref="PropertySymbol"/>. Code in the body of
/// the struct uses the property through it, so that a struct in it is used in place.
/// </summary>
/// <param name="property">The property.</param>
internal sealed class BackingFieldSymbol(PropertySymbol property) : ValueMemberSymbol, IFieldSymbol
{
    /// <summary>Gets the property whose value the field holds.</summary>
    public PropertySymbol Property { get; } = property;

    /// <summary>Gets the name of the field in .NET.</summary>
    public override string Name => $"<{Property.Name}>k__BackingField";

    /// <inheritdoc cref="ValueMemberSymbol.Type"/>
    public override TypeSymbol Type => Property.Type;

    /// <inheritdoc cref="ValueMemberSymbol.IsStatic"/>
    public override bool IsStatic => false;

    /// <inheritdoc/>
    public override string KindName => "field";

    /// <inheritdoc/>
    public bool IsConstant => false;

    /// <summary>Gets whether only the constructor assigns the field: the property is a <c>let</c>.</summary>
    public bool IsReadOnly => Property.Setter is null;

    /// <inheritdoc/>
    public bool IsVolatile => false;
}

/// <summary>
/// The generated getter or setter of a <see cref="PropertySymbol"/>, an instance method.
/// </summary>
/// <param name="property">The property.</param>
/// <param name="name">The name of the method in .NET.</param>
/// <param name="parameters">The parameters: none, or the value that a setter stores.</param>
/// <param name="returnType">The type of the value that a getter returns, or <c>Unit</c>.</param>
internal sealed class AccessorSymbol(PropertySymbol property, string name, IReadOnlyList<ParameterSymbol> parameters, TypeSymbol returnType)
    : FunctionSymbol(name, parameters, returnType)
{
    /// <summary>Gets the property that the method reads or assigns.</summary>
    public PropertySymbol Property { get; } = property;

    /// <inheritdoc/>
    public override bool IsMutating => this == Property.Setter && Property.DeclaringType is StructSymbol;
}
