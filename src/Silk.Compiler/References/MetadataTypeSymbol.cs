using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A type declared in a referenced assembly. Its members are read from metadata when they are
/// first asked for.
/// </summary>
internal sealed class MetadataTypeSymbol : NamedTypeSymbol
{
    /// <summary>
    /// The message of the <c>[Obsolete]</c> that C# puts on a <c>ref struct</c> whose author did not mark it.
    /// </summary>
    private const string RefStructNotice = "Types with embedded references are not supported in this version of your compiler.";

    private readonly ReferenceSet _references;
    private readonly TypeDefinitionHandle _handle;
    private readonly Dictionary<string, MetadataValueMember?> _valueMembers = [];
    private ImmutableArray<MetadataMethod> _methods;
    private LookupLevels? _lookupLevels;
    private Supertypes? _supertypes;

    private MetadataTypeSymbol(
        ReferenceSet references,
        ReferenceAssembly assembly,
        TypeDefinitionHandle handle,
        MetadataTypeSymbol? declaringType,
        string @namespace,
        string metadataName,
        int arity,
        Visibility visibility,
        bool isReadOnly)
        : base(@namespace, WithoutArity(metadataName), arity)
    {
        _references = references;
        _handle = handle;
        Assembly = assembly;
        DeclaringType = declaringType;
        MetadataName = metadataName;
        Visibility = visibility;
        IsReadOnly = isReadOnly;
    }

    /// <summary>
    /// Gets the assembly that declares the type.
    /// </summary>
    public ReferenceAssembly Assembly { get; }

    /// <inheritdoc/>
    /// <remarks>A nested type has the namespace of the type around it.</remarks>
    public override MetadataTypeSymbol? DeclaringType { get; }

    /// <summary>
    /// Gets the type's name in metadata, which for a generic type ends with its arity, such as <c>List`1</c>.
    /// </summary>
    public string MetadataName { get; }

    /// <inheritdoc/>
    public override TypeSymbol SilkType => (TypeSymbol?)CoreTypes.FindPrimitive(this) ?? this;

    /// <summary>
    /// Gets the name the type has in Silk, such as <c>Int</c> for <c>System.Int32</c>.
    /// </summary>
    public string SilkName => SilkType.Name;

    /// <inheritdoc/>
    public override bool IsValueType => Kind is MetadataTypeKind.Struct or MetadataTypeKind.Enum;

    /// <inheritdoc/>
    public override bool IsInterface => Kind == MetadataTypeKind.Interface;

    /// <inheritdoc/>
    public override bool IsEnum => Kind == MetadataTypeKind.Enum;

    /// <inheritdoc/>
    public override bool IsAbstract => Kind == MetadataTypeKind.AbstractClass;

    /// <inheritdoc/>
    public override bool IsFromSilk => Assembly.IsSilk;

    /// <summary>
    /// Gets what the type is declared as.
    /// </summary>
    public MetadataTypeKind Kind { get; private init; }

    /// <summary>
    /// Gets whether no type derives from this one, so that every object of it is of exactly this type.
    /// </summary>
    public bool IsSealed { get; private init; }

    /// <inheritdoc/>
    public override bool MayBeExtended => !IsSealed;

    /// <inheritdoc/>
    public override Visibility Visibility { get; }

    /// <inheritdoc/>
    public override bool CanBeNamed => Visibility is Visibility.Public or Visibility.Protected && DeclaringType is null or { CanBeNamed: true };

    /// <inheritdoc/>
    public override bool CanUse(NamedTypeSymbol other) => other.CanBeNamed;

    /// <summary>
    /// Gets whether every program can use the type: it is <c>public</c>, and so are the types that it is nested in.
    /// </summary>
    public bool IsPublicType => Visibility == Visibility.Public && DeclaringType is null or { IsPublicType: true };

    /// <inheritdoc/>
    /// <remarks>C# marks it <c>readonly</c>.</remarks>
    public override bool IsReadOnly { get; }

    /// <summary>
    /// Gets whether the type itself declares members that are <c>required</c> in C#.
    /// </summary>
    public bool HasRequiredMembers { get; private init; }

    /// <summary>
    /// Gets why no value of the type can be used, or <see langword="null"/> if it can.
    /// </summary>
    public MemberObstacle? Obstacle { get; private init; }

    /// <summary>
    /// Gets the obstacle of every member of the type, <see cref="MemberObstacle.UnknownFeature"/>
    /// when the type, a type around it, or its assembly requires a compiler feature that this
    /// compiler does not know, and otherwise <see langword="null"/>.
    /// </summary>
    public MemberObstacle? UnknownFeatureObstacle { get; private init; }

    /// <summary>
    /// Gets the annotation of the types in the signatures of the members that have none of their own.
    /// </summary>
    public Lazy<byte?> NullableContext => field ??= new(() => Assembly.Read(reader => NullableAnnotations.FindContext(reader, _handle)));

    /// <summary>
    /// Gets whether the type's members have been read from its assembly.
    /// </summary>
    public bool HasReadMembers => !_methods.IsDefault;

    /// <summary>
    /// Gets the type's public methods and constructors, in metadata order, including those that
    /// a program cannot use (see <see cref="MetadataFunction.Obstacle"/>). In an interface of a Silk assembly, those that
    /// override others are the last (see <see cref="Overrides"/>).
    /// </summary>
    public ImmutableArray<MetadataMethod> Methods
    {
        get
        {
            if (_methods.IsDefault)
                _methods = Assembly.IsSilk ? [.. DeclaredMethods.Where(static method => !InterfaceOverrides.IsBody(method)), .. Overrides.Methods] : DeclaredMethods;
            return _methods;
        }
    }

    /// <summary>
    /// Gets the public methods and constructors that the metadata has, whatever they are for.
    /// </summary>
    private ImmutableArray<MetadataMethod> DeclaredMethods
    {
        get
        {
            if (field.IsDefault)
                field = Assembly.Read(reader => ReadMethods(reader, IsPublic));
            return field;
        }
    }

    /// <summary>
    /// Gets whether this is an interface that Silk emitted, whose overrides and explicit implementations are members as those of
    /// the program are. No program can name what an interface of another assembly declares explicitly.
    /// </summary>
    public bool IsSilkInterface => Kind == MetadataTypeKind.Interface && Assembly.IsSilk;

    /// <summary>
    /// Gets the members of an interface of a Silk assembly that override or explicitly implement those of others. A type of any
    /// other kind has none.
    /// </summary>
    private InterfaceOverrides Overrides
        => field ??= IsSilkInterface ? InterfaceOverrides.Find(this, [.. DeclaredMethods, .. InaccessibleMethods]) : InterfaceOverrides.None;

    /// <inheritdoc/>
    public override IEnumerable<MemberSymbol> ExplicitMembers => field ??= FindExplicitMembers();

    private ImmutableArray<MemberSymbol> FindExplicitMembers()
        => IsSilkInterface ? Overrides.ExplicitMembers
            : InheritedInterfaces.IsEmpty ? []
            : InterfaceOverrides.FindExplicitInClass(this, [.. DeclaredMethods, .. InaccessibleMethods]);

    /// <summary>
    /// Gets the <see cref="ExplicitMembers"/> of this class or struct and of those that it extends, up to the first that is not
    /// from Silk.
    /// </summary>
    public IEnumerable<MemberSymbol> InheritedExplicitMembers => SilkClasses.SelectMany(static declaring => declaring.ExplicitMembers);

    /// <summary>
    /// Finds the explicit implementation that this class or struct of a Silk assembly, or the closest one that it extends, has
    /// for <paramref name="member"/>, one of an interface.
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="shared">Those that .NET cannot implement apart from it, and itself.</param>
    /// <returns>The implementation, or <see langword="null"/> if there is none, or if a public member of a closer class implements it again.</returns>
    public MemberSymbol? FindExplicitImplementation(MemberSymbol member, ImmutableArray<MemberSymbol> shared)
    {
        foreach (var declaring in SilkClasses)
        {
            // The one for the member itself comes first.
            var implementing = declaring.ExplicitMembers.Where(own => own.Implemented.Any(shared.Contains)).ToList();
            if ((implementing.Find(own => own.Implemented.Contains(member)) ?? implementing.FirstOrDefault()) is { } found)
                return found;
            if (declaring.HasPublicMemberFor(shared))
                return null;
        }

        return null;
    }

    /// <summary>
    /// Gets whether .NET takes a public member of this class itself for one of <paramref name="members"/>, those of interfaces.
    /// </summary>
    public bool HasPublicMemberFor(ImmutableArray<MemberSymbol> members) => members.SelectMany(MetadataMethod.SlotsOf).Any(HasPublicMemberFor);

    /// <summary>
    /// Gets whether .NET takes a public member of this class itself for <paramref name="slot"/>, a method or accessor of an
    /// interface. The metadata of a Silk class lists every interface that it implements again. One that only another listed
    /// interface extends keeps what the base class has for it.
    /// </summary>
    private bool HasPublicMemberFor(MetadataMethod slot)
        => !LeavingBridges.Contains(slot)
            && (ExplicitImplementations.Any(own => own.Overridden == slot)
                || Assembly.Read(ResolveInterfaces).Any(listed => listed.Type == slot.DeclaringType)
                    && Methods.Any(own => own is { IsVirtual: true, IsLeftOut: false } && MemberSignatures.HaveSameSlot(own, slot, LookupLevels)));

    /// <summary>
    /// Gets whether the metadata of this class or struct itself lists the interface of <paramref name="slot"/>, or one that extends it.
    /// </summary>
    private bool HasInterfaceOf(MetadataMethod slot) => Lists(slot.DeclaringType);

    /// <summary>
    /// Gets whether the metadata of this class or struct itself lists <paramref name="interface"/>, or one that extends it.
    /// </summary>
    private bool Lists(MetadataTypeSymbol @interface)
        => Assembly.Read(ResolveInterfaces).Any(listed => listed.Type == @interface || listed.Type?.ExtendedInterfaces.Contains(@interface) is true);

    /// <inheritdoc/>
    public override IEnumerable<MemberSymbol> InstanceMembers
        => Methods.Where(static method => method is { IsStatic: false, IsSpecialName: false }).Concat<MemberSymbol>(Properties);

    /// <inheritdoc/>
    public override IEnumerable<string> NamesOfMembers => Overrides.Properties.Select(static property => property.Name).Concat(Assembly.Read(reader =>
    {
        var definition = reader.GetTypeDefinition(_handle);
        return (string[])
        [
            .. definition.GetProperties().Select(handle => reader.GetString(reader.GetPropertyDefinition(handle).Name)),
            .. definition.GetFields().Select(handle => reader.GetString(reader.GetFieldDefinition(handle).Name)),
            .. definition.GetMethods()
                .Select(reader.GetMethodDefinition)
                .Where(static method => !method.Attributes.HasFlag(MethodAttributes.SpecialName))
                .Select(method => reader.GetString(method.Name)),
            .. definition.GetNestedTypes().Select(handle => WithoutArity(reader.GetString(reader.GetTypeDefinition(handle).Name))),
        ];
    }));

    /// <summary>
    /// Gets the methods and constructors of the type that only the subclasses in another assembly can call:
    /// the <c>protected</c> ones, in metadata order.
    /// </summary>
    public ImmutableArray<MetadataMethod> ProtectedMethods
    {
        get
        {
            if (field.IsDefault)
                field = Assembly.Read(reader => ReadMethods(reader, static method => IsProtectedAccess(method.Attributes)));
            return field;
        }
    }

    /// <summary>
    /// Gets the methods that only the assembly of the type can call, or only the type itself. No program can use them, but one
    /// of an interface that is abstract needs an implementation.
    /// </summary>
    public ImmutableArray<MetadataMethod> InaccessibleMethods
    {
        get
        {
            if (field.IsDefault)
                field = Assembly.Read(reader => ReadMethods(reader, static method => !IsPublic(method) && !IsProtectedAccess(method.Attributes)));
            return field;
        }
    }

    /// <summary>
    /// Gets the constructors that the constructor of a subclass in another assembly can call, in metadata order.
    /// </summary>
    public ImmutableArray<MetadataMethod> ConstructorsForSubclasses =>
    [
        .. Methods.Concat(ProtectedMethods)
            .Where(static method => method.IsConstructor)
            .OrderBy(static constructor => MetadataTokens.GetRowNumber(constructor.Handle)),
    ];

    /// <summary>
    /// Gets the abstract members that a class which extends this one must implement: those that the class,
    /// or one that it derives from, declares and that no class between them overrides. For an interface they are its own,
    /// without those of the interfaces that it extends.
    /// </summary>
    public ImmutableArray<AbstractMember> AbstractMembers
    {
        get
        {
            if (field.IsDefault)
                field = Kind is MetadataTypeKind.AbstractClass or MetadataTypeKind.Interface ? FindAbstractMembers() : [];
            return field;
        }
    }

    /// <summary>
    /// Gets whether this is a C# record that is <c>abstract</c>. It has an abstract method that copies the object, and only C# can
    /// give a method that name, in another record.
    /// </summary>
    public bool IsAbstractRecord => AbstractMembers.Any(static member => member.Name == "<Clone>$");

    /// <summary>
    /// Gets the methods and properties that the compiler added to this class and to those that it extends for the members of
    /// interfaces that they leave out (see <see cref="MetadataMethod.IsLeftOut"/>), the closest first, as far as no class between
    /// overrides them with a member that a program can name.
    /// </summary>
    public ImmutableArray<MemberSymbol> LeftOutMembers
    {
        get
        {
            if (field.IsDefault)
                field = Kind != MetadataTypeKind.Interface ? FindLeftOutMembers() : [];
            return field;
        }
    }

    /// <summary>
    /// Gets the methods and accessors of the <see cref="LeftOutMembers"/>, and of those like them that a class between overrides.
    /// The runtime still finds these by their names and signatures, and the override can have a more specific type.
    /// </summary>
    public IEnumerable<MetadataMethod> LeftOutMethods => Kind == MetadataTypeKind.Interface ? []
        : LookupLevels.Types.SelectMany(static level => level).SelectMany(static type => type.Methods).Where(static method => method.IsLeftOut);

    /// <summary>
    /// Finds the method or accessor of a class that this one extends whose place <paramref name="leftOut"/> takes, one of the
    /// <see cref="LeftOutMembers"/> or its accessor: the class of that, or of one that it overrides, has a bridge from there.
    /// </summary>
    /// <returns>
    /// The method, with whether the bridge still counts because no class further in has another one, or
    /// <see langword="null"/> if there is none, or if it has a closer bridge to another one of the <see cref="LeftOutMembers"/>.
    /// </returns>
    public (MetadataMethod Method, bool IsLed)? FindReplacedBy(MetadataMethod leftOut)
    {
        ImmutableArray<MetadataTypeSymbol> classes = [.. LookupLevels.Types.SelectMany(static level => level)];
        foreach (var declaring in WithOverridden(leftOut).Where(static method => method.IsLeftOut).Select(static method => method.DeclaringType))
        {
            // Those that the method overrides itself have bridges to it, so it is the one of the closest class.
            if (declaring.ExplicitImplementations.Select(static own => own.Overridden)
                .Where(method => !method.DeclaringType.IsInterface && !method.IsLeftOut && IsLike(method))
                .MinBy(method => classes.IndexOf(method.DeclaringType)) is not { } replaced)
            {
                continue;
            }

            ImmutableArray<MetadataTypeSymbol> closer = [.. classes.TakeWhile(type => type != declaring)];
            if (closer.Any(type => HasBridge(type) && type.Methods.Any(own => own.IsLeftOut && IsLike(own))))
                return null;
            return (replaced, !closer.Any(HasBridge));

            bool HasBridge(MetadataTypeSymbol type) => type.ExplicitImplementations.Any(own => own.Overridden == replaced);
        }

        return null;

        bool IsLike(MetadataMethod other) => other.IsSpecialName == leftOut.IsSpecialName && HaveSameParameters(other, leftOut);
    }

    /// <summary>
    /// Gets the interfaces with a member that this class, or one that it extends, of a Silk assembly leaves to its subclasses,
    /// and that every program can name which can name the class. A subclass has them as one in the assembly of the class does.
    /// </summary>
    public ImmutableArray<MetadataTypeSymbol> LeftOutInterfaces
    {
        get
        {
            if (field.IsDefault)
                field = Kind == MetadataTypeKind.AbstractClass ? FindLeftOutInterfaces() : [];
            return field;
        }
    }

    /// <summary>
    /// Gets whether <paramref name="member"/>, one of the <see cref="LeftOutMembers"/>, is still abstract in this class, so that
    /// a class which extends it overrides that. A class can also have a default of an interface for it, or an explicit
    /// implementation, and then the member is none of the class.
    /// </summary>
    public bool StillLeavesOut(MemberSymbol member) => AbstractMembers.Any(own => own.Symbol == member);

    /// <summary>
    /// Gets the interfaces that a subclass in a program has from this class: <see cref="AllInterfaces"/>, and the
    /// <see cref="LeftOutInterfaces"/>, because one that is not from Silk can extend an abstract one that is.
    /// </summary>
    public ImmutableArray<MetadataTypeSymbol> InterfacesOfSubclasses
    {
        get
        {
            if (field.IsDefault)
                field = LeftOutInterfaces.IsEmpty ? InheritedInterfaces : [.. Supertypes.Types.Where(type => InheritedInterfaces.Contains(type) || LeftOutInterfaces.Contains(type))];
            return field;
        }
    }

    /// <summary>
    /// Gets the interfaces that this one, an interface, extends, directly or not. A constructed one is there as its generic
    /// definition.
    /// </summary>
    public ImmutableArray<MetadataTypeSymbol> ExtendedInterfaces => Kind == MetadataTypeKind.Interface ? LookupLevels.Types[LookupLevels.ExtendedInterfaces] : [];

    /// <inheritdoc/>
    /// <remarks>
    /// Those of a class or struct are the ones that it and its base classes list, with all that these extend, up to the first
    /// class that is not from Silk, because C# lets no type inherit the members. Those that other assemblies
    /// cannot use are there too (see <see cref="CanBeNamed"/>), because they can override members of the others.
    /// <see cref="Supertypes"/> has all.
    /// </remarks>
    public override IEnumerable<NamedTypeSymbol> AllInterfaces => IsInterface ? ExtendedInterfaces : InheritedInterfaces;

    private ImmutableArray<MetadataTypeSymbol> InheritedInterfaces
    {
        get
        {
            if (field.IsDefault)
            {
                HashSet<MetadataTypeSymbol> listed = [.. SilkClasses.SelectMany(static declaring => declaring.ListedInterfaces)];
                field = listed.Count == 0 ? [] : [.. Supertypes.Types.Where(listed.Contains)];
            }

            return field;
        }
    }

    /// <summary>
    /// Gets the interfaces that this class or struct of a Silk assembly lists in the source or implements again, with those that
    /// they extend.
    /// </summary>
    public IEnumerable<MetadataTypeSymbol> ListedInterfaces => ReadListedInterfaces().Select(static listed => listed.Type);

    /// <summary>
    /// Gets the <see cref="ListedInterfaces"/> in the order of the metadata, which is that of the source, each with whether the
    /// source lists it or one that extends it.
    /// </summary>
    private IEnumerable<(MetadataTypeSymbol Type, bool IsInSource)> ReadListedInterfaces()
    {
        foreach (var (type, isInSource) in Assembly.Read(ReadInterfaces))
        {
            if (type is null)
                continue;

            foreach (var listed in type.ExtendedInterfaces.Prepend(type))
                yield return (listed, isInSource);
        }

        List<(MetadataTypeSymbol? Type, bool IsInSource)> ReadInterfaces(MetadataReader reader)
            => [.. reader.GetTypeDefinition(_handle).GetInterfaceImplementations()
                .Select(reader.GetInterfaceImplementation)
                .Select(row => (Resolve(reader, row.Interface).Type, !MetadataAttributes.HasCompilerGenerated(reader, row.GetCustomAttributes())))];
    }

    /// <summary>
    /// Gets the closest of this class and those that it extends that is not from Silk, or <see langword="null"/> if there is none.
    /// </summary>
    public MetadataTypeSymbol? ClosestOutsideSilk => LookupLevels.Types.SelectMany(static level => level).FirstOrDefault(static type => !type.Assembly.IsSilk);

    /// <summary>
    /// Gets the .NET type that gives a value of <paramref name="type"/> what it has from another assembly, such as its indexers
    /// and operators: the type itself, or the .NET class that a class of the program extends, directly or not.
    /// </summary>
    public static MetadataTypeSymbol? PartOf(TypeSymbol type) => type as MetadataTypeSymbol ?? (type as ClassSymbol)?.DotNetBaseClass;

    /// <summary>
    /// Finds the closest one of <paramref name="type"/> and its base classes that is not from Silk, or returns <see langword="null"/> if
    /// there is none.
    /// </summary>
    public static MetadataTypeSymbol? FindOutsideSilk(NamedTypeSymbol type) => PartOf(type)?.ClosestOutsideSilk;

    /// <inheritdoc/>
    public override IEnumerable<NamedTypeSymbol> InterfacesOfObject => IsInterface ? AllInterfaces.Prepend(this) : AllInterfaces;

    /// <inheritdoc/>
    public override NamedTypeSymbol? BaseClass => SilkClasses.Skip(1).FirstOrDefault();

    /// <summary>
    /// Gets this class or struct and the classes that it extends, innermost first, up to the first that is not from Silk.
    /// </summary>
    public IEnumerable<MetadataTypeSymbol> SilkClasses
        => Kind == MetadataTypeKind.Interface ? [] : LookupLevels.Types.SelectMany(static level => level).TakeWhile(static type => type.Assembly.IsSilk);

    /// <summary>
    /// Gets the public properties that the type itself declares and that are used on an object, in metadata order, without
    /// the indexers.
    /// </summary>
    public ImmutableArray<MetadataProperty> Properties
    {
        get
        {
            if (field.IsDefault)
                field = [.. ReadProperties(static access => access == MethodAttributes.Public).Where(static property => !property.IsStatic)];
            return field;
        }
    }

    /// <summary>
    /// Gets every property and indexer that the type itself declares and that a type of another assembly can use, also the
    /// static ones, but not the explicit implementations.
    /// </summary>
    private ImmutableArray<MetadataProperty> AccessibleProperties
    {
        get
        {
            if (field.IsDefault)
            {
                field =
                [
                    .. ReadProperties(static access => access == MethodAttributes.Public || IsProtectedAccess(access)),
                    .. Indexers.Concat(ProtectedIndexers).Select(static indexer => indexer.Property),
                ];
            }

            return field;
        }
    }

    /// <summary>
    /// Gets the methods and accessors of interfaces that the type itself declares explicitly, as C# does in
    /// <c>string IBase.F() => "";</c>, and that no program can name. A class implements them. An interface that extends the
    /// other gives them another body, or takes their body away. In a class they can also be methods and accessors of a base
    /// class, which it overrides with a method of another name.
    /// </summary>
    /// <remarks>
    /// The methods that a class of Silk has for a member that it leaves to its subclasses or to a default are not among them
    /// (see <see cref="MethodSymbol.LeavingSuffix"/> and <see cref="MethodSymbol.ListedSuffix"/>).
    /// </remarks>
    public ImmutableArray<(MetadataMethod Overridden, bool IsAbstract)> ExplicitImplementations
    {
        get
        {
            if (field.IsDefault)
                field = Assembly.Read(reader => ReadMethodImplementations(reader, body => !IsLeaving(reader, body) && !IsListed(reader, body)));
            return field;
        }
    }

    /// <summary>
    /// Gets the methods and accessors of interfaces for which this class of a Silk assembly only has a bridge to what it leaves
    /// to its subclasses, or to what it inherits (see <see cref="MethodSymbol.LeavingSuffix"/>).
    /// </summary>
    private ImmutableArray<MetadataMethod> LeavingBridges
    {
        get
        {
            if (field.IsDefault)
                field = FindBridges(IsLeaving);
            return field;
        }
    }

    /// <summary>
    /// Gets the methods and accessors of interfaces that this class of a Silk assembly lists, but for which it only has a bridge
    /// to what it inherits (see <see cref="MethodSymbol.ListedSuffix"/>).
    /// </summary>
    private ImmutableArray<MetadataMethod> ListedBridges
    {
        get
        {
            if (field.IsDefault)
                field = FindBridges(IsListed);
            return field;
        }
    }

    /// <summary>
    /// Gets the methods and accessors of interfaces for which this class, or one that it extends, has a bridge to a default or
    /// an explicit implementation that it inherits. The runtime keeps the bridge in a subclass, whatever default that has. A bridge
    /// to what this class leaves to its subclasses is none of them.
    /// </summary>
    public IEnumerable<MetadataMethod> InheritedBridges
        => LookupLevels.Types
            .SelectMany(static level => level)
            .SelectMany(static declaring => declaring.LeavingBridges.Concat(declaring.ListedBridges))
            .Where(method => !LeavesToSubclasses(method));

    private ImmutableArray<MetadataMethod> FindBridges(Func<MetadataReader, MethodDefinition, bool> isIncluded)
        => Assembly.IsSilk ? [.. Assembly.Read(reader => ReadMethodImplementations(reader, body => isIncluded(reader, body))).Select(static own => own.Overridden)] : [];

    /// <summary>
    /// Gets whether this class, or one that it extends, implements <paramref name="slot"/>, a method or accessor of an
    /// interface, itself. A public method that says something else about null does not implement it, unless the class that has the
    /// interface is not from Silk (see <see cref="DiffersInNull(MetadataMethod)"/>). This class may also leave one with a body to
    /// the interface, and an abstract class one without to its subclasses (see <see cref="LeavesOut"/>). No class of a library has
    /// an interface of the program, so the answer for a method of one is always <see langword="false"/>.
    /// </summary>
    public bool Implements(FunctionSymbol slot)
    {
        if (slot is not MetadataMethod method || !Supertypes.Types.Contains(method.DeclaringType))
            return false;

        // A public method implements it only for a class that lists the interface and is, or extends, the declaring one.
        var (isListed, isLeft) = (false, false);
        foreach (var declaring in LookupLevels.Types.SelectMany(static level => level))
        {
            // The bridge runs, so a class that lists the interface does not make the runtime take a public method.
            if (declaring.LeavingBridges.Contains(method))
            {
                isLeft = true;
                continue;
            }

            isListed |= declaring.HasInterfaceOf(method);
            // The bridge of a class further in leads past this body, such as to its own abstract member.
            if (declaring.ExplicitImplementations.Any(own => own.Overridden == method))
                return !isLeft && !DiffersInNull(method);
            if (isListed
                && declaring.Methods.Any(own => own is { IsVirtual: true, IsLeftOut: false } && MemberSignatures.HaveSameSlot(own, method, LookupLevels))
                && (declaring.Assembly.IsSilk || !HasSilkMemberFor(method)))
            {
                return !IsTooGeneral(method, declaring) && !DiffersInNull(method);
            }
        }

        // Otherwise it must, unless one of its interfaces has a body.
        return method.IsAbstract
            && !LeavesOut(method)
            && !Supertypes.Types.Any(type
                => type.Kind == MetadataTypeKind.Interface && type.ExplicitImplementations.Any(own => own.Overridden == method && !own.IsAbstract));
    }

    /// <summary>
    /// Gets whether this class, one that is not from Silk, runs <paramref name="implementation"/>, a public method or accessor
    /// of it, for <paramref name="slot"/>, one of an interface that it <see cref="Implements"/>, and not one that it declares
    /// explicitly, unless that one only calls the public one. It runs nothing of the program.
    /// </summary>
    public bool Runs(FunctionSymbol implementation, FunctionSymbol slot) => FindRun(implementation, slot) is not null;

    /// <summary>Gets whether this class <see cref="Runs"/> <paramref name="implementation"/>, and in a subclass what overrides it.</summary>
    public bool RunsOverrideOf(FunctionSymbol implementation, FunctionSymbol slot) => FindRun(implementation, slot) is { IsVirtual: true };

    private (MetadataMethod Method, bool IsVirtual)? FindRun(FunctionSymbol implementation, FunctionSymbol slot)
    {
        return (implementation, slot) is (MetadataMethod own, MetadataMethod method)
            && FindPublicRunFor(method) is { } run
            && (AreSame(own, run.Method) || AreSame(FindClosest(own), run.Method)) ? run : null;

        static bool AreSame(MetadataMethod first, MetadataMethod second) => first.DeclaringType == second.DeclaringType && first.Handle == second.Handle;
    }

    /// <summary>
    /// Finds what the runtime runs for <paramref name="method"/>, a method or accessor of an interface that this class has: the
    /// method that it finds, the one that this only calls if it is a bridge, and so on. Each stands for what overrides it.
    /// </summary>
    /// <returns>
    /// The methods in the order of their calls. There is none if no class has any, so that the runtime looks again in a subclass
    /// of an abstract one.
    /// </returns>
    public ImmutableArray<MetadataMethod> FindRunFor(MetadataMethod method)
    {
        ImmutableArray<MetadataTypeSymbol> classes = [.. LookupLevels.Types.SelectMany(static level => level)];
        List<MetadataMethod> run = [];
        for (var i = classes.Length - 1; i >= 0; i--)
        {
            var declaring = classes[i];
            if (declaring.FindBodyOf(method) is { } body)
            {
                run.Clear();
                Add(body);
            }
            else if ((declaring.HasInterfaceOf(method) ? classes.Skip(i).TakeWhile(type => type.FindBodyOf(method) is null) : run.Count == 0 && declaring.IsBelowAbstractWith(method.DeclaringType) ? [declaring] : [])
                    .SelectMany(static type => type.Methods)
                    .FirstOrDefault(own => own.IsVirtual && MemberSignatures.HaveSameSlot(own, method, LookupLevels)) is { } match)
            {
                run = [match];
            }
            else if (run.FindIndex(called => FindBodyLike(declaring, called) is not null) is >= 0 and var index)
            {
                run.RemoveRange(index + 1, run.Count - index - 1);
                Add(FindBodyLike(declaring, run[index])!);
            }
        }

        return [.. run];

        MetadataMethod? FindBodyLike(MetadataTypeSymbol declaring, MetadataMethod called)
            => declaring.ExplicitImplementations.Select(static own => own.Overridden)
                .FirstOrDefault(overridden => !overridden.DeclaringType.IsInterface && RunTheSame(overridden, called)) is { } overridden
                    ? declaring.FindBodyOf(overridden)
                    : null;

        void Add(MetadataMethod body)
        {
            run.Add(body);
            if (FindOnlyCalled(body) is (var called, IsVirtual: true) && !called.DeclaringType.IsInterface)
                run.Add(called);
        }
    }

    /// <summary>
    /// Finds the public method or accessor that <see cref="FindRunFor"/> ends with for <paramref name="method"/>, or that this only
    /// calls, also through others that are not public.
    /// </summary>
    /// <returns>
    /// The method that runs, and whether an override of it in a subclass would run instead. It is <see langword="null"/> if none is public.
    /// </returns>
    public (MetadataMethod Method, bool IsVirtual)? FindPublicRunFor(MetadataMethod method)
    {
        if (FindRunFor(method) is not [.., var last])
            return null;

        var (run, isVirtual) = (FindClosest(last), true);
        // Methods can call one another without end.
        HashSet<MetadataMethod> passed = [];
        while (run.Visibility != Visibility.Public)
        {
            if (!passed.Add(run) || FindOnlyCalled(run) is not ({ IsStatic: false, DeclaringType.IsInterface: false } called, var isCalledVirtually))
                return null;

            (run, isVirtual) = (isCalledVirtually ? FindClosest(called) : called, isCalledVirtually);
        }

        return (run, isVirtual);
    }

    /// <summary>
    /// Finds the closest override of <paramref name="method"/>, which the runtime runs for it on an object of this class. Without
    /// one, it is the method itself.
    /// </summary>
    private MetadataMethod FindClosest(MetadataMethod method)
        => LookupLevels.Types.SelectMany(static level => level)
            .SelectMany(static type => type.Methods.Concat(type.ProtectedMethods).Concat(type.InaccessibleMethods))
            .FirstOrDefault(own => own.Name == method.Name && RunTheSame(own, method)) ?? method;

    /// <summary>
    /// Finds the method that <paramref name="body"/>, a method of this class or of one that it extends, only calls with its own
    /// parameters, and whether that call runs what overrides it. The C# compiler emits such a method where .NET would not match
    /// the inherited method that implements one of an interface. A method of a reference assembly has no code to tell.
    /// </summary>
    private static (MetadataMethod Method, bool IsVirtual)? FindOnlyCalled(MetadataMethod body)
    {
        var assembly = body.DeclaringType.Assembly;
        // A debug build adds instructions that do nothing, and returns the result by way of a local.
        var code = new ReadOnlySpan<byte>(assembly.ReadBody(body.Handle)).TrimStart((byte)ILOpCode.Nop);
        // The object comes first.
        for (var i = 0; i <= body.Parameters.Count; i++)
        {
            ReadOnlySpan<byte> load = i < 4 ? [(byte)((byte)ILOpCode.Ldarg_0 + i)] : [(byte)ILOpCode.Ldarg_s, (byte)i];
            if (!code.StartsWith(load))
                return null;
            code = code[load.Length..];
        }

        // F# emits the prefix 'tail.' in a release build.
        if (code is [0xFE, 0x14, ..])
            code = code[2..];

        if (code is not [(byte)ILOpCode.Call or (byte)ILOpCode.Callvirt, _, _, _, _, .. var rest]
            || rest.TrimStart((byte)ILOpCode.Nop) is not ([(byte)ILOpCode.Ret] or [(byte)ILOpCode.Stloc_0, (byte)ILOpCode.Br_s, 0, (byte)ILOpCode.Ldloc_0, (byte)ILOpCode.Ret]))
        {
            return null;
        }

        var token = BinaryPrimitives.ReadInt32LittleEndian(code[1..]);
        if ((TableIndex)(token >>> 24) is not (TableIndex.MethodDef or TableIndex.MemberRef))
            return null;

        // Without 'callvirt', it is the method itself and none that overrides it, as in 'base.F()'.
        var isVirtual = code[0] == (byte)ILOpCode.Callvirt;
        return assembly.Read(reader => body.DeclaringType.FindDeclaration(reader, MetadataTokens.EntityHandle(token))) is { } called ? (called, isVirtual) : null;
    }

    /// <summary>
    /// Gets whether the runtime does not look for what runs for <paramref name="slot"/>, a method or accessor of an interface,
    /// in a class that extends this one and does not list the interface: a class <see cref="Implements"/> it, or has a bridge
    /// to what it inherits. The runtime does not know what a method says about null. No class here has a body for one of the
    /// program.
    /// </summary>
    /// <remarks>
    /// A method that is too general (see <see cref="IsTooGeneral"/>) does not count, although the runtime keeps it. A subclass that
    /// can be created must implement the member and its override anew, so it looks like one below a class without any method.
    /// </remarks>
    public bool HasBodyFor(FunctionSymbol slot)
        => slot is MetadataMethod method
            && (Implements(method)
                || DiffersInNull(method)
                || SilkClasses.Any(declaring => declaring.LeavingBridges.Contains(method) || declaring.ListedBridges.Contains(method)));

    /// <summary>
    /// Gets whether no class implements <paramref name="method"/>, an abstract method or accessor of an interface that this
    /// one has and for which no class has an explicit implementation. C# makes an abstract class declare such a member. Silk
    /// does not, but adds one itself where it can (see <see cref="MetadataMethod.IsLeftOut"/>).
    /// </summary>
    private bool LeavesOut(MetadataMethod method)
    {
        // A class of Silk cannot have an interface that requires a member which Silk cannot declare. The runtime
        // also takes a public virtual method of a class that does not list the interface, if it is below an abstract one, but
        // none whose signature needs the type arguments of its class.
        return Kind == MetadataTypeKind.AbstractClass
            && method.DeclarationObstacle is null
            && LookupLevels.Missing is null
            && !OverridesLeftOut(method)
            && !LookupLevels.Types.SelectMany(static level => level).Any(declaring
                => declaring.Methods.Any(own => own is { IsVirtual: true, IsLeftOut: false } && own.IsSpecialName == method.IsSpecialName && MemberSignatures.HaveSameSlot(own, method))
                    && !IsTooGeneral(method, declaring)
                    && (declaring.Assembly.IsSilk || !HasSilkMemberFor(method))
                    && !DiffersInNull(method));
    }

    /// <summary>
    /// Gets whether the first class of Silk that lists the interface of <paramref name="method"/> has a member like
    /// <paramref name="method"/>, or the property that it is an accessor of, or inherits one from another class of Silk. That
    /// comes before those of the classes that are not from Silk, also if it does not implement the interface member.
    /// </summary>
    private bool HasSilkMemberFor(MetadataMethod method)
    {
        var property = method.Property;
        // Its subclasses keep what it implements the interface member with.
        var first = SilkClasses.LastOrDefault(declaring => declaring.HasInterfaceOf(method));
        return first?.SilkClasses.Any(HasMemberLike) is true;

        bool HasMemberLike(MetadataTypeSymbol declaring)
            => property is not null
                ? declaring.FindValueMember(property.Name) is MetadataProperty { IsVisibleToDerivedTypes: true, IsStatic: false, IsLeftOut: false }
                : declaring.Methods.Concat(declaring.ProtectedMethods)
                    .Any(own => own is { IsStatic: false, IsSpecialName: false, IsLeftOut: false } && own.Name == method.Name && HaveSameParameters(own, method));
    }

    /// <summary>
    /// Gets whether a public member of <paramref name="declaring"/>, this class or one that it extends, does not implement
    /// <paramref name="method"/>, one of an interface, in this class although it has the signature: a Silk interface overrides the
    /// method with a more specific type, such as one that is never null, and one member implements both. One of a
    /// class that is not from Silk implements both all the same if another compiler has checked that (see
    /// <see cref="IsCheckedOutsideSilk"/>).
    /// </summary>
    private bool IsTooGeneral(MetadataMethod method, MetadataTypeSymbol declaring)
        => Supertypes.Types.Where(type => type.IsSilkInterface && (declaring.Assembly.IsSilk || !IsCheckedOutsideSilk(type)))
            .SelectMany(static type => type.InstanceMembers)
            .SelectMany(static member => member is MetadataProperty property ? new[] { property.Getter?.Method, property.Setter?.Method } : [(MetadataMethod)member])
            .OfType<MetadataMethod>()
            .Any(other => other.CalledThrough.Contains(method)
                && (other.ReturnType.DotNetType != method.ReturnType.DotNetType
                    || other.IsNeverNull && FindDifferingInNull(method, other.DeclaringType, isNeverNull: true) is not null));

    /// <summary>
    /// Gets whether the method that the runtime runs for <paramref name="method"/>, one of an interface, says something else about
    /// null, so that this class does not implement it (see <see cref="FindDifferingInNull"/>).
    /// </summary>
    public bool DiffersInNull(MetadataMethod method) => FindDifferingInNull(method, method.DeclaringType, method.IsNeverNull) is not null;

    /// <summary>
    /// Finds the method because of which this class does not implement a member of <paramref name="promising"/>, which is the
    /// interface of <paramref name="method"/> itself or one that overrides that method. The runtime runs it for
    /// <paramref name="method"/> on an object of this class: a public method, an explicit implementation, or the method that this
    /// only calls. It says that it may return null although the member <paramref name="isNeverNull"/>, something else about the
    /// elements of an array, or something else about a variable that it sets (see
    /// <see cref="MetadataMethod.DiffersInVariables"/>). A class that is not from Silk and has <paramref name="promising"/> itself
    /// implements the member all the same.
    /// </summary>
    /// <returns>The method, which a subclass may override with one that is never null, or <see langword="null"/> if there is none.</returns>
    public MetadataMethod? FindDifferingInNull(MetadataMethod method, NamedTypeSymbol promising, bool isNeverNull)
    {
        ImmutableArray<MetadataTypeSymbol> classes = [.. LookupLevels.Types.SelectMany(static level => level)];
        if (promising is MetadataTypeSymbol dotNet && classes.Any(declaring => !declaring.Assembly.IsSilk && IsImplementedIn(declaring, dotNet)))
            return null;

        if (!Supertypes.Types.Contains(method.DeclaringType))
            return FindTakenFor(method) is var (taken, _) && FindDerivedOverride(taken) is var run && PublicDiffers(run) ? run : null;

        // As in 'Implements', a public method runs for an interface that this class has only if the class that lists the
        // interface is, or extends, the declaring one. One of Silk that lists it again keeps what a base class which is not from
        // Silk has for it.
        var isListed = false;
        foreach (var (i, declaring) in classes.Index())
        {
            var lists = declaring.HasInterfaceOf(method);
            if (declaring.ExplicitImplementations.Any(own => own.Overridden == method))
                return declaring.FindBodyOf(method) is { } body ? FindDiffering(body) : null;
            if ((isListed || lists) && declaring.Methods.FirstOrDefault(own => own is { IsVirtual: true, IsLeftOut: false } && MemberSignatures.HaveSameSlot(own, method, LookupLevels)) is { } match)
                return FindClosest(match) is var closest && PublicDiffers(closest) ? closest : null;

            isListed |= lists && !(declaring.Assembly.IsSilk && classes.Skip(i + 1).Any(type => !type.Assembly.IsSilk && type.Implements(method)));
        }

        return null;

        // If an implementation only calls another method, what that method says decides, but only where the implementation itself may
        // return null or was added by the compiler. That of a generic type which is no base class decides nothing, because the type
        // arguments, which can say that it returns null, are not known. One that a Silk program declares says itself what it returns.
        MetadataMethod? FindDiffering(MetadataMethod body)
        {
            var isDeclaredInSilk = body.DeclaringType.Assembly.IsSilk && !body.IsGeneratedBySilk;
            if (isDeclaredInSilk || FindOnlyCalled(body) is not var (called, isVirtual) || (called.DeclaringType.Arity > 0 && !classes.Contains(called.DeclaringType)))
                return Differs(body) ? body : null;

            var run = isVirtual ? FindClosest(called) : called;
            var differs = IsAdded(body, called)
                ? PublicDiffers(run)
                : Differs(body) && Differs(run);
            return differs ? run : null;
        }

        bool Differs(MetadataMethod own)
            => isNeverNull && own.MayReturnNullFor(method, ValueTypeOf(own)) || ValueTypeOf(own).DiffersInElements(method.AnnotatedValueType);

        // No null that an explicit implementation takes comes back from a member of the class.
        bool PublicDiffers(MetadataMethod own)
            => Differs(own) || own.DiffersInVariables(method, AnnotatedTypeArgumentsOf(own.DeclaringType));

        // C# adds a method that calls one of a base class where .NET would not match that: in another assembly, and not virtual. It
        // says about null what the interface says, and unlike a written accessor, it has no special name. So does a bridge of Silk.
        bool IsAdded(MetadataMethod body, MetadataMethod called)
            => body.IsGeneratedBySilk
                || called.DeclaringType.Assembly != body.DeclaringType.Assembly
                    && !called.IsVirtual
                    && !body.IsSpecialName
                    && body.ReturnNullability == method.ReturnNullability
                    && called.Name == body.Name[(body.Name.LastIndexOf('.') + 1)..];

        bool Overrides(MetadataMethod own, MetadataMethod match) => own.IsOverride && HaveSameParameters(own, match) && RunTheSame(own, match);

        // An override with the same signature would have been taken itself. But one that returns a more derived type runs too.
        MetadataMethod FindDerivedOverride(MetadataMethod taken)
            => classes.SelectMany(static type => type.Methods)
                .First(own => own == taken || !MemberSignatures.HaveSameSlot(own, method, LookupLevels) && Overrides(own, taken));

        // An abstract class that only inherits it from one of Silk may leave the member to its subclasses. Unlike for
        // 'IsCheckedOutsideSilk', one that lists it again counts.
        static bool IsImplementedIn(MetadataTypeSymbol declaring, MetadataTypeSymbol @interface)
            => declaring.Lists(@interface) || declaring.Kind != MetadataTypeKind.AbstractClass && declaring.Supertypes.Types.Contains(@interface);
    }

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method of this class or of one that it extends, may return null where
    /// <paramref name="method"/>, one of an interface with the same signature, never does.
    /// </summary>
    public bool MayReturnNullUnlike(MetadataMethod own, MetadataMethod method) => method.IsNeverNull && own.MayReturnNullFor(method, ValueTypeOf(own));

    private AnnotatedType ValueTypeOf(MetadataMethod own) => own.AnnotatedValueType.WithNullsOf(AnnotatedTypeArgumentsOf(own.DeclaringType));

    /// <summary>
    /// Gets the type arguments that <paramref name="baseClass"/>, a class that this one extends, has here, with what the classes
    /// that name them say about null. There are none if it is not generic, or this class itself.
    /// </summary>
    private ImmutableArray<AnnotatedType> AnnotatedTypeArgumentsOf(MetadataTypeSymbol baseClass)
    {
        ImmutableArray<AnnotatedType> arguments = [];
        foreach (var type in LookupLevels.Types.SelectMany(static level => level).TakeWhile(type => type != baseClass))
            arguments = [.. type.BaseTypeArguments.Select(argument => argument.WithNullsOf(arguments))];
        return arguments;
    }

    // Those that this class itself names for its base class, which can have the type parameters of this one.
    private ImmutableArray<AnnotatedType> BaseTypeArguments
    {
        get
        {
            if (field.IsDefault)
            {
                field = Assembly.Read(reader => NullableAnnotations.OfBaseTypeArguments(
                    reader, reader.GetTypeDefinition(_handle), new SignatureTypeProvider(_references, Assembly), NullableContext));
            }

            return field;
        }
    }

    /// <summary>
    /// Gets whether this class is, or extends, one that is not from Silk and for which another compiler has checked that a member
    /// implements each one of <paramref name="interface"/>. It has checked nothing for an abstract class below one of Silk that
    /// has the interface too: the abstract members that this one leaves out (see <see cref="MetadataMethod.IsLeftOut"/>) are
    /// enough for it, also if the class lists the interface again.
    /// </summary>
    private bool IsCheckedOutsideSilk(MetadataTypeSymbol @interface)
        => LookupLevels.Types
            .SelectMany(static level => level)
            .Any(declaring => !declaring.Assembly.IsSilk
                && declaring.Supertypes.Types.Contains(@interface)
                && (declaring.Kind != MetadataTypeKind.AbstractClass
                    || !declaring.LookupLevels.Types.SelectMany(static level => level).Any(own => own.Assembly.IsSilk && own.Supertypes.Types.Contains(@interface))));

    /// <summary>
    /// Gets whether a class overrides the method that one of Silk which it extends has for <paramref name="method"/> (see
    /// <see cref="MetadataMethod.IsLeftOut"/>). A class of C# does so without listing the interface.
    /// </summary>
    private bool OverridesLeftOut(MetadataMethod method)
    {
        var isOverridden = false;
        foreach (var own in LookupLevels.Types.SelectMany(static level => level).SelectMany(static declaring => declaring.Methods))
        {
            if (own.Name != method.Name || own.IsSpecialName != method.IsSpecialName || !HaveSameParameters(own, method))
                continue;
            if (own.IsLeftOut)
                return isOverridden;

            isOverridden |= own.IsOverride;
        }

        return false;
    }

    /// <summary>
    /// Gets the type's public indexers, in metadata order, including those that a program cannot
    /// use. They are the properties with parameters that have the name in <c>[DefaultMember]</c>.
    /// </summary>
    public override IReadOnlyList<MetadataIndexer> Indexers
        => field ??= Assembly.Read(reader => ReadIndexers(reader, static access => access == MethodAttributes.Public));

    /// <summary>
    /// Gets the type's indexers that only subclasses in another assembly can use, as <see cref="Indexers"/>
    /// has the public ones.
    /// </summary>
    public ImmutableArray<MetadataIndexer> ProtectedIndexers
    {
        get
        {
            if (field.IsDefault)
                field = Assembly.Read(reader => ReadIndexers(reader, IsProtectedAccess));
            return field;
        }
    }

    /// <summary>
    /// Finds the visibility of the indexer that this type declares and that is not public, the most visible one if there
    /// are several.
    /// </summary>
    public string? FindHiddenIndexerVisibility() => Assembly.Read(reader =>
    {
        var access = FindIndexers(reader).Select(handle => AccessOf(reader, handle)).Where(static access => access != MethodAttributes.Public).ToList();
        return access.Count == 0 ? null : MetadataVisibility.Of(access.Max()).Keyword;
    });

    /// <summary>
    /// Gets what a program that names the type is told. An <c>[Experimental]</c> assembly or
    /// module marks the types in it that are not nested.
    /// </summary>
    public ImmutableArray<UsageNotice> UsageNotices
    {
        get
        {
            if (field.IsDefault)
                field = Assembly.Read(ReadUsageNotices);
            return field;
        }
    }

    /// <summary>
    /// Gets the types whose members this type has.
    /// </summary>
    /// <exception cref="UnreadableReferenceException">The type derives from itself.</exception>
    public LookupLevels LookupLevels => _lookupLevels ??= Kind == MetadataTypeKind.Interface ? FindLevelsOfInterface() : FindLevelsOfClass();

    /// <summary>
    /// Gets what tells the types in the signatures of this type's members apart.
    /// </summary>
    public TypeIdentityProvider IdentityProvider => field ??= new TypeIdentityProvider(_references, Assembly);

    /// <summary>
    /// Gets what does the same and also tells types with other custom modifiers apart, as the runtime does.
    /// </summary>
    public TypeIdentityProvider ModifiedIdentityProvider => field ??= new TypeIdentityProvider(_references, Assembly, keepsModifiers: true);

    /// <summary>
    /// Gets the types that a value of this one converts to.
    /// </summary>
    /// <exception cref="UnreadableReferenceException">The type derives from itself.</exception>
    public Supertypes Supertypes => _supertypes ??= FindSupertypes();

    /// <summary>
    /// Gets whether <paramref name="type"/> is one of the <see cref="Supertypes"/>.
    /// </summary>
    public bool HasSupertype(NamedTypeSymbol? type) => type is MetadataTypeSymbol library && Supertypes.Types.Contains(library);

    /// <summary>
    /// Gets each type <c>T</c> whose <c>IComparable&lt;T&gt;</c> this type itself implements or
    /// extends, as <see cref="SignatureType.Type"/> gives it.
    /// </summary>
    public ImmutableArray<TypeSymbol> ComparedTypes
    {
        get
        {
            if (field.IsDefault)
                field = Assembly.Read(ReadComparedTypes);
            return field;
        }
    }

    /// <summary>
    /// Creates the symbol of a type. <see cref="ReferenceSet.GetSymbol"/> calls this once per type.
    /// </summary>
    public static MetadataTypeSymbol Create(ReferenceSet references, ReferenceAssembly assembly, TypeDefinitionHandle handle)
        => assembly.Read(reader =>
        {
            CheckNesting(reader, handle);
            var definition = reader.GetTypeDefinition(handle);
            var declaringType = definition.IsNested ? references.GetSymbol(assembly, definition.GetDeclaringType()) : null;
            var @namespace = declaringType?.Namespace ?? reader.GetString(definition.Namespace);
            var name = reader.GetString(definition.Name);
            var arity = definition.GetGenericParameters().Count;
            var baseType = GetBaseTypeName(reader, definition);

            var attributes = definition.GetCustomAttributes();
            var unknownFeature = declaringType?.UnknownFeatureObstacle is not null
                || assembly.RequiresUnknownFeature
                || MetadataAttributes.RequiresUnknownFeature(reader, attributes)
                    ? MemberObstacle.UnknownFeature
                    : null;

            var visibility = MetadataVisibility.Of(definition.Attributes).Declared;
            var isReadOnly = MetadataAttributes.HasReadOnly(reader, attributes);
            return new MetadataTypeSymbol(references, assembly, handle, declaringType, @namespace, name, arity, visibility, isReadOnly)
            {
                Kind = GetKind(definition.Attributes, baseType, (@namespace, name)),
                IsSealed = definition.Attributes.HasFlag(TypeAttributes.Sealed),
                HasRequiredMembers = MetadataAttributes.HasRequiredMembers(reader, attributes),
                UnknownFeatureObstacle = unknownFeature,
                Obstacle = unknownFeature ?? (@namespace, name) switch
                {
                    _ when MetadataAttributes.HasByRefLike(reader, attributes) => MemberObstacle.RefStructs,
                    _ when baseType is ("System", "MulticastDelegate") => MemberObstacle.Delegates,
                    _ => arity > 0 ? MemberObstacle.GenericTypes : null,
                },
            };
        });

    /// <summary>
    /// Gets the name of a type without the arity that <paramref name="metadataName"/>, for a
    /// generic type, ends with.
    /// </summary>
    public static string WithoutArity(string metadataName) => metadataName.Split('`')[0];

    /// <summary>
    /// Gets the name of the type with its namespace and the types around it, as a program writes it.
    /// </summary>
    public override string FullName => DeclaringType is { } outer ? $"{outer.FullName}.{Name}" : base.FullName;

    /// <summary>
    /// Finds the type <paramref name="name"/> declared inside this one, public or not. A
    /// generic type's name ends with its arity.
    /// </summary>
    public MetadataTypeSymbol? FindNestedType(string name) => Assembly.Read(reader =>
    {
        foreach (var handle in reader.GetTypeDefinition(_handle).GetNestedTypes())
        {
            if (reader.StringComparer.Equals(reader.GetTypeDefinition(handle).Name, name))
                return _references.GetSymbol(Assembly, handle);
        }

        return null;
    });

    /// <summary>
    /// Finds the public generic type <paramref name="name"/>, written without its arity,
    /// declared inside this one, with the fewest type parameters if there are several.
    /// </summary>
    public MetadataTypeSymbol? FindGenericNestedType(string name) => Assembly.Read(reader => reader.GetTypeDefinition(_handle).GetNestedTypes()
        .Where(handle =>
        {
            var nested = reader.GetTypeDefinition(handle);
            return (nested.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.NestedPublic
                && !reader.StringComparer.Equals(nested.Name, name)
                && WithoutArity(reader.GetString(nested.Name)) == name;
        })
        .Select(handle => _references.GetSymbol(Assembly, handle))
        .MinBy(static type => type.Arity));

    /// <inheritdoc/>
    /// <remarks>
    /// The methods that a program can use come first, the public ones before the others.
    /// </remarks>
    public override IEnumerable<OwnMember> OwnMembersNamed(string name)
    {
        foreach (var method in MethodsNamed(name))
            yield return OwnMember.Of(method);

        // C# writes a finalizer as '~T()', so its name is taken but nothing can use it.
        foreach (var finalizer in ProtectedMethods.Where(method => method.IsNamed(name) && method.IsFinalizer))
            yield return OwnMember.Of(finalizer) with { Visibility = null, Symbol = null };

        if (DescribeOtherMember(name) is { } other)
        {
            yield return other with
            {
                Symbol = other.Kind switch
                {
                    OwnMemberKind.PropertyOrField => FindValueMember(name),
                    OwnMemberKind.NestedType => FindNestedType(name),
                    OwnMemberKind.GenericNestedType => FindGenericNestedType(name),
                    _ => null,
                },
            };
        }
    }

    /// <summary>
    /// Describes the member <paramref name="name"/> that is not a method, or else the method that no program can use. It has no
    /// <see cref="OwnMember.Symbol"/> yet.
    /// </summary>
    private OwnMember? DescribeOtherMember(string name) => Assembly.Read(reader =>
    {
        if (FindOverride(name) is not null)
            return Describe(OwnMemberKind.PropertyOrField, MetadataVisibility.Public, isStatic: false);

        var definition = reader.GetTypeDefinition(_handle);
        foreach (var handle in definition.GetEvents())
        {
            var @event = reader.GetEventDefinition(handle);
            if (reader.StringComparer.Equals(@event.Name, name))
            {
                var adder = @event.GetAccessors().Adder;
                return Describe(OwnMemberKind.Event, MetadataVisibility.Of(AccessOf(reader, adder)), IsStatic(adder));
            }
        }

        if (FindProperty(reader, name) is { IsNil: false } property)
        {
            var accessors = reader.GetPropertyDefinition(property).GetAccessors();
            return Describe(OwnMemberKind.PropertyOrField, MetadataVisibility.Of(AccessOf(reader, property)), IsStatic(accessors.Getter) || IsStatic(accessors.Setter));
        }

        if (FindField(reader, name) is { IsNil: false } field)
        {
            var attributes = reader.GetFieldDefinition(field).Attributes;
            return Describe(OwnMemberKind.PropertyOrField, MetadataVisibility.Of(attributes), attributes.HasFlag(FieldAttributes.Static));
        }

        // Types that differ only in their type parameters have the same name in Silk. The one
        // without any comes first, as for types that are not nested, and then a public one.
        var nestedType = definition.GetNestedTypes()
            .Select(reader.GetTypeDefinition)
            .Where(nested => WithoutArity(reader.GetString(nested.Name)) == name)
            .Select(nested => Describe(
                reader.StringComparer.Equals(nested.Name, name) ? OwnMemberKind.NestedType : OwnMemberKind.GenericNestedType,
                MetadataVisibility.Of(nested.Attributes),
                isStatic: true))
            .MaxBy(static member => (member.Kind == OwnMemberKind.NestedType, member.IsPublic));
        if (nestedType is not null)
            return nestedType;

        // Of several overloads, the most visible one is the closest to being usable, and then one that is not static.
        return definition.GetMethods()
            .Select(reader.GetMethodDefinition)
            .Where(method => !IsPublic(method) && !IsProtectedAccess(method.Attributes)
                && !method.Attributes.HasFlag(MethodAttributes.SpecialName) && reader.StringComparer.Equals(method.Name, name))
            .OrderByDescending(static method => method.Attributes & MethodAttributes.MemberAccessMask)
            .ThenBy(static method => method.Attributes & MethodAttributes.Static)
            .Select(method => Describe(OwnMemberKind.Method, MetadataVisibility.Of(method.Attributes), method.Attributes.HasFlag(MethodAttributes.Static)))
            .FirstOrDefault();

        OwnMember Describe(OwnMemberKind kind, MetadataVisibility visibility, bool isStatic) => new(this, name, kind, isStatic, visibility.Visibility, visibility.Keyword);

        bool IsStatic(MethodDefinitionHandle accessor) => !accessor.IsNil && reader.GetMethodDefinition(accessor).Attributes.HasFlag(MethodAttributes.Static);
    });

    /// <summary>
    /// Gets the methods that a use of <paramref name="name"/> can mean, the public ones before the <c>protected</c>. Finalizers are no members
    /// in Silk, and those that the type leaves out for an interface are used through that.
    /// </summary>
    public IEnumerable<MetadataMethod> MethodsNamed(string name)
        => Methods.Concat(ProtectedMethods).Where(method => method.IsNamed(name) && !method.IsLeftOut && !method.IsFinalizer);

    /// <summary>
    /// Finds the property, field or constant <paramref name="name"/> that this type declares, also if no program can use it. An
    /// indexer is not found by its name.
    /// </summary>
    public MetadataValueMember? FindValueMember(string name)
    {
        if (!_valueMembers.TryGetValue(name, out var member))
        {
            member = FindOverride(name) ?? Assembly.Read<MetadataValueMember?>(reader =>
            {
                var provider = new SignatureTypeProvider(_references, Assembly);
                if (FindProperty(reader, name) is { IsNil: false } property)
                    return MetadataProperty.Read(reader, property, this, provider);
                return FindField(reader, name) is { IsNil: false } field ? MetadataField.Read(reader, field, this, provider) : null;
            });
            _valueMembers.Add(name, member);
        }

        return member;
    }

    /// <summary>
    /// Finds the property <paramref name="name"/> of this type, an interface of a Silk assembly, that overrides others.
    /// </summary>
    private MetadataProperty? FindOverride(string name) => Overrides.Properties.FirstOrDefault(property => property.Name == name);

    /// <summary>
    /// Finds the property <paramref name="name"/> that one of this type's overrides: the innermost
    /// of the types it derives from that this type can see.
    /// </summary>
    public MetadataProperty? FindOverriddenProperty(string name)
        => LookupLevels.Types.Skip(1)
            .SelectMany(static level => level)
            .Select(type => type.FindValueMember(name))
            .OfType<MetadataProperty>()
            .FirstOrDefault(static property => property.IsVisibleToDerivedTypes);

    /// <summary>
    /// Finds the properties <paramref name="name"/> of this class and of those that it extends, the closest first, without
    /// those that no type of another assembly can use.
    /// </summary>
    public IEnumerable<MetadataProperty> FindProperties(string name)
        => LookupLevels.Types
            .SelectMany(static level => level)
            .Select(type => type.FindValueMember(name))
            .OfType<MetadataProperty>()
            .Where(static property => property.IsVisibleToDerivedTypes);

    /// <inheritdoc/>
    public override MetadataProperty? FindProperty(string name) => Properties.FirstOrDefault(property => property.Name == name);

    /// <inheritdoc/>
    public override bool HasPublicProperty(string name)
        => LookupLevels.Types
            .SelectMany(static level => level)
            .Any(level => level.FindValueMember(name) is MetadataProperty { IsStatic: false, IsLeftOut: false, Getter.Method.IsProtected: false });

    /// <inheritdoc/>
    public override bool HidesMembersOf(NamedTypeSymbol other) => ExtendedInterfaces.Contains(other);

    /// <inheritdoc/>
    public override string? FindObstacleToImplement(string name, int? parameterCount)
        => Methods
            .Where(method => method.Name == name && method.Parameters.Count == parameterCount && (method.IsVirtual || !method.IsStatic))
            .Select(static method => method.DeclarationObstacle)
            .FirstOrDefault(static reason => reason is not null)
            ?? (OwnMembersNamed(name).Any(static member => member.Kind == OwnMemberKind.Event) ? UndeclarableMember.Event : null);

    /// <summary>
    /// Finds the method that a program calls to run <paramref name="method"/> on an object of this class: that one, or the
    /// closest one that it overrides if no program can use it.
    /// </summary>
    /// <param name="method">A method or accessor of this class or of one that it extends.</param>
    /// <returns>The method, or <see langword="null"/> if a program can use none of them.</returns>
    public MetadataMethod? FindUsableMethod(MetadataMethod method) => WithOverridden(method).FirstOrDefault(static declared => declared.Obstacle is null);

    /// <summary>
    /// Finds the method that implements <paramref name="method"/>, a method or accessor of an interface that this class does
    /// not have, on an object of a class that extends this one and has it, and that the runtime finds itself: a public virtual
    /// one of exactly the same signature. The runtime also takes one that a closer class hides, with a public member that is
    /// not virtual or with a property that lacks the accessor, but that one does not implement it. Neither does
    /// one with a <c>ref</c> parameter for an <c>out</c> one, or a method that it takes for an accessor, or the
    /// reverse of either.
    /// </summary>
    /// <returns>
    /// The method, or <see langword="null"/> if there is none. Of several that type arguments make alike (see
    /// <see cref="FindTakenFor"/>), it is the first of the closest class, whichever of them runs.
    /// </returns>
    public MetadataMethod? FindMatchFor(MetadataMethod method)
    {
        var property = method.Property;
        foreach (var declaring in LookupLevels.Types.SelectMany(static level => level))
        {
            var typeArguments = LookupLevels.TypeArgumentsOf(declaring);
            var matching = declaring.Methods.Where(own => !own.IsLeftOut && MemberSignatures.HaveSameSlot(own, method, LookupLevels)).ToList();
            // The runtime does not tell 'ref' from 'out', but C# does.
            if (matching.Find(static own => own.IsVirtual) is { } match)
                return FindTakenFor(method) is var (taken, first) && taken.IsSpecialName == method.IsSpecialName && MemberSignatures.HaveSameReferenceKinds(first, method) ? match : null;
            if (matching.Exists(own => own.IsSpecialName == method.IsSpecialName && MemberSignatures.HaveSameReferenceKinds(own, method)) || property is not null && declaring.HidesOthersLike(property, typeArguments))
                return null;
        }

        return null;
    }

    /// <summary>
    /// Finds the method that the runtime takes for <paramref name="method"/>, one of an interface that this class does not have: a
    /// public virtual one of exactly the same signature. Usually it is that of the closest class. But type arguments can make
    /// several methods alike, such as a <c>F(T)</c> and a <c>F(string)</c>. Then it is the one whose place among the virtual
    /// methods is the last, and an override has the place of what it overrides unless it <see cref="MetadataMethod.IsNewSlot"/>.
    /// </summary>
    /// <returns>
    /// The method, with the first one that had its place, or <see langword="null"/> if there is none. The first one says how the
    /// parameters pass a variable, because an override in F# can leave out that one of them is <c>out</c>.
    /// </returns>
    private (MetadataMethod Taken, MetadataMethod First)? FindTakenFor(MetadataMethod method)
    {
        List<(MetadataMethod Taken, MetadataMethod First)> places = [];
        foreach (var declaring in LookupLevels.Types.SelectMany(static level => level).Reverse())
        {
            foreach (var own in declaring.Methods.Where(own => own is { IsVirtual: true, IsLeftOut: false } && own.Name == method.Name))
            {
                // A class overrides a method of its base class that has the same signature before anything replaces its type parameters.
                var place = own is { IsOverride: true, IsNewSlot: false }
                    ? places.FindLastIndex(other => MemberSignatures.HaveSameSlot(other.Taken, own, declaring.LookupLevels))
                    : -1;
                if (place < 0)
                    places.Add((own, own));
                else
                    places[place] = (own, places[place].First);
            }
        }

        var last = places.FindLastIndex(own => MemberSignatures.HaveSameSlot(own.Taken, method, LookupLevels));
        return last < 0 ? null : places[last];
    }

    /// <summary>
    /// Gets whether the runtime would run the wrong method for <paramref name="method"/>, one of an interface, on an object of
    /// a class that extends this one and lists the interface, although this class has a public one of the same signature: one
    /// that another hides, that has a <c>ref</c> parameter where <paramref name="method"/> has an <c>out</c> one, or that is an
    /// accessor where it is none, or the reverse (see <see cref="FindMatchFor"/>), or the default of the interface, because
    /// the one of this class is not virtual or because this class has the interface and leaves the method to it. So is one
    /// that says something else about null (see <see cref="DiffersInNull(MetadataMethod)"/>).
    /// </summary>
    public bool HasUnmatchedMethodFor(MetadataMethod method)
    {
        var hasInterface = Supertypes.Types.Contains(method.DeclaringType);
        if (hasInterface ? Implements(method) : FindMatchFor(method) is not null)
            return !hasInterface && DiffersInNull(method);

        // The runtime does not tell 'ref' from 'out', but it takes a virtual method only for an interface that this class lacks,
        // or if the class that declares the method is below an abstract one that has the interface.
        return LookupLevels.Types.SelectMany(static level => level).Any(declaring
            => declaring.Methods.Any(own => !own.IsLeftOut && MemberSignatures.HaveSameSlot(own, method, LookupLevels)
                && (own.IsVirtual && (!hasInterface || declaring.IsBelowAbstractWith(method.DeclaringType))
                    || own.IsSpecialName == method.IsSpecialName && MemberSignatures.HaveSameReferenceKinds(own, method))));
    }

    /// <summary>
    /// Gets whether the base class is abstract and has <paramref name="interface"/>. The runtime then looks in this class for the
    /// members that the base class leaves out, although this class doesn't list the interface.
    /// </summary>
    private bool IsBelowAbstractWith(MetadataTypeSymbol @interface)
        => LookupLevels.Types.SelectMany(static level => level).Skip(1).FirstOrDefault() is { Kind: MetadataTypeKind.AbstractClass } baseClass
            && baseClass.Supertypes.Types.Contains(@interface);

    /// <summary>
    /// Gets whether calls of <paramref name="first"/> and <paramref name="second"/>, methods or accessors of this class or of
    /// those that it extends, run the same method on an object of this class: one overrides the other, or both a third.
    /// </summary>
    public bool RunTheSame(MetadataMethod first, MetadataMethod second)
    {
        var (one, other) = (WithOverridden(first).Last(), WithOverridden(second).Last());
        return one.DeclaringType == other.DeclaringType && one.Handle == other.Handle;
    }

    /// <summary>
    /// Gets <paramref name="method"/>, a method or accessor of this class or of one that it extends, and those that it
    /// overrides, the closest first. An accessor overrides no method that is named like it, nor the reverse.
    /// </summary>
    public IEnumerable<MetadataMethod> WithOverridden(MetadataMethod method)
    {
        var current = method;
        yield return current;
        foreach (var declaring in LookupLevels.Types.SelectMany(static level => level).SkipWhile(type => type != method.DeclaringType).Skip(1))
        {
            if (!current.IsOverride)
                yield break;

            if (declaring.Methods.Concat(declaring.ProtectedMethods).Concat(declaring.InaccessibleMethods).FirstOrDefault(other => other.IsVirtual && other.IsSpecialName == method.IsSpecialName && HasParametersOfCurrent(other) && !IsBeside(other)) is { } overridden)
                yield return current = overridden;
        }

        // The class that declares the override says which one it is. Its type arguments can make others alike here. The kinds of
        // reference only tell them apart where .NET does not find it by its signature: F# can leave out that a parameter is 'out'.
        bool HasParametersOfCurrent(MetadataMethod other)
            => other.Name == current.Name
                && MemberSignatures.HaveSameParameters(other, current, current.DeclaringType.LookupLevels)
                && (!current.IsNewSlot || MemberSignatures.HaveSameReferenceKinds(other, current));

        // A public member can override one of a base class, but not the abstract one that a class between has for an interface.
        bool IsBeside(MetadataMethod other)
            => other.IsLeftOut && !MemberSignatures.HaveSameSlot(current, other) && current.DeclaringType.FindBodyOf(other)?.Handle != current.Handle;
    }

    /// <summary>
    /// Gets the type of <paramref name="member"/>, a method or property of this type or of one that it extends, as
    /// <see cref="TypeIdentityProvider"/> writes it, with the type arguments that it has here.
    /// </summary>
    public string IdentifyTypeOf(MemberSymbol member)
    {
        return member switch
        {
            MetadataMethod method => method.IdentifySignature(ArgumentsFor(method)).ReturnType,
            MetadataProperty { Getter.Method: { } getter } => getter.IdentifySignature(ArgumentsFor(getter)).ReturnType,
            MetadataProperty { Setter.Method: { } setter } => setter.IdentifyParameters(ArgumentsFor(setter))[^1],
            _ => throw new UnreachableException($"'{member.Name}' is a method or a property that a program can see."),
        };

        ImmutableArray<string> ArgumentsFor(MetadataMethod method) => LookupLevels.TypeArgumentsOf(method.DeclaringType);
    }

    /// <summary>
    /// Finds the property or indexer of this type that <paramref name="method"/>, one that the type declares, is an accessor of.
    /// It finds none for an accessor that no other assembly can use, or for one that implements a member explicitly in another
    /// language.
    /// </summary>
    public MetadataProperty? FindPropertyWith(MetadataMethod method)
        => (method.ExplicitName is null ? AccessibleProperties : ExplicitMembers.OfType<MetadataProperty>())
            .FirstOrDefault(property => property.GetMethod == method || property.SetMethod == method);

    /// <summary>
    /// Gets whether this class declares a property or indexer of the same name, parameters and type as
    /// <paramref name="property"/>, one of an interface, that hides those further out (see
    /// <see cref="MetadataProperty.HidesOthersFor"/>) and overrides none.
    /// </summary>
    /// <param name="property">The property or indexer of the interface.</param>
    /// <param name="typeArguments">The type arguments of this class, or none.</param>
    private bool HidesOthersLike(MetadataProperty property, ImmutableArray<string> typeArguments)
    {
        IEnumerable<MetadataProperty> declared = property.IsIndexer ? Indexers.Select(static indexer => indexer.Property)
            : FindValueMember(property.Name) is MetadataProperty named ? [named]
            : [];
        return declared.Any(own => own is { Overridden: null, IsLeftOut: false }
            && own.Name == property.Name
            && own.IsStatic == property.IsStatic
            && own.HidesOthersFor(property)
            && own.IdentifySignature(typeArguments).SequenceEqual(property.IdentifySignature([])));
    }

    /// <summary>
    /// Gets whether the class that declares <paramref name="method"/>, this one or one that it extends, has another virtual
    /// method with the same name and, for the type arguments, the same signature. The runtime may take that one for the
    /// implementation of an interface member.
    /// </summary>
    public bool HasOtherMethodLike(MetadataMethod method)
        => method.DeclaringType.Methods.Any(other => other != method && other.IsVirtual && MemberSignatures.HaveSameSlot(other, method, LookupLevels));

    /// <summary>
    /// Gets whether this class, or one between it and the one that declares <paramref name="method"/>, declares another virtual
    /// method with the same name and signature. In a class that extends this one, the runtime takes that one for what an
    /// override of <paramref name="method"/> overrides. No program may be able to use it.
    /// </summary>
    /// <param name="method">A method or accessor of this class or of one that it extends, which is not generic.</param>
    public bool HasCloserVirtualMethodLike(MetadataMethod method)
        => LookupLevels.Types
            .SelectMany(static level => level)
            .TakeWhile(declaring => declaring != method.DeclaringType)
            .SelectMany(static declaring => declaring.Methods.Concat(declaring.ProtectedMethods).Concat(declaring.InaccessibleMethods))
            .Any(other => other.IsVirtual && MemberSignatures.HaveSameSlot(other, method, LookupLevels));

    /// <summary>
    /// Gets whether two methods of this class or of those that it extends have the same name and parameters here.
    /// </summary>
    private bool HaveSameParameters(MetadataMethod first, MetadataMethod second)
        => first.Name == second.Name && MemberSignatures.HaveSameParameters(first, second, LookupLevels);

    /// <summary>
    /// Finds the indexer that one of this type's overrides, as <see cref="FindOverriddenProperty"/>
    /// does for a property without parameters. <paramref name="parameters"/> are those of the
    /// override, as <see cref="MetadataFunction.IdentifyParameters"/> gives them.
    /// </summary>
    public MetadataProperty? FindOverriddenIndexer(ImmutableArray<string> parameters)
        => LookupLevels.Types.Skip(1)
            .SelectMany(static level => level)
            .SelectMany(static type => type.Indexers.Concat(type.ProtectedIndexers))
            .FirstOrDefault(indexer => indexer.IdentifyParameters(LookupLevels.TypeArgumentsOf(indexer.DeclaringType)).SequenceEqual(parameters))
            ?.Property;

    /// <summary>
    /// Gets the method <paramref name="name"/> with exactly these parameter types, which the
    /// compiler itself needs, so every version of the target has it. It may have a
    /// <c>params</c> parameter, whose array the compiler passes.
    /// </summary>
    /// <exception cref="UnreadableReferenceException">The type has no such method.</exception>
    public MetadataMethod GetRequiredMethod(string name, bool isStatic, params ReadOnlySpan<TypeSymbol> parameterTypes)
    {
        foreach (var method in Methods)
        {
            if (method.Name == name
                && method.IsStatic == isStatic
                && (method.Obstacle is null || method.Obstacle == MemberObstacle.SeparateParamsArguments)
                && method.ParameterTypes.AsSpan().SequenceEqual(parameterTypes))
            {
                return method;
            }
        }

        throw new UnreadableReferenceException(
            Assembly.Path,
            $"'{Namespace}.{MetadataName}' has no method '{name}({string.Join(", ", parameterTypes.ToArray().Select(static type => type.Name))})'");
    }

    private static MetadataTypeKind GetKind(TypeAttributes attributes, (string Namespace, string Name) baseType, (string Namespace, string Name) type)
    {
        if (attributes.HasFlag(TypeAttributes.Interface))
            return MetadataTypeKind.Interface;

        // Only structs and enums derive from these, apart from System.Enum itself.
        if (type != ("System", "Enum") && baseType is ("System", "Enum" or "ValueType"))
            return baseType.Name == "Enum" ? MetadataTypeKind.Enum : MetadataTypeKind.Struct;

        if (!attributes.HasFlag(TypeAttributes.Abstract))
            return MetadataTypeKind.Class;

        // C# has no static classes in metadata: it marks them so that nothing derives from them.
        return attributes.HasFlag(TypeAttributes.Sealed) ? MetadataTypeKind.StaticClass : MetadataTypeKind.AbstractClass;
    }

    private ImmutableArray<UsageNotice> ReadUsageNotices(MetadataReader reader)
    {
        var notices = MetadataAttributes.ReadUsageNotices(reader, reader.GetTypeDefinition(_handle).GetCustomAttributes());

        // C# also marks a ref struct as obsolete, for compilers that do not know ref structs.
        if (Obstacle == MemberObstacle.RefStructs)
            notices = notices.Remove(new UsageNotice(UsageNoticeKind.ObsoleteAsError, RefStructNotice));

        return DeclaringType is null ? notices.AddRange(Assembly.UsageNotices) : notices;
    }

    private LookupLevels FindLevelsOfClass()
    {
        var levels = ImmutableArray.CreateBuilder<ImmutableArray<MetadataTypeSymbol>>();
        var visited = new HashSet<MetadataTypeSymbol>();
        var typeArguments = ImmutableDictionary.CreateBuilder<MetadataTypeSymbol, ImmutableArray<string>>();
        ImmutableArray<string> arguments = [];
        for (var type = this; ;)
        {
            if (!visited.Add(type))
                throw new UnreadableReferenceException(type.Assembly.Path, $"the type '{type.Namespace}.{type.MetadataName}' derives from itself");

            levels.Add([type]);
            var (baseType, missing) = type.Assembly.Read(type.ResolveBaseType);
            if (baseType is null)
                return new LookupLevels(levels.DrainToImmutable(), typeArguments.ToImmutable(), missing);

            arguments = type.Assembly.Read(reader => type.IdentityProvider.ReadTypeArguments(reader, reader.GetTypeDefinition(type._handle).BaseType, arguments));
            if (!arguments.IsEmpty)
                typeArguments[baseType] = arguments;
            type = baseType;
        }
    }

    private LookupLevels FindLevelsOfInterface()
    {
        HashSet<MetadataTypeSymbol> interfaces = [];
        var missing = AddInterfaces(interfaces, [this]);

        // The references always have Object, which the compiler itself needs.
        var anyLevel = _references.FindType("System", "Object") is { } @object ? ImmutableArray.Create(@object) : [];
        // An interface may extend several constructed from one, and overrides none of their members.
        return new LookupLevels(
            [[this], [.. interfaces.Skip(1)], anyLevel], ImmutableDictionary<MetadataTypeSymbol, ImmutableArray<string>>.Empty, missing);
    }

    private Supertypes FindSupertypes()
    {
        ImmutableArray<MetadataTypeSymbol> levels = [.. LookupLevels.Types.SelectMany(static level => level)];
        HashSet<MetadataTypeSymbol> types = [.. levels];
        // As in one program, those that a class of Silk only implements again come where the class that lists them has them. If
        // none does, a class that is not from Silk leaves out members of them.
        types.UnionWith(levels.Where(static type => type.Assembly.IsSilk)
            .SelectMany(static type => type.ReadListedInterfaces())
            .Where(static listed => listed.IsInSource)
            .Select(static listed => listed.Type));

        var missing = AddInterfaces(types, levels);
        return new Supertypes(types, LookupLevels.Missing ?? missing);
    }

    /// <summary>
    /// Adds to <paramref name="types"/> the types <paramref name="added"/> and every interface that one of them implements or
    /// extends, each followed by those that it extends and that have not come yet, as in
    /// <see cref="DeclaredTypeSymbol.AllInterfaces"/>.
    /// </summary>
    /// <returns>The first interface that the references do not have, or <see langword="null"/> if they have them all.</returns>
    private static MemberObstacle? AddInterfaces(HashSet<MetadataTypeSymbol> types, ImmutableArray<MetadataTypeSymbol> added)
    {
        MemberObstacle? missing = null;
        HashSet<MetadataTypeSymbol> visited = [];
        Stack<MetadataTypeSymbol> pending = new(added.Reverse());
        while (pending.TryPop(out var next))
        {
            if (!visited.Add(next))
                continue;

            types.Add(next);
            var extended = next.Assembly.Read(next.ResolveInterfaces);
            foreach (var (@interface, notReferenced) in extended)
                missing ??= notReferenced;
            foreach (var (@interface, _) in extended.AsEnumerable().Reverse())
            {
                if (@interface is not null && !visited.Contains(@interface))
                    pending.Push(@interface);
            }
        }

        return missing;
    }

    private (MetadataTypeSymbol? Type, MemberObstacle? Missing) ResolveBaseType(MetadataReader reader)
        => reader.GetTypeDefinition(_handle).BaseType is { IsNil: false } type ? Resolve(reader, type) : (null, null);

    private List<(MetadataTypeSymbol? Type, MemberObstacle? Missing)> ResolveInterfaces(MetadataReader reader)
        => [.. reader.GetTypeDefinition(_handle).GetInterfaceImplementations()
            .Select(handle => Resolve(reader, reader.GetInterfaceImplementation(handle).Interface))];

    private ImmutableArray<TypeSymbol> ReadComparedTypes(MetadataReader reader)
    {
        var provider = new SignatureTypeProvider(_references, Assembly);
        return [.. reader.GetTypeDefinition(_handle).GetInterfaceImplementations()
            .Select(handle => reader.GetInterfaceImplementation(handle).Interface)
            .Where(type => Resolve(reader, type).Type is { Namespace: "System", MetadataName: "IComparable`1", DeclaringType: null })
            .SelectMany(type => TypeIdentityProvider.ReadTypeArguments(provider, reader, type, context: null))
            .Select(static argument => argument.Type)];
    }

    /// <summary>
    /// Finds the type <paramref name="type"/> refers to, or says why the references do not have it.
    /// </summary>
    private (MetadataTypeSymbol? Type, MemberObstacle? Missing) Resolve(MetadataReader reader, EntityHandle type)
        => _references.ResolveType(Assembly, reader, type) is { } found ? (found, null) : (null, _references.DescribeMissing(reader, type));

    private ImmutableArray<AbstractMember> FindAbstractMembers()
    {
        var members = ImmutableArray.CreateBuilder<AbstractMember>();
        // The overrides in the classes further in, and the methods that one of Silk overrides with another name.
        List<MetadataMethod> overrides = [];
        HashSet<(MetadataTypeSymbol Type, MethodDefinitionHandle Method)> explicitlyOverridden = [];
        List<MetadataTypeSymbol> visited = [];
        foreach (var type in Kind == MetadataTypeKind.Interface ? [this] : LookupLevels.Types.SelectMany(static level => level))
        {
            type.Assembly.Read(reader =>
            {
                List<MethodDefinitionHandle> remaining = [];

                // One that an interface declares explicitly without a body stands for the member of another interface (see
                // ExplicitImplementations), which is the one to implement.
                HashSet<EntityHandle> explicitlyDeclared = type.Kind != MetadataTypeKind.Interface ? []
                    : [.. reader.GetTypeDefinition(type._handle).GetMethodImplementations().Select(handle => reader.GetMethodImplementation(handle).MethodBody)];
                foreach (var handle in reader.GetTypeDefinition(type._handle).GetMethods())
                {
                    if (explicitlyDeclared.Contains(handle) || !reader.GetMethodDefinition(handle).Attributes.HasFlag(MethodAttributes.Virtual))
                        continue;

                    var method = type.FindMethod(handle);
                    if (method.IsAbstract && !overrides.Exists(other => IsLike(other, method)) && !explicitlyOverridden.Contains((type, handle)))
                        remaining.Add(handle);

                    // A new method of the signature hides those further out, which the overrides of it leave alone.
                    if (method.IsOverride)
                        overrides.Add(method);
                    else
                        overrides.RemoveAll(other => IsLike(other, method));
                }

                members.AddRange(type.DescribeAbstractMembers(reader, remaining));
                return true;
            });
            visited.Add(type);
            if (type.Kind != MetadataTypeKind.Interface && type.Assembly.IsSilk)
            {
                explicitlyOverridden.UnionWith(type.ExplicitImplementations
                    .Select(static own => own.Overridden)
                    .Where(method => !OnlyLeadsToLeftOut(type, method))
                    .Select(static method => (method.DeclaringType, method.Handle)));
            }
        }

        return members.DrainToImmutable();

        // The abstract method that a class has for an interface member takes the place of one of a base class. Only a public member
        // implements that one, too.
        bool OnlyLeadsToLeftOut(MetadataTypeSymbol type, MetadataMethod method)
            => !method.IsLeftOut
                && type.Methods.Any(own => own.IsLeftOut && IsLike(own, method))
                && !visited.Exists(declaring => declaring.Methods.Any(own => own is { IsVirtual: true, IsLeftOut: false } && IsLike(own, method)));

        bool IsLike(MetadataMethod one, MetadataMethod other) => one.IsSpecialName == other.IsSpecialName && HaveSameParameters(one, other);
    }

    /// <summary>
    /// Gets the methods and accessors of this interface that the runtime matches with those of a class, whatever
    /// their visibility is. An override in an interface of a Silk assembly is none, because it is called through what it overrides.
    /// </summary>
    public IEnumerable<MetadataMethod> InterfaceSlots
        => Methods.Concat(ProtectedMethods).Concat(InaccessibleMethods)
            .Where(static method => method is { IsVirtual: true, IsStatic: false, CalledThrough.IsEmpty: true });

    private ImmutableArray<MetadataTypeSymbol> FindLeftOutInterfaces()
    {
        HashSet<MetadataTypeSymbol> ofSilkClasses =
        [
            .. LookupLevels.Types
                .SelectMany(static level => level)
                .Where(static type => type.Assembly.IsSilk)
                .SelectMany(static type => type.Supertypes.Types)
                .Where(static type => type is { Kind: MetadataTypeKind.Interface, Arity: 0 }),
        ];
        // The accessors of a property that only overrides others are none of its methods.
        return [.. Supertypes.Types.Where(type => ofSilkClasses.Contains(type)
            && IsVisibleWithThis(type)
            && type.Methods.Concat(type.Overrides.Properties.SelectMany(MetadataMethod.SlotsOf))
                .Any(method => method is { IsVirtual: true, IsStatic: false } && LeavesToSubclasses(method)))];

        // One that is 'protected' is visible in the subclasses of the class around it, like this class beside it.
        bool IsVisibleWithThis(MetadataTypeSymbol type)
        {
            if (!type.CanBeNamed)
                return false;

            for (var around = type; around is not null; around = around.DeclaringType)
            {
                if (around.Visibility == Visibility.Protected && !IsBeside(around))
                    return false;
            }

            return true;
        }

        bool IsBeside(MetadataTypeSymbol type)
        {
            for (var around = this; around is not null; around = around.DeclaringType)
            {
                if (around.Visibility == Visibility.Protected && around.DeclaringType == type.DeclaringType)
                    return true;
            }

            return false;
        }
    }

    /// <summary>Gets whether this class <see cref="LeavesToSubclasses(FunctionSymbol)"/> a method or accessor of <paramref name="member"/>.</summary>
    public bool LeavesMemberToSubclasses(MemberSymbol member) => member.Slots.Any(LeavesToSubclasses);

    /// <summary>
    /// Finds the member of this interface that <paramref name="slot"/> is or belongs to, or returns <see langword="null"/> if no
    /// program can implement it.
    /// </summary>
    public MemberSymbol? FindNamedMember(MetadataMethod slot)
        => PublicMembers.FirstOrDefault(member => member.DeclarationObstacle is null && MemberQuestions.IsOrHasAccessor(member, slot));

    /// <summary>
    /// Gets whether this class has neither an implementation nor a default for <paramref name="slot"/>, a method or accessor
    /// of one of its interfaces, so that a subclass must implement it. No class of a library has an interface of the program, so
    /// the answer for a method of one is always <see langword="false"/>.
    /// </summary>
    public bool LeavesToSubclasses(FunctionSymbol slot)
    {
        if (slot is not MetadataMethod method || Implements(method))
            return false;

        // An override without a body takes the default away, and a subclass must also override the member if another one has a
        // body.
        List<(MetadataTypeSymbol Type, bool IsAbstract)> overriding =
        [
            .. Supertypes.Types
                .Where(static type => type.Kind == MetadataTypeKind.Interface)
                .SelectMany(type => type.ExplicitImplementations.Where(own => own.Overridden == method).Select(own => (type, own.IsAbstract))),
        ];
        overriding.RemoveAll(own => overriding.Exists(other => other.Type.ExtendedInterfaces.Contains(own.Type)));
        return overriding.Count == 0 ? method.IsAbstract : overriding.Exists(static own => own.IsAbstract);
    }

    private ImmutableArray<MemberSymbol> FindLeftOutMembers()
    {
        var members = ImmutableArray.CreateBuilder<MemberSymbol>();
        List<MetadataMethod> closer = [];
        foreach (var type in LookupLevels.Types.SelectMany(static level => level))
        {
            foreach (var member in type.Assembly.IsSilk ? type.InstanceMembers : [])
            {
                MetadataMethod?[] methods = member is MetadataProperty property ? [property.Getter?.Method, property.Setter?.Method] : [(MetadataMethod)member];
                if (member.IsLeftOut
                    && !methods.OfType<MetadataMethod>().Any(method => closer.Exists(own => own.IsSpecialName == method.IsSpecialName && HaveSameParameters(own, method))))
                {
                    members.Add(member);
                }
            }

            closer.AddRange(type.Methods.Where(static method => method.IsOverride));
        }

        return members.DrainToImmutable();
    }

    /// <summary>
    /// Describes the member that <paramref name="method"/>, one that this type declares, belongs to, as if the method were
    /// abstract.
    /// </summary>
    public AbstractMember DescribeMemberOf(MetadataMethod method) => Assembly.Read(reader => DescribeAbstractMembers(reader, [method.Handle])).Single();

    /// <summary>
    /// Gets the members that <paramref name="methods"/>, abstract ones that this type declares, belong to: the methods
    /// themselves, or the properties and events whose accessors they are.
    /// </summary>
    private IEnumerable<AbstractMember> DescribeAbstractMembers(MetadataReader reader, List<MethodDefinitionHandle> methods)
    {
        if (methods.Count == 0)
            return [];

        var definition = reader.GetTypeDefinition(_handle);
        Dictionary<MethodDefinitionHandle, EntityHandle> owners = [];
        foreach (var handle in definition.GetProperties())
        {
            var accessors = reader.GetPropertyDefinition(handle).GetAccessors();
            AddOwner(accessors.Getter, handle);
            AddOwner(accessors.Setter, handle);
        }

        foreach (var handle in definition.GetEvents())
        {
            var accessors = reader.GetEventDefinition(handle).GetAccessors();
            AddOwner(accessors.Adder, handle);
            AddOwner(accessors.Remover, handle);
        }

        return [.. methods.GroupBy(method => owners.GetValueOrDefault(method, method)).Select(member => Describe(member.Key, [.. member]))];

        void AddOwner(MethodDefinitionHandle accessor, EntityHandle owner)
        {
            if (!accessor.IsNil)
                owners.TryAdd(accessor, owner);
        }

        AbstractMember Describe(EntityHandle member, ImmutableArray<MethodDefinitionHandle> abstractMethods)
        {
            // C# implements a 'protected' member of an interface with a public one, which Silk does not support.
            var usable = Kind == MetadataTypeKind.Interface ? Methods : Methods.Concat(ProtectedMethods);
            ImmutableArray<MetadataMethod> accessible = [.. usable.Where(method => abstractMethods.Contains(method.Handle))];
            var isStatic = reader.GetMethodDefinition(abstractMethods[0]).Attributes.HasFlag(MethodAttributes.Static);
            var (name, symbol, obstacle) = member.Kind switch
            {
                HandleKind.EventDefinition => (reader.GetString(reader.GetEventDefinition((EventDefinitionHandle)member).Name), null, UndeclarableMember.Event),
                HandleKind.PropertyDefinition => DescribeProperty((PropertyDefinitionHandle)member),
                _ => (reader.GetString(reader.GetMethodDefinition((MethodDefinitionHandle)member).Name),
                    accessible.FirstOrDefault(),
                    accessible.FirstOrDefault()?.DeclarationObstacle),
            };
            return new AbstractMember(
                this, name, accessible.Length == abstractMethods.Length, [.. abstractMethods.Select(FindMethod)], symbol, isStatic ? UndeclarableMember.StaticAbstract : obstacle);
        }

        (string Name, MemberSymbol? Symbol, string? Obstacle) DescribeProperty(PropertyDefinitionHandle handle)
        {
            if (HasParameters(reader, handle))
                return (MetadataIndexer.SilkName, null, UndeclarableMember.Indexer);

            var name = reader.GetString(reader.GetPropertyDefinition(handle).Name);
            var property = FindValueMember(name) as MetadataProperty;
            return (name, property, property?.DeclarationObstacle);
        }
    }

    private bool IsLeaving(MetadataReader reader, MethodDefinition body) => HasSuffix(reader, body, MethodSymbol.LeavingSuffix);

    private bool IsListed(MetadataReader reader, MethodDefinition body) => HasSuffix(reader, body, MethodSymbol.ListedSuffix);

    private bool HasSuffix(MetadataReader reader, MethodDefinition body, string suffix)
        => Assembly.IsSilk && reader.GetString(body.Name).EndsWith(suffix, StringComparison.Ordinal);

    /// <summary>
    /// Finds the methods that the <c>MethodImpl</c> rows of this type give another body, or none, with a body that
    /// <paramref name="isIncluded"/> holds for.
    /// </summary>
    private ImmutableArray<(MetadataMethod Overridden, bool IsAbstract)> ReadMethodImplementations(MetadataReader reader, Func<MethodDefinition, bool> isIncluded)
    {
        var overridden = ImmutableArray.CreateBuilder<(MetadataMethod Overridden, bool IsAbstract)>();
        foreach (var handle in reader.GetTypeDefinition(_handle).GetMethodImplementations())
        {
            var implementation = reader.GetMethodImplementation(handle);
            if (implementation.MethodBody.Kind == HandleKind.MethodDefinition && FindDeclaration(reader, implementation.MethodDeclaration) is { } method)
            {
                var body = reader.GetMethodDefinition((MethodDefinitionHandle)implementation.MethodBody);
                if (isIncluded(body))
                    overridden.Add((method, body.Attributes.HasFlag(MethodAttributes.Abstract)));
            }
        }

        return overridden.DrainToImmutable();
    }

    /// <summary>
    /// Finds the method of this type that a <c>MethodImpl</c> row names for <paramref name="method"/>, one of an interface
    /// or of a base class. In Visual Basic it can be a public one, of any name. There is none for a method of the program.
    /// </summary>
    public MetadataMethod? FindBodyOf(FunctionSymbol method) => Assembly.Read(reader => reader.GetTypeDefinition(_handle).GetMethodImplementations()
        .Select(reader.GetMethodImplementation)
        .Where(row => row.MethodBody.Kind == HandleKind.MethodDefinition && FindDeclaration(reader, row.MethodDeclaration) == method)
        .Select(row => FindMethod((MethodDefinitionHandle)row.MethodBody))
        .FirstOrDefault());

    /// <summary>
    /// Gets the method <paramref name="handle"/> of this type, whatever its visibility is.
    /// </summary>
    private MetadataMethod FindMethod(MethodDefinitionHandle handle)
        => Methods.Concat(ProtectedMethods).Concat(InaccessibleMethods).Concat(DeclaredMethods).First(method => method.Handle == handle);

    /// <summary>
    /// Finds the method that <paramref name="declaration"/>, in a <c>MethodImpl</c> row or a method of this type, refers to,
    /// whatever its visibility is. For one of a constructed type, both signatures name the type parameters.
    /// </summary>
    private MetadataMethod? FindDeclaration(MetadataReader reader, EntityHandle declaration)
    {
        if (declaration.Kind == HandleKind.MethodDefinition)
        {
            var handle = (MethodDefinitionHandle)declaration;
            return _references.GetSymbol(Assembly, reader.GetMethodDefinition(handle).GetDeclaringType()).FindMethod(handle);
        }

        var member = reader.GetMemberReference((MemberReferenceHandle)declaration);
        if (_references.ResolveType(Assembly, reader, member.Parent, includesInternal: true) is not { } type)
            return null;

        var name = reader.GetString(member.Name);
        var signature = member.DecodeMethodSignature(IdentityProvider, []);
        return type.Methods.Concat(type.ProtectedMethods).Concat(type.InaccessibleMethods).FirstOrDefault(method => method.Name == name
            && method.Arity == signature.GenericParameterCount
            && method.IdentifySignature([]) is var own
            && own.ReturnType == signature.ReturnType
            && own.ParameterTypes.SequenceEqual(signature.ParameterTypes));
    }

    private ImmutableArray<MetadataMethod> ReadMethods(MetadataReader reader, Func<MethodDefinition, bool> isIncluded)
    {
        var provider = new SignatureTypeProvider(_references, Assembly);
        var methods = ImmutableArray.CreateBuilder<MetadataMethod>();
        foreach (var handle in reader.GetTypeDefinition(_handle).GetMethods())
        {
            if (isIncluded(reader.GetMethodDefinition(handle)))
                methods.Add(MetadataMethod.Read(reader, handle, this, provider));
        }

        return methods.DrainToImmutable();
    }

    /// <summary>
    /// Reads the properties that the type itself declares and whose access <paramref name="isIncluded"/> accepts, in metadata
    /// order, without the indexers, and then those that override others in an interface.
    /// </summary>
    private IEnumerable<MetadataProperty> ReadProperties(Func<MethodAttributes, bool> isIncluded)
    {
        var names = Assembly.Read(reader => ImmutableArray.CreateRange(reader.GetTypeDefinition(_handle).GetProperties()
            .Where(handle => !HasParameters(reader, handle) && isIncluded(AccessOf(reader, handle)))
            .Select(handle => reader.GetString(reader.GetPropertyDefinition(handle).Name))));
        return names.Union(Overrides.Properties.Select(static property => property.Name)).Select(FindValueMember).OfType<MetadataProperty>();
    }

    private ImmutableArray<MetadataIndexer> ReadIndexers(MetadataReader reader, Func<MethodAttributes, bool> isIncluded)
    {
        var provider = new SignatureTypeProvider(_references, Assembly);
        return [.. FindIndexers(reader)
            .Where(handle => isIncluded(AccessOf(reader, handle)))
            .Select(handle => MetadataIndexer.Create(MetadataProperty.Read(reader, handle, this, provider)))];
    }

    /// <summary>
    /// Finds the indexers that the type declares, whatever their visibility is: its properties with parameters that have
    /// the name in <c>[DefaultMember]</c>.
    /// </summary>
    private IEnumerable<PropertyDefinitionHandle> FindIndexers(MetadataReader reader)
    {
        var definition = reader.GetTypeDefinition(_handle);
        return MetadataAttributes.ReadDefaultMember(reader, definition.GetCustomAttributes()) is { } name
            ? definition.GetProperties().Where(handle => HasParameters(reader, handle) && reader.StringComparer.Equals(reader.GetPropertyDefinition(handle).Name, name))
            : [];
    }

    /// <summary>
    /// Checks that no type is nested in itself, which would have no outermost type.
    /// </summary>
    private static void CheckNesting(MetadataReader reader, TypeDefinitionHandle type)
    {
        for (var depth = 0; !type.IsNil; depth++)
        {
            if (depth > reader.TypeDefinitions.Count)
                throw new BadImageFormatException("A type is nested in itself.");
            type = reader.GetTypeDefinition(type).GetDeclaringType();
        }
    }

    /// <summary>
    /// Finds the property <paramref name="name"/> that the type declares. One with parameters has
    /// no value by its name.
    /// </summary>
    private PropertyDefinitionHandle FindProperty(MetadataReader reader, string name)
        => reader.GetTypeDefinition(_handle).GetProperties()
            .FirstOrDefault(handle => reader.StringComparer.Equals(reader.GetPropertyDefinition(handle).Name, name) && !HasParameters(reader, handle));

    /// <summary>
    /// Finds the field <paramref name="name"/> that the type declares. The field that holds the
    /// value of an enum has a special name, and no program can use it.
    /// </summary>
    private FieldDefinitionHandle FindField(MetadataReader reader, string name)
        => reader.GetTypeDefinition(_handle).GetFields().FirstOrDefault(handle =>
            reader.GetFieldDefinition(handle) is var field
                && !field.Attributes.HasFlag(FieldAttributes.SpecialName)
                && reader.StringComparer.Equals(field.Name, name));

    private static bool HasParameters(MetadataReader reader, PropertyDefinitionHandle property)
    {
        var signature = reader.GetBlobReader(reader.GetPropertyDefinition(property).Signature);
        _ = signature.ReadSignatureHeader();
        return signature.ReadCompressedInteger() > 0;
    }

    /// <summary>
    /// Gets what a property gives access to, which is what its more visible accessor does. The
    /// values of these attributes increase with it.
    /// </summary>
    private static MethodAttributes AccessOf(MetadataReader reader, PropertyDefinitionHandle property)
    {
        var accessors = reader.GetPropertyDefinition(property).GetAccessors();
        return (MethodAttributes)Math.Max((int)AccessOf(reader, accessors.Getter), (int)AccessOf(reader, accessors.Setter));
    }

    private static MethodAttributes AccessOf(MetadataReader reader, MethodDefinitionHandle accessor)
        => accessor.IsNil ? MethodAttributes.Private : reader.GetMethodDefinition(accessor).Attributes & MethodAttributes.MemberAccessMask;

    /// <summary>
    /// Gets whether a subclass in another assembly can use a method, which is not public. A
    /// <c>private protected</c> one is only for the subclasses in its own assembly.
    /// </summary>
    private static bool IsProtectedAccess(MethodAttributes attributes)
        => (attributes & MethodAttributes.MemberAccessMask) is MethodAttributes.Family or MethodAttributes.FamORAssem;

    private static bool IsPublic(MethodDefinition method)
        => (method.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public;

    /// <summary>
    /// The name of the type that <paramref name="definition"/> derives from, or empty strings
    /// if it derives from none or from a constructed generic type.
    /// </summary>
    private static (string Namespace, string Name) GetBaseTypeName(MetadataReader reader, TypeDefinition definition)
    {
        var baseType = definition.BaseType;
        if (baseType.IsNil)
            return ("", "");

        switch (baseType.Kind)
        {
            case HandleKind.TypeDefinition:
                var declared = reader.GetTypeDefinition((TypeDefinitionHandle)baseType);
                return (reader.GetString(declared.Namespace), reader.GetString(declared.Name));
            case HandleKind.TypeReference:
                var referenced = reader.GetTypeReference((TypeReferenceHandle)baseType);
                return (reader.GetString(referenced.Namespace), reader.GetString(referenced.Name));
            default:
                return ("", "");
        }
    }
}
