using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A property of a struct that the program declares, which holds its value in a backing field.
/// Code outside the struct uses it through its accessors (rule 4.4.2.2).
/// </summary>
internal sealed class PropertySymbol : ValueMemberSymbol
{
    /// <summary>
    /// Creates the property <paramref name="name"/> of <paramref name="declaringType"/>.
    /// </summary>
    /// <param name="declaringType">The struct that declares the property.</param>
    /// <param name="name">The property's name.</param>
    /// <param name="type">The type of its value.</param>
    /// <param name="isMutable">Whether it is a <c>var</c>, which has a setter, and not a <c>let</c>.</param>
    /// <param name="declaredAt">Where the program names the property.</param>
    public PropertySymbol(StructSymbol declaringType, string name, TypeSymbol type, bool isMutable, TextSpan declaredAt)
    {
        DeclaredAt = declaredAt;
        DeclaringType = declaringType;
        Name = name;
        Type = type;
        Getter = new AccessorSymbol(this, $"get_{name}", [], type);
        Setter = isMutable ? new AccessorSymbol(this, $"set_{name}", [new ParameterSymbol("value", type)], TypeSymbol.Unit) : null;
    }

    /// <summary>Gets the struct that declares the property.</summary>
    public StructSymbol DeclaringType { get; }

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
}
