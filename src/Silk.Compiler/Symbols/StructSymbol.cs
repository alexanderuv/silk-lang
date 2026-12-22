using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A struct that the program declares.
/// </summary>
/// <remarks>
/// The members refer to types, and any type may be declared later in the file, so a struct exists
/// before its members do: <see cref="DefineMembers"/> and <see cref="AddMethod"/> add them once
/// every type name is known. Only the methods that every struct has with the same types are there from
/// the start.
/// </remarks>
internal sealed class StructSymbol : NamedTypeSymbol
{
    private readonly List<MethodSymbol> _methods = [];
    private ConstructorSymbol? _constructor;
    private MethodSymbol? _copyMethod;

    /// <summary>
    /// Creates a struct without its members.
    /// </summary>
    /// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
    /// <param name="name">The struct's name.</param>
    /// <param name="declaration">The declaration.</param>
    /// <param name="inheritedMethods">The public methods of <c>Any</c> that a struct does not override.</param>
    public StructSymbol(string @namespace, string name, StructDeclaration declaration, ImmutableArray<MetadataMethod> inheritedMethods)
        : base(@namespace, name)
    {
        Declaration = declaration;
        EqualsMethod = new MethodSymbol(this, "Equals", [new ParameterSymbol("other", this)], TypeSymbol.Bool);
        ObjectEqualsMethod = new MethodSymbol(this, "Equals", [new ParameterSymbol("obj", TypeSymbol.Any)], TypeSymbol.Bool) { IsOverride = true };
        GetHashCodeMethod = new MethodSymbol(this, "GetHashCode", [], TypeSymbol.Int) { IsOverride = true };
        ToStringMethod = new MethodSymbol(this, "ToString", [], TypeSymbol.String) { IsOverride = true };
        CommonMethods = [EqualsMethod, ObjectEqualsMethod, GetHashCodeMethod, ToStringMethod, .. inheritedMethods.Where(static method => !method.IsStatic)];
        StaticMethodsOfAny = [.. inheritedMethods.Where(static method => method.IsStatic)];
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
    /// Gets the method that returns the hash code, which is the same for equal values: the generated
    /// one, or the one that the program declares instead (rule 4.4.6).
    /// </summary>
    public MethodSymbol GetHashCodeMethod { get; private set; }

    /// <summary>
    /// Gets the method that returns the text form (rule 3.12.2): the generated one, or the one that
    /// the program declares instead (rule 4.4.6).
    /// </summary>
    public MethodSymbol ToStringMethod { get; private set; }

    /// <summary>
    /// Gets the generated method that returns a copy with some properties replaced (rule 4.4.8). It has
    /// a parameter for each of <see cref="Properties"/>, whose default is the value of the property.
    /// </summary>
    public MethodSymbol CopyMethod => _copyMethod ?? throw MembersNotDefined();

    /// <summary>
    /// Gets the constructor that <see cref="CopyMethod"/> calls, which no program can: it takes a value
    /// to copy and then the new value of each property. It is <see langword="null"/> for a struct
    /// without properties.
    /// </summary>
    public ConstructorSymbol? CopyConstructor { get; private set; }

    /// <summary>
    /// Gets the methods that a value of every struct has, without those that the program declares
    /// instead: the generated ones and <c>GetType()</c>, which it inherits.
    /// </summary>
    public ImmutableArray<FunctionSymbol> CommonMethods { get; private set; }

    /// <summary>
    /// Gets the static methods of <c>Any</c>, which can also be used through the struct (rule 5.5.11).
    /// Unlike <see cref="CommonMethods"/>, they leave their names and signatures to its own members.
    /// </summary>
    public ImmutableArray<MetadataMethod> StaticMethodsOfAny { get; }

    /// <inheritdoc/>
    public override bool IsValueType => true;

    /// <summary>Gets the primary constructor, which a struct without a parameter list has too (rule 4.4.10).</summary>
    public ConstructorSymbol Constructor => _constructor ?? throw MembersNotDefined();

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

        _copyMethod = new MethodSymbol(
            this, "Copy", [.. Properties.Select(static (property, i) => new ParameterSymbol(property.Name, property.Type, i, hasDefault: true))], this);
        CommonMethods = CommonMethods.Add(_copyMethod);
        if (Properties.IsEmpty)
            return;

        CopyConstructor = new ConstructorSymbol(
            this,
            [
                new ParameterSymbol("source", this, referenceKind: ReferenceKind.In),
                .. Properties.Select(static (property, i) => new ParameterSymbol(property.Name, property.Type, i + 1)),
            ],
            [null, .. Properties]);
    }

    /// <summary>
    /// Gets the methods that the body declares, in source order.
    /// </summary>
    public IReadOnlyList<MethodSymbol> Methods => _methods;

    /// <summary>
    /// Adds <paramref name="method"/> to the methods.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="replaced">
    /// The one of <see cref="CommonMethods"/> with the same signature, which the struct then no longer
    /// has, or <see langword="null"/>.
    /// </param>
    public void AddMethod(MethodSymbol method, FunctionSymbol? replaced)
    {
        _methods.Add(method);
        if (replaced is null)
            return;

        CommonMethods = CommonMethods.Remove(replaced);
        if (replaced == ToStringMethod)
            ToStringMethod = method;
        else if (replaced == GetHashCodeMethod)
            GetHashCodeMethod = method;
    }

    /// <summary>
    /// Gets whether no member changes the struct (rule 4.5): it has no <c>var</c> property, whose
    /// setter would, and no <c>mutating</c> method.
    /// </summary>
    public bool IsReadOnly => Properties.All(static property => property.Setter is null) && _methods.TrueForAll(static method => !method.IsMutating);

    /// <summary>
    /// Finds the property <paramref name="name"/>.
    /// </summary>
    public PropertySymbol? FindProperty(string name) => Properties.FirstOrDefault(property => property.Name == name);

    /// <summary>
    /// Finds the methods <paramref name="name"/>: those that the body declares, in source order, and
    /// then those that every struct has.
    /// </summary>
    public IEnumerable<FunctionSymbol> FindMethods(string name)
        => _methods.Concat<FunctionSymbol>(CommonMethods).Concat(StaticMethodsOfAny).Where(method => method.Name == name);

    /// <summary>
    /// Gets whether <paramref name="method"/>, which the struct has, is one of <c>Any</c>: inherited,
    /// or overridden by the program or by a generated method. A call finds it at the level of
    /// <c>Any</c>, after the other methods of the struct (rule 4.17.6).
    /// </summary>
    public bool IsMethodOfAny(FunctionSymbol method)
        => method is MetadataMethod || method == ObjectEqualsMethod || method == GetHashCodeMethod || method == ToStringMethod;

    private UnreachableException MembersNotDefined() => new($"The members of '{Name}' are not defined yet.");
}

/// <summary>
/// The primary constructor of a <see cref="StructSymbol"/>, which is called by the name of the
/// struct, or its <see cref="StructSymbol.CopyConstructor"/>. The <see cref="FunctionSymbol.ReturnType"/>
/// is the struct.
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
