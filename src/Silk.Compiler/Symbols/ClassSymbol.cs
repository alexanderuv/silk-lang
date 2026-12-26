using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A class that the program declares. It extends at most one class, of the program or of .NET, and implements any number
/// of interfaces (rule 4.7.1).
/// </summary>
/// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
/// <param name="declaringType">The class whose body declares it, or <see langword="null"/> at the top level.</param>
/// <param name="name">The class's name.</param>
/// <param name="declaration">The declaration.</param>
/// <param name="methodsOfAny">The public methods of <c>Any</c>.</param>
internal sealed class ClassSymbol(
    string @namespace, ClassSymbol? declaringType, string name, ClassDeclaration declaration, ImmutableArray<MetadataMethod> methodsOfAny)
    : DeclaredTypeSymbol(@namespace, declaringType, name, declaration, methodsOfAny)
{
    private readonly List<DeclaredTypeSymbol> _nestedTypes = [];
    private readonly Dictionary<string, DeclaredTypeSymbol> _firstNestedTypes = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public override string KindName => "class";

    /// <summary>
    /// Gets whether the class is <c>abstract</c>, so that only objects of its subclasses are created.
    /// </summary>
    public bool IsAbstract { get; } = Has(declaration, ModifierKind.Abstract);

    /// <summary>
    /// Gets whether another class can extend this one (rule 4.7). A <c>sealed</c> class, which is not
    /// supported yet and has been reported, can be extended in its file.
    /// </summary>
    public bool CanBeExtended { get; } = Has(declaration, ModifierKind.Open) || Has(declaration, ModifierKind.Abstract) || Has(declaration, ModifierKind.Sealed);

    /// <summary>
    /// Gets whether the class is <c>abstract</c>, or may be meant to be: it has an unknown modifier
    /// (<see cref="Declaration.HasUnknownModifier"/>) or an <c>abstract</c> member, which has been reported, or
    /// <see cref="DeclareMayBeAbstract"/> has been called. It may then leave out members.
    /// </summary>
    public bool MayBeAbstract { get; private set; } = Has(declaration, ModifierKind.Abstract) || declaration.HasUnknownModifier || declaration.Members.Any(static member
        => member is FunctionDeclaration { ExplicitInterface: null, Modifiers: var ofMethod } && Has(ofMethod, ModifierKind.Abstract)
            || member is PropertyDeclaration { ExplicitInterface: null, Modifiers: var ofProperty } && Has(ofProperty, ModifierKind.Abstract));

    /// <summary>
    /// Gets whether the class is marked <c>final</c>, so that it is not meant to be <c>abstract</c>.
    /// </summary>
    public bool IsMarkedFinal { get; } = Has(declaration, ModifierKind.Final);

    /// <summary>
    /// Gets whether another class can extend this one, or may be able to because this one <see cref="MayBeAbstract"/>.
    /// </summary>
    public bool MayBeExtended => CanBeExtended || MayBeAbstract;

    /// <summary>
    /// Gets the class that this one extends, which is a <see cref="ClassSymbol"/>, a
    /// <see cref="MetadataTypeSymbol"/> or <c>Any</c>. It is the error type when that is not known because
    /// of an error that has been reported, and <see langword="null"/> until the binder has found it.
    /// </summary>
    public TypeSymbol? BaseType { get; private set; } = declaration.DelegationSpecifiers.Count == 0 ? Any : null;

    /// <summary>
    /// Gets where the header lists <see cref="BaseType"/>, with the arguments of the base constructor, or
    /// <see langword="null"/> for a class that lists none.
    /// </summary>
    public DelegationSpecifier? BaseSpecifier { get; private set; }

    /// <summary>
    /// Gets the .NET class that this one extends, directly or through other classes of the program, or
    /// <see langword="null"/> if there is none but <c>Any</c>.
    /// </summary>
    public MetadataTypeSymbol? DotNetBaseClass
    {
        get
        {
            var type = this;
            while (type.BaseType is ClassSymbol next)
                type = next;
            return type.BaseType as MetadataTypeSymbol;
        }
    }

    /// <inheritdoc/>
    public override bool HasUnknownSupertypes
    {
        get
        {
            if (ListedInterfaces.Any(static listed => listed is DeclaredTypeSymbol { HasUnknownSupertypes: true }))
                return true;

            for (var type = this; type is not null; type = type.BaseType as ClassSymbol)
            {
                if (type.ListsUnknownTypes || type.BaseType is null || type.BaseType == Error)
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Gets whether the class that this one itself extends is not known, because it, or a type that may be it, has been
    /// reported. What this one inherits from it, also the static members and nested types, is then not known either.
    /// </summary>
    public bool HasUnknownBaseClass => BaseType is null || BaseType == Error;

    /// <summary>
    /// Sets the class that this one extends and the interfaces that it implements. Following the base classes never leads
    /// back to a class.
    /// </summary>
    /// <param name="baseType">The <see cref="BaseType"/>.</param>
    /// <param name="specifier">The <see cref="BaseSpecifier"/>.</param>
    /// <param name="interfaces">The <see cref="DeclaredTypeSymbol.Interfaces"/>.</param>
    /// <param name="listsUnknownTypes">Whether the header lists another type that has been reported.</param>
    public void DefineBaseTypes(TypeSymbol baseType, DelegationSpecifier? specifier, ImmutableArray<NamedTypeSymbol> interfaces, bool listsUnknownTypes)
    {
        DefineInterfaces(interfaces, listsUnknownTypes);
        BaseType = baseType;
        BaseSpecifier = specifier;
    }

    /// <summary>
    /// Sets <see cref="MayBeAbstract"/>, once it is known that the class leaves out a member that it must implement.
    /// </summary>
    public void DeclareMayBeAbstract() => MayBeAbstract = true;

    /// <inheritdoc/>
    protected override IEnumerable<NamedTypeSymbol> ListedInterfaces
    {
        get
        {
            for (var type = this; type is not null; type = type.BaseType as ClassSymbol)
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

    /// <summary>
    /// Gets whether <see cref="BaseType"/> is an abstract class, of the program or of .NET.
    /// </summary>
    public bool HasAbstractBaseClass => BaseType is ClassSymbol { IsAbstract: true } or MetadataTypeSymbol { Kind: MetadataTypeKind.AbstractClass };

    /// <summary>
    /// Finds the interfaces of a Silk assembly that only a base class which is not from Silk has, and that override members of an
    /// interface that this class or one of its base classes lists, or has because the .NET base class leaves members of it out.
    /// .NET has one implementation for a member and its overrides, so the class has these interfaces as well.
    /// </summary>
    private List<MetadataTypeSymbol> FindOverridingInterfacesOfDotNetBase()
    {
        List<MetadataTypeSymbol> found = [];
        if (DotNetBaseClass is not { } baseClass)
            return found;

        List<MetadataTypeSymbol> overriding = [.. baseClass.Supertypes.Types.Where(static type => type.IsSilkInterface && !type.ExplicitImplementations.IsEmpty)];
        if (overriding.Count == 0)
            return found;

        List<NamedTypeSymbol> listed = [.. baseClass.LeftOutInterfaces];
        for (var type = this; type is not null; type = type.BaseType as ClassSymbol)
            listed.AddRange(type.Interfaces);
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
    /// Gets the abstract methods and properties that the compiler adds to the class, one for each member of its interfaces that
    /// it leaves to its subclasses and that one of another assembly can override (runtime semantics 10.13). They are no members
    /// of the class in the program. The binder sets them once the type of every member is known.
    /// </summary>
    public ImmutableArray<ValueSymbol> LeftOutMembers { get; set; } = [];

    /// <summary>
    /// Gets what the <see cref="LeftOutMembers"/> of the class and its base classes need besides them, each with what it runs:
    /// those of a base class that the class implements with another method, and the interface members that .NET would match with
    /// one that is not for them. The class gets a generated method for each.
    /// </summary>
    public ImmutableArray<(FunctionSymbol Member, FunctionSymbol Implementation)> LeftOutBridges { get; set; } = [];

    /// <summary>
    /// Gets the methods of base classes that another one, which has one of the <see cref="LeftOutBridges"/>, overrides with a more
    /// specific type, each with that one. In .NET they do not follow it to the bridge, so the class gets a generated method for
    /// each that calls it.
    /// </summary>
    public ImmutableArray<(FunctionSymbol Overridden, FunctionSymbol Overriding)> SlotBridges { get; set; } = [];

    /// <summary>
    /// Gets the interfaces that only the .NET base class lists, and that this class must not list again in .NET although it
    /// implements some of their members: .NET would take another method of it for a member that the .NET base class implements.
    /// The members that this class implements are overrides of those that the base class leaves out.
    /// </summary>
    public ImmutableArray<NamedTypeSymbol> InterfacesLeftToLibrary { get; set; } = [];

    /// <inheritdoc/>
    /// <remarks>
    /// They are the ones that it lists, with all those that they extend, and the ones that a member which it declares
    /// implements a member of, also when a base class already lists them. The <see cref="InterfacesLeftToLibrary"/> are not among
    /// them, nor are those of another assembly that the class cannot use: the runtime does not load such a type. Nor are those
    /// for which the class only has <see cref="DeclaredTypeSymbol.Bridges"/> or <see cref="LeftOutBridges"/>: the runtime would
    /// match its methods with the other members of the interface, too, which a base class can implement.
    /// </remarks>
    public override IEnumerable<NamedTypeSymbol> ReimplementedInterfaces
        => OwnInterfaces
            .Concat(Methods.Concat(ExplicitMethods).SelectMany(static method => method.Implemented)
                .Concat<ValueSymbol>(AllProperties.SelectMany(static property => property.Implemented))
                .Select(static member => member.ContainingType)
                .OfType<NamedTypeSymbol>()
                .Where(type => type.IsInterface && CanUse(type)))
            .Except(InterfacesLeftToLibrary)
            .Distinct();

    /// <summary>
    /// Gets whether this class is <paramref name="other"/> or extends it, directly or through other classes.
    /// </summary>
    public bool IsOrExtends(ClassSymbol other)
    {
        for (var type = this; type is not null; type = type.BaseType as ClassSymbol)
        {
            if (type == other)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether this class extends <paramref name="type"/>, one of the program or of .NET, directly or through other
    /// classes. <c>Any</c>, which every class extends, does not count.
    /// </summary>
    public bool Extends(TypeSymbol type) => type switch
    {
        ClassSymbol declared => declared != this && IsOrExtends(declared),
        // Of the classes that a .NET one derives from, only 'Any' derives from none.
        MetadataTypeSymbol { LookupLevels.Types.Length: > 1 } dotNet => DotNetBaseClass?.LookupLevels.Types.Any(level => level.Contains(dotNet)) is true,
        _ => false,
    };

    /// <summary>
    /// Gets whether the class declares a virtual method that .NET takes for <paramref name="function"/>, one of another
    /// class: it has the same .NET name and signature. A method can be named like the accessor of a property, such as
    /// <c>get_Name</c>. The <see cref="LeftOutMembers"/> count as well.
    /// </summary>
    public bool DeclaresVirtualMethodLike(FunctionSymbol function)
    {
        var accessors = Properties.Concat(LeftOutMembers.OfType<PropertySymbol>())
            .SelectMany(static property => new[] { property.Getter, property.Setter })
            .OfType<AccessorSymbol>();
        return Methods.Concat(LeftOutMembers.OfType<MethodSymbol>()).Concat<FunctionSymbol>(accessors).Any(other => other.Name == function.Name && other.HasSameTypesAs(function) && other.IsVirtual);
    }

    /// <summary>
    /// Gets the types that the body declares, in source order, also those whose name is taken.
    /// </summary>
    public IReadOnlyList<DeclaredTypeSymbol> NestedTypes => _nestedTypes;

    /// <summary>
    /// Finds the first of <see cref="NestedTypes"/> that is named <paramref name="name"/>.
    /// </summary>
    public DeclaredTypeSymbol? FindNestedType(string name) => _firstNestedTypes.GetValueOrDefault(name);

    /// <summary>
    /// Adds <paramref name="type"/>, which the body declares, to the nested types.
    /// </summary>
    public void AddNestedType(DeclaredTypeSymbol type)
    {
        _nestedTypes.Add(type);
        _firstNestedTypes.TryAdd(type.Name, type);
    }

    private static bool Has(ClassDeclaration declaration, ModifierKind kind) => Has(declaration.Modifiers, kind);

    private static bool Has(IEnumerable<Modifier> modifiers, ModifierKind kind) => modifiers.Any(modifier => modifier.Kind == kind);
}
