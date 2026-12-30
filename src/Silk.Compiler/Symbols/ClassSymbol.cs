using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>A class that the program declares.</summary>
internal sealed class ClassSymbol(
    string @namespace, ClassSymbol? declaringType, string name, TypeDeclaration declaration, ImmutableArray<MetadataMethod> methodsOfAny)
    : DeclaredTypeSymbol(@namespace, declaringType, name, declaration, methodsOfAny)
{
    private readonly List<DeclaredTypeSymbol> _nestedTypes = [];
    private readonly Dictionary<string, DeclaredTypeSymbol> _firstNestedTypes = new(StringComparer.Ordinal);

    public override string KindName => "class";

    public override bool IsAbstract { get; } = Has(declaration, ModifierKind.Abstract);

    /// <summary>
    /// Gets whether another class can extend this one. A <c>sealed</c> one counts too, although it is reported as not
    /// supported.
    /// </summary>
    public bool CanBeExtended { get; } = Has(declaration, ModifierKind.Open) || Has(declaration, ModifierKind.Abstract) || Has(declaration, ModifierKind.Sealed);

    /// <summary>
    /// Gets whether the class is <c>abstract</c>, or may be meant to be because it has an <c>abstract</c> member, which
    /// is an error. It may then leave out members.
    /// </summary>
    public bool MayBeAbstract { get; } = Has(declaration, ModifierKind.Abstract) || declaration.Members.Any(static member
        => member is FunctionDeclaration { ExplicitInterface: null, Modifiers: var ofMethod } && Has(ofMethod, ModifierKind.Abstract)
            || member is PropertyDeclaration { ExplicitInterface: null, Modifiers: var ofProperty } && Has(ofProperty, ModifierKind.Abstract));

    /// <summary>Gets whether the class is marked <c>final</c>, so that it is not meant to be <c>abstract</c>.</summary>
    public bool IsMarkedFinal { get; } = Has(declaration, ModifierKind.Final);

    public override bool MayBeExtended => CanBeExtended || MayBeAbstract;

    /// <summary>
    /// Gets the class that this one extends, or <c>Any</c>. It is the error type if an error hides which one, and
    /// <see langword="null"/> until the binder has found it.
    /// </summary>
    public TypeSymbol? BaseType { get; private set; } = declaration.BaseTypeSpecifiers.Count == 0 ? Any : null;

    /// <summary>Gets where the header lists the <see cref="BaseType"/>, if it does.</summary>
    public BaseTypeSpecifier? BaseSpecifier { get; private set; }

    /// <summary>
    /// Gets the .NET class that this one extends, directly or not, or <see langword="null"/> if there is none but
    /// <c>Any</c>.
    /// </summary>
    public MetadataTypeSymbol? DotNetBaseClass => ProgramClasses.Last().BaseType as MetadataTypeSymbol;

    public override NamedTypeSymbol? BaseClass => BaseType as NamedTypeSymbol;

    public override IEnumerable<ClassSymbol> ProgramClasses
    {
        get
        {
            for (var type = this; type is not null; type = type.BaseClass as ClassSymbol)
                yield return type;
        }
    }

    public override IEnumerable<NamedTypeSymbol> InterfacesOfDotNetBase
        => DotNetBaseClass?.Supertypes.Types.Where(static supertype => supertype.IsInterface) ?? [];

    public override bool HasDotNetInterface(NamedTypeSymbol? other) => DotNetBaseClass?.HasSupertype(other) is true;

    public override bool HasUnknownSupertypes
    {
        get
        {
            if (ListedInterfaces.Any(static listed => listed is DeclaredTypeSymbol { HasUnknownSupertypes: true }))
                return true;

            foreach (var type in ProgramClasses)
            {
                if (type.ListsUnknownTypes || type.BaseType is null || type.BaseType == Error)
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Gets whether an error hides which class this one itself extends. What it inherits, also the static members and
    /// nested types, is then not known either.
    /// </summary>
    public bool HasUnknownBaseClass => BaseType is null || BaseType == Error;

    /// <summary>Sets the types that the header lists. The base classes must not lead back to this one.</summary>
    public void DefineBaseTypes(TypeSymbol baseType, BaseTypeSpecifier? specifier, ImmutableArray<NamedTypeSymbol> interfaces, bool listsUnknownTypes)
    {
        DefineInterfaces(interfaces, listsUnknownTypes);
        BaseType = baseType;
        BaseSpecifier = specifier;
    }

    protected override IEnumerable<NamedTypeSymbol> ListedInterfaces
    {
        get
        {
            foreach (var type in ProgramClasses)
            {
                foreach (var listed in type.Interfaces)
                    yield return listed;
            }

            foreach (var inherited in DotNetBaseClass?.InterfacesOfSubclasses ?? [])
                yield return inherited;
            foreach (var inherited in FindOverridingInterfacesOfDotNetBase())
                yield return inherited;
        }
    }

    public bool HasAbstractBaseClass => BaseClass is { IsAbstract: true };

    /// <summary>
    /// Finds the Silk interfaces that only a base class which is not from Silk has, and that override members of an
    /// interface of this class. .NET has one implementation for a member and its overrides, so this class has them too.
    /// </summary>
    private List<MetadataTypeSymbol> FindOverridingInterfacesOfDotNetBase()
    {
        List<MetadataTypeSymbol> found = [];
        if (DotNetBaseClass is not { } baseClass)
            return found;

        List<MetadataTypeSymbol> overriding = [.. baseClass.Supertypes.Types.Where(static type => type.IsSilkInterface && !type.ExplicitImplementations.IsEmpty)];
        if (overriding.Count == 0)
            return found;

        IEnumerable<NamedTypeSymbol> listed = [.. baseClass.LeftOutInterfaces, .. ProgramClasses.SelectMany(static type => type.Interfaces)];
        HashSet<NamedTypeSymbol> known = [.. WithInherited(listed)];
        // One that is found can extend an interface whose members yet another one overrides.
        while (overriding.Find(type => !known.Contains(type) && type.ExplicitImplementations.Any(own => known.Contains(own.Overridden.DeclaringType))) is { } next)
        {
            found.Add(next);
            known.UnionWith(next.ExtendedInterfaces.Prepend(next));
        }

        return found;
    }

    /// <summary>
    /// Gets the abstract members that the compiler adds so that subclasses in other assemblies can override the
    /// interface members that the class leaves out. The binder sets them once the type of every member is known.
    /// </summary>
    public ImmutableArray<MemberSymbol> LeftOutMembers { get; set; } = [];

    /// <summary>
    /// Gets the members that .NET would match wrongly because of <see cref="LeftOutMembers"/>, here or in a base class,
    /// each with what it runs. The class gets a generated method for each.
    /// </summary>
    public ImmutableArray<(FunctionSymbol Member, FunctionSymbol Implementation)> LeftOutBridges { get; set; } = [];

    /// <summary>
    /// Gets the base class methods that a method with one of the <see cref="LeftOutBridges"/> overrides with a more
    /// specific type, each with that method. .NET does not lead them to the bridge, so each gets a generated method.
    /// </summary>
    public ImmutableArray<(FunctionSymbol Overridden, FunctionSymbol Overriding)> SlotBridges { get; set; } = [];

    /// <summary>
    /// Gets the interfaces of the .NET base class that this class implements members of but must not list again. .NET
    /// would take another method of it for a member that the base class implements.
    /// </summary>
    public ImmutableArray<NamedTypeSymbol> InterfacesLeftToLibrary { get; set; } = [];

    // The runtime does not load a type with an interface that it cannot use. One that the class has only bridges for is
    // left out, because the runtime would also match its other members, which a base class can implement.
    public override IEnumerable<NamedTypeSymbol> ReimplementedInterfaces
        => OwnInterfaces
            .Concat(Methods.Concat(ExplicitMethods).SelectMany(static method => method.Implemented)
                .Concat<MemberSymbol>(AllProperties.SelectMany(static property => property.Implemented))
                .Select(static member => member.ContainingType)
                .OfType<NamedTypeSymbol>()
                .Where(type => type.IsInterface && CanUse(type)))
            .Except(InterfacesLeftToLibrary)
            .Distinct();

    public bool IsOrExtends(ClassSymbol other) => ProgramClasses.Contains(other);

    /// <summary>Gets whether this class extends another one, directly or not. <c>Any</c> does not count.</summary>
    public bool Extends(TypeSymbol type) => type switch
    {
        ClassSymbol declared => declared != this && IsOrExtends(declared),
        // Of the classes that a .NET one derives from, only 'Any' derives from none.
        MetadataTypeSymbol { LookupLevels.Types.Length: > 1 } dotNet => DotNetBaseClass?.LookupLevels.Types.Any(level => level.Contains(dotNet)) is true,
        _ => false,
    };

    /// <summary>
    /// Gets whether the class has a virtual method that .NET takes for one of another class. A method can have the name
    /// of an accessor, such as <c>get_Name</c>.
    /// </summary>
    public bool DeclaresVirtualMethodLike(FunctionSymbol function)
    {
        var accessors = Properties.Concat(LeftOutMembers.OfType<PropertySymbol>())
            .SelectMany(static property => new[] { property.Getter, property.Setter })
            .OfType<AccessorSymbol>();
        return Methods.Concat(LeftOutMembers.OfType<MethodSymbol>()).Concat<FunctionSymbol>(accessors).Any(other => other.IsVirtual && MemberSignatures.HaveSameSlot(other, function));
    }

    /// <summary>Gets the types that the body declares, in source order, also those whose name is taken.</summary>
    public IReadOnlyList<DeclaredTypeSymbol> NestedTypes => _nestedTypes;

    public DeclaredTypeSymbol? FindNestedType(string name) => _firstNestedTypes.GetValueOrDefault(name);

    public override IEnumerable<OwnMember> OwnMembersNamed(string name)
        => _nestedTypes.Where(nested => nested.Name == name).Select(nested => OwnMember.Of(nested, this)).Concat(base.OwnMembersNamed(name));

    public void AddNestedType(DeclaredTypeSymbol type)
    {
        _nestedTypes.Add(type);
        _firstNestedTypes.TryAdd(type.Name, type);
    }

    private static bool Has(TypeDeclaration declaration, ModifierKind kind) => Has(declaration.Modifiers, kind);

    private static bool Has(IEnumerable<Modifier> modifiers, ModifierKind kind) => modifiers.Any(modifier => modifier.Kind == kind);
}
