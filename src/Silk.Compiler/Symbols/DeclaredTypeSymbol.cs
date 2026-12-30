using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A type that the program declares. It exists before the members that its body declares, because they can refer to
/// types that are declared later.
/// </summary>
internal abstract class DeclaredTypeSymbol : NamedTypeSymbol
{
    private readonly List<MethodSymbol> _methods = [];
    private readonly List<MethodSymbol> _explicitMethods = [];
    private readonly List<PropertySymbol> _explicitProperties = [];
    private readonly List<ConstructorSymbol> _constructors = [];

    /// <param name="inheritedMethods">The public methods of <c>Any</c> that the compiler does not override.</param>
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

    public override ClassSymbol? DeclaringType { get; }

    /// <summary>Gets the type and those that it is nested in, innermost first.</summary>
    public IEnumerable<DeclaredTypeSymbol> SelfAndTypesAround
    {
        get
        {
            for (DeclaredTypeSymbol? type = this; type is not null; type = type.DeclaringType)
                yield return type;
        }
    }

    public override string FullName => DeclaringType is { } outer ? $"{outer.FullName}.{Name}" : base.FullName;

    public TypeDeclaration Declaration { get; }

    public override TextSpan? DeclaredAt => Declaration.Name.Span;

    public override Visibility Visibility { get; }

    public override bool CanBeNamed => true;

    public override bool IsFromSilk => true;

    public override bool IsAbstract => false;

    public override bool MayBeExtended => false;

    public override bool IsReadOnly => false;

    /// <summary>
    /// Gets whether the modifiers of the type, and of those around it, say where it can be used. If not, the
    /// <see cref="Visibility"/> of the type with the wrong ones is the default.
    /// </summary>
    public bool IsVisibilityKnown { get; }

    /// <summary>
    /// Gets whether the type or one that it inherits from <see cref="ListsUnknownTypes"/>. What it converts to and
    /// inherits is then not known either.
    /// </summary>
    public virtual bool HasUnknownSupertypes => ListsUnknownTypes || AllInterfaces.Any(static inherited => inherited is DeclaredTypeSymbol { ListsUnknownTypes: true });

    /// <summary>Gets whether the type itself lists a type after its <c>:</c> that is an error.</summary>
    public bool ListsUnknownTypes { get; private set; }

    /// <summary>
    /// Gets the interfaces that the type lists after its <c>:</c>, each once and in source order, without errors. There
    /// are none until the binder has found them.
    /// </summary>
    public ImmutableArray<NamedTypeSymbol> Interfaces { get; private set; } = [];

    /// <summary>Sets the interfaces that the type lists. Those of an interface must not lead back to it.</summary>
    public void DefineInterfaces(ImmutableArray<NamedTypeSymbol> interfaces, bool listsUnknownTypes)
    {
        Interfaces = interfaces;
        ListsUnknownTypes = listsUnknownTypes;
    }

    /// <summary>
    /// Gets the interfaces that the type lists or inherits, each once and followed by those that it extends. Those that
    /// only a base class not from Silk has and implements itself are left out, except Silk ones that override others.
    /// </summary>
    public override IEnumerable<NamedTypeSymbol> AllInterfaces => WithInherited(ListedInterfaces);

    public override NamedTypeSymbol? BaseClass => null;

    /// <summary>Gets the type itself and the classes of the program that it extends, innermost first.</summary>
    public virtual IEnumerable<DeclaredTypeSymbol> ProgramClasses => [this];

    /// <summary>
    /// Gets the closest base class that is not abstract, as far as <see cref="BaseClass"/> leads. It has every member
    /// of its interfaces, or an error says that it lacks one.
    /// </summary>
    public NamedTypeSymbol? CreatableBaseClass
    {
        get
        {
            var baseClass = BaseClass;
            while (baseClass is { IsAbstract: true })
                baseClass = baseClass.BaseClass;
            return baseClass;
        }
    }

    public sealed override bool Knows(MemberSymbol member) => base.Knows(member) || BaseClass is ClassSymbol baseClass && baseClass.Knows(member);

    public override bool HasPublicProperty(string name)
        => FindProperty(name) is { Visibility: Visibility.Public } || BaseClass?.HasPublicProperty(name) is true;

    public sealed override IEnumerable<NamedTypeSymbol> InterfacesOfObject => InterfacesOfDotNetBase.Union(AllInterfaces);

    /// <summary>
    /// Gets the interfaces that the base class has. Whether their members go together is checked at that class.
    /// </summary>
    public IEnumerable<NamedTypeSymbol> InterfacesOfBaseClass => BaseClass?.AllInterfaces ?? [];

    /// <summary>
    /// Gets the interfaces that the type itself lists and those that they extend. They come first in
    /// <see cref="AllInterfaces"/>.
    /// </summary>
    public IEnumerable<NamedTypeSymbol> OwnInterfaces => WithInherited(Interfaces);

    /// <summary>
    /// Gets the interfaces that the type lists in .NET, whose members the runtime matches with its own. A class leaves
    /// out what only its base class lists.
    /// </summary>
    public virtual IEnumerable<NamedTypeSymbol> ReimplementedInterfaces => AllInterfaces;

    /// <summary>
    /// Gets the interfaces that the type or a base class of it lists, its own first, and those that come with them.
    /// </summary>
    protected virtual IEnumerable<NamedTypeSymbol> ListedInterfaces => Interfaces;

    /// <summary>Gets the interfaces, each once and followed by those that it extends.</summary>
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

    // Only subclasses of the type around it can use a nested 'protected' type.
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
    /// Gets which of the type and those that it is nested in extend <paramref name="baseClass"/>, innermost first.
    /// </summary>
    public IEnumerable<ClassSymbol> SubclassesAround(TypeSymbol baseClass)
        => SelfAndTypesAround.OfType<ClassSymbol>().Where(around => around.Extends(baseClass));

    public bool IsOrImplements(NamedTypeSymbol other) => this == other || AllInterfaces.Contains(other);

    /// <summary>
    /// Gets whether .NET code needs this nested type where Silk code cannot use it: a more visible class lists it, or
    /// an override in one shows it. This also holds for a type around such a type.
    /// </summary>
    public bool IsNeededInAssembly { get; set; }

    /// <summary>
    /// Gets the interface members that .NET would not match with their implementation. Each gets a generated method.
    /// The binder sets them once the type of every member is known.
    /// </summary>
    public ImmutableArray<(FunctionSymbol Member, FunctionSymbol Implementation)> Bridges { get; set; } = [];

    /// <summary>Gets what kind of type it is in messages, such as <c>struct</c>.</summary>
    public abstract string KindName { get; }

    /// <summary>Gets the <see cref="KindName"/> with its article, such as <c>a struct</c>.</summary>
    public virtual string KindNameWithArticle => $"a {KindName}";

    /// <summary>
    /// Gets the generated methods and those of <c>Any</c> that every type of the kind has. A struct loses those that
    /// the program declares instead, while a class overrides them.
    /// </summary>
    public ImmutableArray<FunctionSymbol> CommonMethods { get; protected set; }

    /// <summary>
    /// Gets the static methods of <c>Any</c>, which can also be used through the type. It cannot hide one.
    /// </summary>
    public ImmutableArray<MetadataMethod> StaticMethodsOfAny { get; }

    /// <summary>
    /// Gets the primary constructor, which a type without any declared constructor has too. It is
    /// <see langword="null"/> for a type with only additional ones and for an interface.
    /// </summary>
    public ConstructorSymbol? PrimaryConstructor { get; private set; }

    /// <summary>Gets the primary constructor, if any, and then the additional ones in source order.</summary>
    public IReadOnlyList<ConstructorSymbol> Constructors => _constructors;

    /// <summary>
    /// Gets the properties in source order: those of the primary constructor and then those of the body.
    /// </summary>
    public ImmutableArray<PropertySymbol> Properties { get; private set; } = [];

    /// <summary>
    /// Adds the primary constructor and its properties, before any other constructor or property.
    /// </summary>
    /// <param name="properties">For each parameter, the property it becomes, or <see langword="null"/>.</param>
    public void DefinePrimaryConstructor(IReadOnlyList<ParameterSymbol> parameters, ImmutableArray<PropertySymbol?> properties)
    {
        Debug.Assert(_constructors.Count == 0 && Properties.IsEmpty, $"The members of '{Name}' are already defined.");
        PrimaryConstructor = new ConstructorSymbol(this, parameters, properties);
        _constructors.Add(PrimaryConstructor);
        Properties = [.. properties.OfType<PropertySymbol>()];
    }

    public void AddConstructor(ConstructorSymbol constructor) => _constructors.Add(constructor);

    public void AddProperty(PropertySymbol property) => Properties = Properties.Add(property);

    /// <summary>Gets the methods that the body declares, in source order.</summary>
    public IReadOnlyList<MethodSymbol> Methods => _methods;

    /// <param name="replaced">
    /// The one of <see cref="CommonMethods"/> with the same signature, which the type then no longer has.
    /// </param>
    public virtual void AddMethod(MethodSymbol method, FunctionSymbol? replaced)
    {
        _methods.Add(method);
        if (replaced is not null)
            CommonMethods = CommonMethods.Remove(replaced);
    }

    public override IEnumerable<MemberSymbol> InstanceMembers => _methods.Concat<MemberSymbol>(Properties);

    public override IEnumerable<string> NamesOfMembers
        => InstanceMembers.Concat(CommonMethods).Concat(StaticMethodsOfAny).Select(static member => member.Name)
            .Concat(Declaration.NamesOfMembers)
            .Concat(Declaration.Members.OfType<TypeDeclaration>().Select(static nested => nested.Name.Value).OfType<string>());

    /// <inheritdoc/>
    /// <remarks>The methods of <c>Any</c> are not there (see <see cref="IsMethodOfAny"/>).</remarks>
    public override IEnumerable<OwnMember> OwnMembersNamed(string name)
        => Properties.Where(property => property.Name == name)
            .Concat<MemberSymbol>(FindMethods(name).Where(method => !IsMethodOfAny(method)))
            .Select(member => OwnMember.Of(member, this));

    public override IEnumerable<MemberSymbol> ExplicitMembers => _explicitMethods.Concat<MemberSymbol>(_explicitProperties);

    /// <summary>Gets the <see cref="ExplicitMembers"/> that are methods, in source order.</summary>
    public IReadOnlyList<MethodSymbol> ExplicitMethods => _explicitMethods;

    /// <summary>Gets all properties, those of <see cref="ExplicitMembers"/> too, in source order.</summary>
    public IEnumerable<PropertySymbol> AllProperties
        => _explicitProperties.Count == 0 ? Properties : Properties.Concat(_explicitProperties).OrderBy(static property => property.NameSpan.Start);

    public void AddExplicitMember(MemberSymbol member)
    {
        if (member is MethodSymbol method)
            _explicitMethods.Add(method);
        else
            _explicitProperties.Add((PropertySymbol)member);
    }

    /// <summary>
    /// Gets the methods that let a subtype run one of the <see cref="ExplicitMembers"/>, which are <c>private</c>, each
    /// with the method or accessor that it calls.
    /// </summary>
    public ImmutableArray<(MethodSymbol Method, FunctionSymbol Implementation)> Forwarders { get; set; } = [];

    public override PropertySymbol? FindProperty(string name) => Properties.FirstOrDefault(property => property.Name == name);

    /// <summary>
    /// Finds the methods with the name: those that the body declares, then those that every type of the kind has.
    /// </summary>
    public IEnumerable<FunctionSymbol> FindMethods(string name)
        => _methods.Concat<FunctionSymbol>(CommonMethods).Concat(StaticMethodsOfAny).Where(method => method.Name == name);

    /// <summary>Finds the methods with the name that the compiler generates, which only a struct has.</summary>
    public IEnumerable<MethodSymbol> FindGeneratedMethods(string name)
        => CommonMethods.OfType<MethodSymbol>().Where(method => method.Name == name);

    /// <summary>
    /// Gets whether every type of this kind has a generated or inherited member with the name, or reserves it for one.
    /// </summary>
    public bool IsNameOfCommonMember(string name)
        => name is "Equals" or "GetHashCode" or "ToString" or "GetType" || this is StructSymbol && name is "Copy" or "Deconstruct";

    /// <summary>
    /// Gets whether a method of the type is one of <c>Any</c>, inherited or overridden. A call finds it after the other
    /// methods of the type.
    /// </summary>
    public virtual bool IsMethodOfAny(FunctionSymbol method) => method is MetadataMethod;
}
