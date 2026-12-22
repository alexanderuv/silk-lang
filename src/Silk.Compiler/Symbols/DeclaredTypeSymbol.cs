using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A type that the program declares: a <see cref="ClassSymbol"/> or a <see cref="StructSymbol"/>.
/// </summary>
/// <remarks>
/// The members refer to types, and any type may be declared later in the file, so a type exists
/// before its members do: <see cref="DefineMembers"/> and <see cref="AddMethod"/> add them once
/// every type name is known. Only the methods that every type of the kind has with the same types are
/// there from the start.
/// </remarks>
internal abstract class DeclaredTypeSymbol : NamedTypeSymbol
{
    private readonly List<MethodSymbol> _methods = [];
    private ConstructorSymbol? _constructor;

    /// <summary>
    /// Creates a type without its members.
    /// </summary>
    /// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
    /// <param name="declaringType">The class whose body declares it, or <see langword="null"/> at the top level.</param>
    /// <param name="name">The type's name.</param>
    /// <param name="declaration">The declaration.</param>
    /// <param name="inheritedMethods">The public methods of <c>Any</c> that the compiler does not override for the type.</param>
    protected DeclaredTypeSymbol(
        string @namespace, ClassSymbol? declaringType, string name, ClassOrStructDeclaration declaration, ImmutableArray<MetadataMethod> inheritedMethods)
        : base(@namespace, name)
    {
        DeclaringType = declaringType;
        Declaration = declaration;
        CommonMethods = [.. inheritedMethods.Where(static method => !method.IsStatic)];
        StaticMethodsOfAny = [.. inheritedMethods.Where(static method => method.IsStatic)];
    }

    /// <summary>Gets the class that declares the type in its body (rule 4.6.6), or <see langword="null"/> for a top-level type.</summary>
    public ClassSymbol? DeclaringType { get; }

    /// <inheritdoc/>
    public override string FullName => DeclaringType is { } outer ? $"{outer.FullName}.{Name}" : base.FullName;

    /// <summary>Gets the syntax of the declaration.</summary>
    public ClassOrStructDeclaration Declaration { get; }

    /// <summary>Gets what kind of type it is in messages, such as <c>struct</c>.</summary>
    public abstract string KindName { get; }

    /// <summary>
    /// Gets the methods that a value of every type of the kind has, without those that the program
    /// declares instead: the generated ones, and those of <c>Any</c>.
    /// </summary>
    public ImmutableArray<FunctionSymbol> CommonMethods { get; protected set; }

    /// <summary>
    /// Gets the static methods of <c>Any</c>, which can also be used through the type (rule 5.5.11).
    /// The type cannot declare a member that hides one (rule 4.9.4).
    /// </summary>
    public ImmutableArray<MetadataMethod> StaticMethodsOfAny { get; }

    /// <summary>Gets the primary constructor, which a type without a parameter list has too (rule 4.4.10).</summary>
    public ConstructorSymbol Constructor => _constructor ?? throw MembersNotDefined();

    /// <summary>
    /// Gets the properties, in source order: the <c>let</c> and <c>var</c> parameters of the primary
    /// constructor, and then those that the body declares.
    /// </summary>
    public ImmutableArray<PropertySymbol> Properties { get; private set; } = [];

    /// <summary>
    /// Gives the type its constructor and the properties that the constructor declares, once.
    /// </summary>
    /// <param name="parameters">The parameters of the primary constructor.</param>
    /// <param name="properties">For each parameter, the property it becomes, or <see langword="null"/>.</param>
    public virtual void DefineMembers(IReadOnlyList<ParameterSymbol> parameters, ImmutableArray<PropertySymbol?> properties)
    {
        Debug.Assert(_constructor is null, $"The members of '{Name}' are already defined.");
        _constructor = new ConstructorSymbol(this, parameters, properties);
        Properties = [.. properties.OfType<PropertySymbol>()];
    }

    /// <summary>
    /// Adds <paramref name="property"/>, which the body declares, after the other properties.
    /// </summary>
    public void AddProperty(PropertySymbol property) => Properties = Properties.Add(property);

    /// <summary>
    /// Gets the methods that the body declares, in source order.
    /// </summary>
    public IReadOnlyList<MethodSymbol> Methods => _methods;

    /// <summary>
    /// Adds <paramref name="method"/> to the methods.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="replaced">
    /// The one of <see cref="CommonMethods"/> with the same signature, which the type then no longer
    /// has, or <see langword="null"/>.
    /// </param>
    public virtual void AddMethod(MethodSymbol method, FunctionSymbol? replaced)
    {
        _methods.Add(method);
        if (replaced is not null)
            CommonMethods = CommonMethods.Remove(replaced);
    }

    /// <summary>
    /// Finds the property <paramref name="name"/>.
    /// </summary>
    public PropertySymbol? FindProperty(string name) => Properties.FirstOrDefault(property => property.Name == name);

    /// <summary>
    /// Finds the methods <paramref name="name"/>: those that the body declares, in source order, and
    /// then those that every type of the kind has.
    /// </summary>
    public IEnumerable<FunctionSymbol> FindMethods(string name)
        => _methods.Concat<FunctionSymbol>(CommonMethods).Concat(StaticMethodsOfAny).Where(method => method.Name == name);

    /// <summary>
    /// Gets whether <paramref name="method"/>, which the type has, is one of <c>Any</c>: inherited,
    /// or overridden by the program or by a generated method. A call finds it at the level of
    /// <c>Any</c>, after the other methods of the type (rule 4.17.6).
    /// </summary>
    public virtual bool IsMethodOfAny(FunctionSymbol method) => method is MetadataMethod;

    /// <summary>
    /// Creates the exception for a use of a member before <see cref="DefineMembers"/>.
    /// </summary>
    protected UnreachableException MembersNotDefined() => new($"The members of '{Name}' are not defined yet.");
}
