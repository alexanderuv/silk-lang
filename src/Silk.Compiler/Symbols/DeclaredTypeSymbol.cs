using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A type that the program declares: a <see cref="ClassSymbol"/>, a <see cref="StructSymbol"/> or an
/// <see cref="InterfaceSymbol"/>.
/// </summary>
/// <remarks>
/// The members refer to types, and any type may be declared later in the file, so a type exists
/// before its members do: <see cref="DefinePrimaryConstructor"/>, <see cref="AddConstructor"/>,
/// <see cref="AddProperty"/> and <see cref="AddMethod"/> add them once every type name is known.
/// Only the methods that every type of the kind has with the same types are there from the start.
/// </remarks>
internal abstract class DeclaredTypeSymbol : NamedTypeSymbol
{
    private readonly List<MethodSymbol> _methods = [];
    private readonly List<MethodSymbol> _explicitMethods = [];
    private readonly List<PropertySymbol> _explicitProperties = [];
    private readonly List<ConstructorSymbol> _constructors = [];

    /// <summary>
    /// Creates a type without its members.
    /// </summary>
    /// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
    /// <param name="declaringType">The class whose body declares it, or <see langword="null"/> at the top level.</param>
    /// <param name="name">The type's name.</param>
    /// <param name="declaration">The declaration.</param>
    /// <param name="inheritedMethods">The public methods of <c>Any</c> that the compiler does not override for the type.</param>
    protected DeclaredTypeSymbol(
        string @namespace, ClassSymbol? declaringType, string name, TypeDeclaration declaration, ImmutableArray<MetadataMethod> inheritedMethods)
        : base(@namespace, name)
    {
        DeclaringType = declaringType;
        Declaration = declaration;
        Visibility = Visibility.Of(declaration.Modifiers, declaringType);
        IsVisibilityKnown = !Visibility.IsUnknown(declaration.Modifiers, declaringType) && declaringType is not { IsVisibilityKnown: false };
        CommonMethods = [.. inheritedMethods.Where(static method => !method.IsStatic)];
        StaticMethodsOfAny = [.. inheritedMethods.Where(static method => method.IsStatic)];
    }

    /// <inheritdoc/>
    public override ClassSymbol? DeclaringType { get; }

    /// <summary>
    /// Gets the type and those that it is nested in, innermost first.
    /// </summary>
    public IEnumerable<DeclaredTypeSymbol> SelfAndTypesAround
    {
        get
        {
            for (DeclaredTypeSymbol? type = this; type is not null; type = type.DeclaringType)
                yield return type;
        }
    }

    /// <inheritdoc/>
    public override string FullName => DeclaringType is { } outer ? $"{outer.FullName}.{Name}" : base.FullName;

    /// <summary>Gets the syntax of the declaration.</summary>
    public TypeDeclaration Declaration { get; }

    /// <inheritdoc/>
    public override TextSpan? DeclaredAt => Declaration.Name.Span;

    /// <inheritdoc/>
    public override Visibility Visibility { get; }

    /// <inheritdoc/>
    public override bool CanBeNamed => true;

    /// <inheritdoc/>
    public override bool IsFromSilk => true;

    /// <inheritdoc/>
    public override bool IsAbstract => false;

    /// <inheritdoc/>
    public override bool MayBeExtended => false;

    /// <inheritdoc/>
    public override bool IsReadOnly => false;

    /// <summary>
    /// Gets whether the modifiers of the type, and of those around it, say where it can be used. If not,
    /// they are errors, and the <see cref="Visibility"/> of the type that has them is the default.
    /// </summary>
    public bool IsVisibilityKnown { get; }

    /// <summary>
    /// Gets whether the type lists, or inherits from a type that lists, a type after its <c>:</c> that is
    /// not known because it is an error. What the type converts to and inherits is then not known either.
    /// </summary>
    public virtual bool HasUnknownSupertypes => ListsUnknownTypes || AllInterfaces.Any(static inherited => inherited is DeclaredTypeSymbol { ListsUnknownTypes: true });

    /// <summary>
    /// Gets whether the type itself lists a type after its <c>:</c> that is not known because it is an error.
    /// </summary>
    public bool ListsUnknownTypes { get; private set; }

    /// <summary>
    /// Gets the interfaces that the type lists after its <c>:</c>, each once and in source order, without those that
    /// are errors. There are none until the binder has found them.
    /// </summary>
    /// <remarks>Each is an <see cref="InterfaceSymbol"/> or a <see cref="MetadataTypeSymbol"/>.</remarks>
    public ImmutableArray<NamedTypeSymbol> Interfaces { get; private set; } = [];

    /// <summary>
    /// Sets the interfaces that the type lists. Following those of an interface never leads back to it.
    /// </summary>
    /// <param name="interfaces">The <see cref="Interfaces"/>.</param>
    /// <param name="listsUnknownTypes">Whether the header lists another type that is an error.</param>
    public void DefineInterfaces(ImmutableArray<NamedTypeSymbol> interfaces, bool listsUnknownTypes)
    {
        Interfaces = interfaces;
        ListsUnknownTypes = listsUnknownTypes;
    }

    /// <summary>
    /// Gets every interface that the values of the type also have: those that it lists and those that it inherits from
    /// them and from its base classes, each once. They are in the order of the headers, each followed by those that it
    /// extends and that have not come yet.
    /// </summary>
    /// <remarks>
    /// Those that only a .NET base class which is not from Silk has are not among them. That class implements their members
    /// itself, so a member of the program implements one only if the program lists the interface. An exception
    /// are those of a Silk assembly that override members of an interface that the program lists.
    /// </remarks>
    public override IEnumerable<NamedTypeSymbol> AllInterfaces => WithInherited(ListedInterfaces);

    /// <summary>
    /// Gets the class of the program that the type extends, or <see langword="null"/> if there is none.
    /// </summary>
    public virtual ClassSymbol? BaseClass => null;

    /// <summary>
    /// Gets the closest base class in the program that can be created, or <see langword="null"/> if there is none. A member that it lacks is
    /// an error of that class, not of this one.
    /// </summary>
    public ClassSymbol? CreatableBaseClass
    {
        get
        {
            var baseClass = BaseClass;
            while (baseClass is { IsAbstract: true })
                baseClass = baseClass.BaseClass;
            return baseClass;
        }
    }

    /// <summary>
    /// Gets the closest base class from a library that can be created, and so has a member for each one of its interfaces, or
    /// <see langword="null"/> if there is none.
    /// </summary>
    public MetadataTypeSymbol? CreatableLibraryClass
    {
        get
        {
            var baseClass = (this as ClassSymbol)?.DotNetBaseClass;
            while (baseClass is { IsAbstract: true })
                baseClass = baseClass.SilkBaseClass;
            return baseClass;
        }
    }

    /// <inheritdoc/>
    public override NamedTypeSymbol? ExtendedClass => null;

    /// <inheritdoc/>
    public sealed override bool Knows(MemberSymbol member) => base.Knows(member) || BaseClass?.Knows(member) is true;

    /// <inheritdoc/>
    public override bool HasPublicProperty(string name)
        => FindProperty(name) is { Visibility: Visibility.Public } || ExtendedClass?.HasPublicProperty(name) is true;

    /// <inheritdoc/>
    public sealed override IEnumerable<NamedTypeSymbol> InterfacesOfObject => InterfacesOfDotNetBase.Union(AllInterfaces);

    /// <summary>
    /// Gets the interfaces that the base class of the type has, of the program or of another assembly. What
    /// it inherits from them together has been checked there.
    /// </summary>
    public IEnumerable<NamedTypeSymbol> InterfacesOfBaseClass => ExtendedClass?.AllInterfaces ?? [];

    /// <summary>
    /// Gets the interfaces that the type itself lists and those that they extend, each once. They are the first of
    /// <see cref="AllInterfaces"/>.
    /// </summary>
    public IEnumerable<NamedTypeSymbol> OwnInterfaces => WithInherited(Interfaces);

    /// <summary>
    /// Gets the interfaces that the type lists in .NET, whose members the runtime matches with its own:
    /// every one that it has, except that a class leaves out what only its base class lists.
    /// </summary>
    public virtual IEnumerable<NamedTypeSymbol> ReimplementedInterfaces => AllInterfaces;

    /// <summary>
    /// Gets the interfaces that the type or one of its base classes lists, its own first, and those that come with them.
    /// </summary>
    protected virtual IEnumerable<NamedTypeSymbol> ListedInterfaces => Interfaces;

    /// <summary>
    /// Gets <paramref name="interfaces"/> and all those that they extend, each once.
    /// </summary>
    protected static IEnumerable<NamedTypeSymbol> WithInherited(IEnumerable<NamedTypeSymbol> interfaces)
    {
        HashSet<NamedTypeSymbol> seen = [];
        Stack<NamedTypeSymbol> pending = new(interfaces.Reverse());
        while (pending.TryPop(out var next))
        {
            if (!seen.Add(next))
                continue;

            yield return next;
            var extended = next is DeclaredTypeSymbol declared ? declared.Interfaces : next.AllInterfaces;
            foreach (var inherited in extended.Reverse())
                pending.Push(inherited);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Only the assembly of a library class can use an <c>internal</c> one, and only subclasses of the type around it a nested
    /// <c>protected</c> one.
    /// </remarks>
    public override bool CanUse(NamedTypeSymbol other)
    {
        if (other is not MetadataTypeSymbol dotNet)
            return true;

        for (var nested = dotNet; nested is not null; nested = nested.DeclaringType)
        {
            if (nested is { Visibility: Visibility.Protected, DeclaringType: { } outer } && !SubclassesAround(outer).Any())
                return false;
        }

        return dotNet.CanBeNamed;
    }

    /// <summary>
    /// Gets those of the type and the ones that it is nested in that extend <paramref name="baseClass"/>, innermost first.
    /// </summary>
    public IEnumerable<ClassSymbol> SubclassesAround(TypeSymbol baseClass)
        => SelfAndTypesAround.OfType<ClassSymbol>().Where(around => around.Extends(baseClass));

    /// <summary>
    /// Gets whether the type is <paramref name="other"/> or has it among <see cref="AllInterfaces"/>.
    /// </summary>
    public bool IsOrImplements(NamedTypeSymbol other) => this == other || AllInterfaces.Contains(other);

    /// <summary>
    /// Gets whether .NET code outside of the places where Silk code can use this nested type needs it: it is an interface that a
    /// more visible class lists, a type that an override in one shows, or a type around these.
    /// </summary>
    public bool IsNeededInAssembly { get; set; }

    /// <summary>
    /// Gets the interface members that .NET would not match with the member of the type that implements or overrides them,
    /// each with that one. The type gets a generated method for each. The binder sets them once
    /// the type of every member is known.
    /// </summary>
    public ImmutableArray<(FunctionSymbol Member, FunctionSymbol Implementation)> Bridges { get; set; } = [];

    /// <summary>Gets what kind of type it is in messages, such as <c>struct</c>.</summary>
    public abstract string KindName { get; }

    /// <summary>
    /// Gets the methods that a value of every type of the kind has: the generated ones, and those of <c>Any</c>. For
    /// a struct, those that the program declares instead are not among them. A class overrides them, like
    /// those of any base class.
    /// </summary>
    public ImmutableArray<FunctionSymbol> CommonMethods { get; protected set; }

    /// <summary>
    /// Gets the static methods of <c>Any</c>, which can also be used through the type.
    /// The type cannot declare a member that hides one.
    /// </summary>
    public ImmutableArray<MetadataMethod> StaticMethodsOfAny { get; }

    /// <summary>
    /// Gets the primary constructor, which a type that declares no constructor has too,
    /// or <see langword="null"/> for a type that has only additional ones, and for an interface, which has none.
    /// </summary>
    public ConstructorSymbol? PrimaryConstructor { get; private set; }

    /// <summary>
    /// Gets the constructors: the <see cref="PrimaryConstructor"/>, if there is one, and then the
    /// additional ones, in source order.
    /// </summary>
    public IReadOnlyList<ConstructorSymbol> Constructors => _constructors;

    /// <summary>
    /// Gets the properties, in source order: the <c>let</c> and <c>var</c> parameters of the primary
    /// constructor, and then those that the body declares.
    /// </summary>
    public ImmutableArray<PropertySymbol> Properties { get; private set; } = [];

    /// <summary>
    /// Gives the type its primary constructor and the properties that the constructor declares, once,
    /// before any other constructor or property.
    /// </summary>
    /// <param name="parameters">The parameters of the primary constructor.</param>
    /// <param name="properties">For each parameter, the property it becomes, or <see langword="null"/>.</param>
    public void DefinePrimaryConstructor(IReadOnlyList<ParameterSymbol> parameters, ImmutableArray<PropertySymbol?> properties)
    {
        Debug.Assert(_constructors.Count == 0 && Properties.IsEmpty, $"The members of '{Name}' are already defined.");
        PrimaryConstructor = new ConstructorSymbol(this, parameters, properties);
        _constructors.Add(PrimaryConstructor);
        Properties = [.. properties.OfType<PropertySymbol>()];
    }

    /// <summary>
    /// Adds <paramref name="constructor"/>, which the body declares, after the other constructors.
    /// </summary>
    public void AddConstructor(ConstructorSymbol constructor) => _constructors.Add(constructor);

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

    /// <inheritdoc/>
    public override IEnumerable<MemberSymbol> InstanceMembers => _methods.Concat<MemberSymbol>(Properties);

    /// <inheritdoc/>
    public override IEnumerable<string> NamesOfMembers
        => InstanceMembers.Concat(CommonMethods).Concat(StaticMethodsOfAny).Select(static member => member.Name)
            .Concat(Declaration.NamesOfMembers)
            .Concat(Declaration.Members.OfType<TypeDeclaration>().Select(static nested => nested.Name.Value).OfType<string>());

    /// <inheritdoc/>
    public override IEnumerable<MemberSymbol> ExplicitMembers => _explicitMethods.Concat<MemberSymbol>(_explicitProperties);

    /// <summary>
    /// Gets the <see cref="ExplicitMembers"/> that are methods, in source order.
    /// </summary>
    public IReadOnlyList<MethodSymbol> ExplicitMethods => _explicitMethods;

    /// <summary>
    /// Gets the <see cref="Properties"/> and those of <see cref="ExplicitMembers"/>, in source order.
    /// </summary>
    public IEnumerable<PropertySymbol> AllProperties
        => _explicitProperties.Count == 0 ? Properties : Properties.Concat(_explicitProperties).OrderBy(static property => property.NameSpan.Start);

    /// <summary>
    /// Adds <paramref name="member"/>, a method or property, to the <see cref="ExplicitMembers"/>.
    /// </summary>
    public void AddExplicitMember(MemberSymbol member)
    {
        if (member is MethodSymbol method)
            _explicitMethods.Add(method);
        else
            _explicitProperties.Add((PropertySymbol)member);
    }

    /// <summary>
    /// Gets the methods that let a subtype run one of the <see cref="ExplicitMembers"/>, which is <c>private</c>, each with the
    /// member or the accessor of it that it calls.
    /// </summary>
    public ImmutableArray<(MethodSymbol Method, FunctionSymbol Implementation)> Forwarders { get; set; } = [];

    /// <inheritdoc/>
    public override PropertySymbol? FindProperty(string name) => Properties.FirstOrDefault(property => property.Name == name);

    /// <summary>
    /// Finds the methods <paramref name="name"/>: those that the body declares, in source order, and
    /// then those that every type of the kind has.
    /// </summary>
    public IEnumerable<FunctionSymbol> FindMethods(string name)
        => _methods.Concat<FunctionSymbol>(CommonMethods).Concat(StaticMethodsOfAny).Where(method => method.Name == name);

    /// <summary>
    /// Gets the methods <paramref name="name"/> that the compiler generates for this type. Only a struct has
    /// any.
    /// </summary>
    public IEnumerable<MethodSymbol> FindGeneratedMethods(string name)
        => CommonMethods.OfType<MethodSymbol>().Where(method => method.Name == name);

    /// <summary>
    /// Gets whether every type of this kind has a generated or inherited member <paramref name="name"/>, or will have one when structs can be
    /// destructured.
    /// </summary>
    public bool IsNameOfCommonMember(string name)
        => name is "Equals" or "GetHashCode" or "ToString" or "GetType" || this is StructSymbol && name is "Copy" or "Deconstruct";

    /// <summary>
    /// Gets whether <paramref name="method"/>, which the type has, is one of <c>Any</c>: inherited,
    /// or overridden by the program or by a generated method. A call finds it at the level of
    /// <c>Any</c>, after the other methods of the type.
    /// </summary>
    public virtual bool IsMethodOfAny(FunctionSymbol method) => method is MetadataMethod;
}
