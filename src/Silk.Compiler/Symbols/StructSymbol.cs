using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A struct that the program declares.
/// </summary>
/// <remarks>
/// The members refer to types, and any type may be declared later in the file, so a struct exists
/// before its members do: <see cref="DefineMembers"/> and <see cref="AddMethod"/> add them once
/// every type name is known. Only the generated methods, whose types are known, are there from the start.
/// </remarks>
internal sealed class StructSymbol : NamedTypeSymbol
{
    private readonly List<MethodSymbol> _methods = [];
    private ConstructorSymbol? _constructor;

    /// <summary>
    /// Creates a struct without its members.
    /// </summary>
    /// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
    /// <param name="name">The struct's name.</param>
    /// <param name="declaration">The declaration.</param>
    public StructSymbol(string @namespace, string name, StructDeclaration declaration)
        : base(@namespace, name)
    {
        Declaration = declaration;
        EqualsMethod = new MethodSymbol(this, "Equals", [new ParameterSymbol("other", this)], TypeSymbol.Bool);
        ObjectEqualsMethod = new MethodSymbol(this, "Equals", [new ParameterSymbol("obj", TypeSymbol.Any)], TypeSymbol.Bool);
        GetHashCodeMethod = new MethodSymbol(this, "GetHashCode", [], TypeSymbol.Int);
        GeneratedMethods = [EqualsMethod, ObjectEqualsMethod, GetHashCodeMethod];
    }

    /// <summary>Gets the syntax of the declaration.</summary>
    public StructDeclaration Declaration { get; }

    /// <summary>
    /// Gets the generated method that compares the struct with another value of it (rule 4.4.5).
    /// </summary>
    public MethodSymbol EqualsMethod { get; }

    /// <summary>
    /// Gets the generated method that compares the struct with any value, which only one of the
    /// same struct can equal.
    /// </summary>
    public MethodSymbol ObjectEqualsMethod { get; }

    /// <summary>
    /// Gets the generated method that returns the hash code, which is the same for equal values.
    /// </summary>
    public MethodSymbol GetHashCodeMethod { get; }

    /// <summary>
    /// Gets the methods that the compiler generates.
    /// </summary>
    public ImmutableArray<MethodSymbol> GeneratedMethods { get; }

    /// <inheritdoc/>
    public override bool IsValueType => true;

    /// <summary>Gets the primary constructor, which a struct without a parameter list has too (rule 4.4.10).</summary>
    public ConstructorSymbol Constructor => _constructor ?? throw new UnreachableException($"The members of '{Name}' are not defined yet.");

    /// <summary>
    /// Gets the properties, in source order. Each is a <c>let</c> or <c>var</c> parameter of the
    /// primary constructor.
    /// </summary>
    public ImmutableArray<PropertySymbol> Properties { get; private set; } = [];

    /// <summary>
    /// Gives the struct its constructor and properties, once.
    /// </summary>
    /// <param name="parameters">The parameters of the primary constructor.</param>
    /// <param name="properties">For each parameter, the property it becomes, or <see langword="null"/>.</param>
    public void DefineMembers(IReadOnlyList<ParameterSymbol> parameters, ImmutableArray<PropertySymbol?> properties)
    {
        Debug.Assert(_constructor is null, $"The members of '{Name}' are already defined.");
        _constructor = new ConstructorSymbol(this, parameters, properties);
        Properties = [.. properties.OfType<PropertySymbol>()];
    }

    /// <summary>
    /// Gets the methods that the body declares, in source order.
    /// </summary>
    public IReadOnlyList<MethodSymbol> Methods => _methods;

    /// <summary>
    /// Adds <paramref name="method"/> to the methods.
    /// </summary>
    public void AddMethod(MethodSymbol method) => _methods.Add(method);

    /// <summary>
    /// Finds the property <paramref name="name"/>.
    /// </summary>
    public PropertySymbol? FindProperty(string name) => Properties.FirstOrDefault(property => property.Name == name);

    /// <summary>
    /// Finds the methods <paramref name="name"/>: those that the body declares, in source order, and
    /// then the generated ones.
    /// </summary>
    public IEnumerable<MethodSymbol> FindMethods(string name) => _methods.Concat(GeneratedMethods).Where(method => method.Name == name);
}

/// <summary>
/// The primary constructor of a <see cref="StructSymbol"/>. It is called by the name of the
/// struct, and its <see cref="FunctionSymbol.ReturnType"/> is the struct.
/// </summary>
/// <param name="declaringType">The struct.</param>
/// <param name="parameters">The parameters.</param>
/// <param name="properties">For each parameter, the property that it gives a value, or <see langword="null"/>.</param>
internal sealed class ConstructorSymbol(
    StructSymbol declaringType, IReadOnlyList<ParameterSymbol> parameters, ImmutableArray<PropertySymbol?> properties)
    : FunctionSymbol(declaringType.Name, parameters, declaringType)
{
    /// <summary>Gets the struct that the constructor creates.</summary>
    public StructSymbol DeclaringType { get; } = declaringType;

    /// <summary>
    /// Gets, for each parameter, the property that it gives a value, or <see langword="null"/> for
    /// a parameter that is not a member (rule 4.4.9).
    /// </summary>
    public ImmutableArray<PropertySymbol?> Properties { get; } = properties;

    /// <inheritdoc/>
    public override TextSpan? DeclaredAt => DeclaringType.Declaration.Name.Span;
}
