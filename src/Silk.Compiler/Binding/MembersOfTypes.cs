using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

/// <summary>
/// Looks up the members of a type by their names: its own, those that it inherits, and which one of them a use means. It answers and reports
/// nothing, so it can be asked anywhere, also where code is only tried out.
/// </summary>
/// <param name="types">The types of the program, and the names of types.</param>
/// <param name="unknown">The members that are not known because of an error.</param>
/// <param name="inherited">What the types inherit, and which of it a use means.</param>
/// <param name="core">The .NET types of the program's references.</param>
internal sealed class MembersOfTypes(ProgramTypes types, UnknownMembers unknown, InheritedMembers inherited, CoreTypes core) : IMembersOfTypes
{
    /// <inheritdoc/>
    public FoundMember? FindMember(NamedType type, string name, UseSite site)
    {
        if (type.Definition is not { } definition)
            return null;
        if (NumericConversion.Find(type.Type, name) is { } conversion)
            return new FoundMember(OwnMember.Of(conversion, definition), IsUsable: true);

        FoundMember? hidden = null;
        List<OwnMember> ofInterfaces = [];
        foreach (var declaring in type.Levels.SelectMany(static level => level))
        {
            if (FindOwnMember(definition, declaring, name, site) is not { Member: var member } found)
                continue;
            if (found.IsUsable && !definition.IsInterface)
                return found;

            if (found.IsUsable)
                ofInterfaces.Add(member);
            else if (hidden is null || FindClassOfReceiver(hidden.AsHidden(), site) is null && FindClassOfReceiver(found.AsHidden(), site) is not null)
                hidden = found;
        }

        // Those of interfaces that a class leaves out come after the members of every class.
        var usable = ChooseOfInterfaces(ofInterfaces, site)
            ?? (inherited.LeftOutMembersOf(type, name, site.IsThroughType).FirstOrDefault() is { } leftOut ? OwnMember.Of(leftOut) : null);
        return usable is null ? hidden : new FoundMember(usable, IsUsable: true);
    }

    /// <summary>
    /// Chooses which of <paramref name="members"/>, those of one name that an interface and the ones it extends declare, the use at
    /// <paramref name="site"/> means. Of those that none hides, a value that fits what it goes through comes first, and what doesn't fit last.
    /// </summary>
    private static OwnMember? ChooseOfInterfaces(List<OwnMember> members, UseSite site)
        => members.Where(member => !members.Exists(other => other.DeclaringType.AllInterfaces.Contains(member.DeclaringType))).MinBy(member => member.Kind switch
        {
            OwnMemberKind.PropertyOrField or OwnMemberKind.Event when member.IsStatic == site.IsThroughType => 0,
            // A name alone can mean a static value too.
            OwnMemberKind.PropertyOrField when site.Through == UsedThrough.Either => 1,
            // Some overloads can be static and others not.
            OwnMemberKind.Method => 2,
            _ when member.IsStatic == site.IsThroughType => 2,
            _ => 3,
        });

    /// <summary>
    /// Finds what <paramref name="declaring"/>, one of the types whose members <paramref name="type"/> has, itself declares under
    /// <paramref name="name"/>: one that the code at <paramref name="site"/> can use, or else the one that is closest to being usable there.
    /// </summary>
    private FoundMember? FindOwnMember(MetadataTypeSymbol type, MetadataTypeSymbol declaring, string name, UseSite site)
    {
        List<OwnMember> members = [.. declaring.OwnMembersNamed(name).Where(member => !IsPassedOver(type, member, site.Scope))];
        if (members.Find(member => IsVisible(member, site)) is { } usable)
            return new FoundMember(usable, IsUsable: true);

        var hidden = members.MaxBy(member => (member.Visibility is not null, member.IsStatic == site.IsThroughType));
        return hidden is null ? null : new FoundMember(hidden, IsUsable: false);
    }

    /// <summary>
    /// Gets whether a use on <paramref name="type"/> does not mean <paramref name="member"/>, one that it declares or inherits, because
    /// another member is used instead.
    /// </summary>
    private bool IsPassedOver(MetadataTypeSymbol type, OwnMember member, Scope scope)
        => member.Symbol is MemberSymbol symbol
            && (symbol.IsLeftOut || inherited.IsReplaced(type, symbol) || IsPassedOverStatic(type, symbol as MetadataValueMember, scope));

    /// <summary>
    /// Gets the names of the members and nested types that <paramref name="type"/> has or inherits, in any order. The code may not be able
    /// to use all of them.
    /// </summary>
    public IEnumerable<string> NamesOf(NamedType type)
        => types.HierarchyOf(type)
            .SelectMany(static declaring => declaring.Type is DeclaredTypeSymbol declared ? (IEnumerable<NamedTypeSymbol>)[declared] : declaring.Levels.SelectMany(static level => level))
            .Concat(type.InheritingType?.AllInterfaces ?? [])
            .Append(core.Object)
            .SelectMany(static declaring => declaring.NamesOfMembers)
            .Concat(NumericConversion.NamesFor(type.Type));

    /// <summary>
    /// Gets the declaration that a use of <paramref name="member"/> at <paramref name="site"/> means: the one that it overrides where the code
    /// can't use the override or its setter. On <c>super</c> it is the member itself, whose own accessors run.
    /// </summary>
    private static ValueMemberSymbol UsableDeclarationOf(ValueMemberSymbol member, bool isSuper, UseSite site)
    {
        if (isSuper)
            return member;

        var usable = FindDeclaration(member, static declared => declared.Obstacle is null) ?? member;
        return usable.HasSetter ? FindDeclaration(usable, declared => declared.HasSetter && IsSetterVisible(declared, site)) ?? usable : usable;

        static ValueMemberSymbol? FindDeclaration(ValueMemberSymbol member, Func<ValueMemberSymbol, bool> isUsable)
        {
            for (var declared = member; declared is not null; declared = declared.Overridden)
            {
                if (isUsable(declared))
                    return declared;
            }

            return null;
        }
    }

    /// <summary>
    /// Gets the methods <paramref name="name"/> of <paramref name="type"/> that are visible in
    /// <paramref name="scope"/> by lookup level, innermost first. There is one for each of the
    /// classes that a class of the program extends, also without methods, one for all the interfaces that a type of the
    /// program has, whose order a call finds itself, and those of
    /// <c>Any</c> are the last. The conversion members that the compiler supplies
    /// come before those of .NET. An override takes the place of the method that it overrides, at the level that first
    /// declared it, except as <see cref="IsAtLevelOfOverridden"/> says.
    /// </summary>
    /// <param name="type">The type of the value, or the type itself, that the methods are used through.</param>
    /// <param name="name">The name.</param>
    /// <param name="isStatic">
    /// Whether they are used through the type itself, or <see langword="null"/> if a static one is and any other is used
    /// through a value of exactly that type.
    /// </param>
    /// <param name="scope">The scope of the use.</param>
    public List<ImmutableArray<FunctionSymbol>> MethodsOf(NamedType type, string name, bool? isStatic, Scope scope)
    {
        var site = UseSite.Of(type, isStatic ?? false, scope);
        List<ImmutableArray<FunctionSymbol>> levels = [];
        ImmutableArray<FunctionSymbol> ofAny = [];
        var isDotNet = false;
        ImmutableArray<FunctionSymbol> leftOut = [];
        // For each overridden method, the override of it that a call names.
        Dictionary<FunctionSymbol, FunctionSymbol> overrides = [];
        foreach (var declaring in types.HierarchyOf(type))
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                var level = ImmutableArray.CreateBuilder<FunctionSymbol>();
                foreach (var method in declared.FindMethods(name).Where(method => !declared.IsMethodOfAny(method)))
                {
                    // The code in a base class may not be able to use the override itself, only what it overrides. A call
                    // on 'super' names the method that runs.
                    var named = overrides.GetValueOrDefault(method) is { } overriding && (type.IsSuper || IsVisible(overriding, site) || !IsVisible(method, site)) ? overriding : method;
                    if (method is MethodSymbol { Overridden: { } overridden })
                        overrides.Add(overridden, named);
                    if (!IsAtLevelOfOverridden(method) && IsVisible(named, site))
                        level.Add(named);
                }

                levels.Add(level.DrainToImmutable());
                ofAny = [.. declared.FindMethods(name).Where(method => declared.IsMethodOfAny(method) && IsVisible(method, site)).Select(OverrideOf)];
                continue;
            }

            if (NumericConversion.Find(declaring.Type, name) is { } conversion)
                levels.Add([conversion]);

            // They include those of `Any`.
            levels.AddRange(declaring
                .FindMembers(owner => owner.MethodsNamed(name).Where(method => IsVisible(method, site) && !inherited.IsReplaced(declaring.Definition!, method)))
                .Select(level => level.Select(OverrideOf).ToImmutableArray()));
            ofAny = [];
            isDotNet = true;
            leftOut =
            [
                .. inherited.LeftOutMembersOf(
                    declaring with { PlainSuperOf = type.PlainSuperOf },
                    name,
                    site.IsThroughType,
                    member => overrides.Keys.Any(overridden => overridden.IsLeftOut && MemberSignatures.AreSameMember(member, overridden)))
                    .OfType<FunctionSymbol>(),
            ];
        }

        var ofInterfaces = inherited.MethodsFromInterfaces(type, name, leftOut, site);
        if (type.Type is InterfaceSymbol extending)
            ofInterfaces = [.. ofInterfaces, .. StaticMethodsOfInterfaces(extending, name, scope)];
        // The last level of a .NET class is that of `Any`.
        if (!ofInterfaces.IsEmpty || type.InheritingType is not null)
            levels.Insert(isDotNet ? levels.Count - 1 : levels.Count, ofInterfaces);
        levels.Add(ofAny);
        return levels;

        // The .NET classes between the one that first declares a method and the closest may override it too. The override does
        // not replace a method that the overridden one hides, but hides it as well, with its own parameter names.
        FunctionSymbol OverrideOf(FunctionSymbol method)
        {
            if (method is not MetadataMethod dotNet)
                return method;

            var overriding = overrides.FirstOrDefault(pair => pair.Key is MetadataMethod overridden && overridden.DeclaringType.RunTheSame(overridden, dotNet)).Value;
            if (overriding is not null && (type.IsSuper || IsVisible(overriding, site)))
                return overriding;

            return dotNet.Hiders.IsEmpty ? dotNet : dotNet.HiddenBy([.. dotNet.Hiders.Select(OverrideOf)]);
        }
    }

    /// <summary>
    /// Gets the indexers of <paramref name="type"/> that the code at <paramref name="site"/> can use, by lookup level, innermost first.
    /// </summary>
    public IEnumerable<IEnumerable<FunctionSymbol>> IndexersOf(NamedType type, UseSite site)
        => type.Definition is not { } definition ? []
            : type
                .FindMembers(declaring => declaring.Indexers.Concat(declaring.ProtectedIndexers)
                    .Where(indexer => IsVisible(indexer, site) && !inherited.IsReplaced(definition, indexer)))
                .Select(static level => level.AsEnumerable<FunctionSymbol>());

    /// <summary>
    /// Gets whether a subscript of a value of <paramref name="type"/> may mean an indexer that is not known: one of a supertype that is not
    /// known, or a subscript that the program declares, which has been reported.
    /// </summary>
    public bool MayMeanUnknownIndexer(TypeSymbol type)
        => type is DeclaredTypeSymbol declared
            && (declared.HasUnknownSupertypes || types.SelfAndSupertypesOf(declared).Any(static declaring => declaring.Declaration.Members.Any(static member => member is SubscriptDeclaration)));

    /// <summary>
    /// Finds why <paramref name="type"/> has no indexer that the code at <paramref name="site"/> can use, or returns <see langword="null"/>
    /// if it has none at all. The reasons come in the order of <see cref="LookUpUnusable"/>.
    /// </summary>
    public MissingMember? FindReasonNotToIndex(NamedType type, UseSite site)
    {
        var hidden = type.Levels
            .SelectMany(static level => level)
            .Select(static declaring => declaring.FindHiddenIndexerVisibility() is { } visibility ? new HiddenMember(declaring.SilkType, visibility, Member: null) : null)
            .OfType<HiddenMember>();
        return (type.Definition is { } definition ? inherited.FindIndexersOnlyInInterfaces(definition) : null)
            ?? (ClosestToUsable(hidden, site) is { } closest ? new MissingMember.Inaccessible(closest, site) : null)
            ?? FindMissingBaseType(type, MetadataIndexer.SilkName);
    }

    /// <summary>
    /// Finds the base type of <paramref name="type"/> that the references do not have, and that may have the member <paramref name="name"/>.
    /// </summary>
    private static MissingMember? FindMissingBaseType(NamedType type, string name)
        => type.Definition is { LookupLevels.Missing: { } missing } definition ? new MissingMember.Unusable(definition, name, missing) : null;

    /// <summary>
    /// Gets whether <paramref name="method"/>, one of a type of the program, is looked up at the level that first declared what it
    /// overrides, and not at that of its own type. One that implements a member of an interface counts as declared
    /// by its own type, also if the program knows that member only as an abstract one of a library's class.
    /// </summary>
    public static bool IsAtLevelOfOverridden(FunctionSymbol method)
        => method is MethodSymbol { Overridden: { } overridden } && !overridden.IsLeftOut || method is MethodSymbol { IsOverrideInInterface: true };

    /// <summary>
    /// Gets the static members <paramref name="name"/>, nested types included, that <paramref name="type"/>, an interface of the program that
    /// does not declare the name itself, has from .NET interfaces.
    /// </summary>
    private static IEnumerable<OwnMember> StaticMembersOfInterfaces(InterfaceSymbol type, string name, Scope scope)
        =>
        [
            .. StaticValuesOf(type.AllInterfaces, name, scope).Concat<MemberSymbol>(StaticMethodsOfInterfaces(type, name, scope)).Select(static member => OwnMember.Of(member)),
            .. ProgramTypes.InterfacesWith(type.AllInterfaces, name, scope)
                .SelectMany(declaring => declaring.OwnMembersNamed(name))
                .Where(static member => member is { IsPublic: true, IsStatic: true, Kind: OwnMemberKind.Event or OwnMemberKind.NestedType or OwnMemberKind.GenericNestedType }),
        ];

    /// <summary>
    /// Gets the static properties, fields and constants <paramref name="name"/> of <paramref name="interfaces"/> that the code
    /// in <paramref name="scope"/> can use, without those that a member of an interface which extends theirs hides. Those that
    /// no program can use are there only if there is no other.
    /// </summary>
    public static List<MetadataValueMember> StaticValuesOf(IEnumerable<NamedTypeSymbol> interfaces, string name, Scope scope)
    {
        List<MetadataValueMember> values =
        [
            .. ProgramTypes.InterfacesWith(interfaces, name, scope)
                .SelectMany(type => type.OwnMembersNamed(name))
                .Where(static member => member is { IsPublic: true, IsStatic: true })
                .Select(static member => member.Symbol)
                .OfType<MetadataValueMember>(),
        ];
        return values.FindAll(static value => value.Obstacle is null) is { Count: > 0 } usable ? usable : values;
    }

    /// <summary>
    /// Gets the static methods <paramref name="name"/> of the .NET interfaces that <paramref name="type"/> extends and that the
    /// code in <paramref name="scope"/> can use. One that another hides, also one that is not static, has that among its
    /// <see cref="MetadataFunction.Hiders"/>.
    /// </summary>
    public static IEnumerable<MetadataMethod> StaticMethodsOfInterfaces(InterfaceSymbol type, string name, Scope scope)
    {
        ImmutableArray<MetadataTypeSymbol> extended = [.. type.AllInterfaces.OfType<MetadataTypeSymbol>().Where(extending => IsVisible(extending, scope))];
        return new LookupLevels([[], extended], TypeArguments: [], Missing: null)
            .FindMembers(declaring => declaring.Methods.Where(method => method.IsNamed(name)))[LookupLevels.ExtendedInterfaces]
            .Where(static method => method.IsStatic);
    }

    /// <summary>
    /// Gets whether a use of <paramref name="value"/>, one that <paramref name="type"/> declares or inherits, does not mean it
    /// because it is static and the type is an interface of another assembly: another one of its interfaces hides it, or no
    /// program can use it and another one has a static member of the name that can be used (see <see cref="StaticValuesOf"/>).
    /// </summary>
    private bool IsPassedOverStatic(MetadataTypeSymbol type, MetadataValueMember? value, Scope scope)
        => type.IsInterface
            && value is { IsStatic: true }
            && value.DeclaringType != type
            && !StaticValuesOf(type.AllInterfaces.Prepend(type), value.Name, scope).Contains(value);

    /// <summary>
    /// Finds <paramref name="member"/>, a static property, field or constant that <paramref name="type"/>, an interface, has, unless
    /// it also has another one from an unrelated interface.
    /// </summary>
    private static MemberLookup UnlessAmbiguousStatic(NamedTypeSymbol type, ValueMemberSymbol member, Scope scope)
        => member.ContainingType is { IsInterface: true }
            && StaticValuesOf(type.AllInterfaces.Prepend(type), member.Name, scope).Find(value => value != member) is { } other
                ? new MemberLookup.Ambiguous([member, other])
                : new MemberLookup.Found(member);

    /// <summary>
    /// Finds the innermost member <paramref name="name"/> of <paramref name="type"/> that is visible to the code at <paramref name="site"/>: in
    /// the type, its base classes, its interfaces and then <c>Any</c>. Nested types are passed over, because a use of a value never means one.
    /// </summary>
    public OwnMember? FindVisible(NamedType type, string name, UseSite site)
        => types.HierarchyOf(type).Select(declaring => FindDeclared(declaring, name, site)).FirstOrDefault(static member => member is not null)
            ?? FindInInterfaces(type, name, site)
            ?? (type.Type is DeclaredTypeSymbol declared && declared.FindMethods(name).FirstOrDefault(method => IsVisible(method, site)) is { } ofAny ? OwnMember.Of(ofAny) : null);

    /// <summary>
    /// Finds the member that <see cref="FindVisible"/> does among those that <paramref name="type"/> has only from interfaces. Only an interface
    /// has static ones from them.
    /// </summary>
    private OwnMember? FindInInterfaces(NamedType type, string name, UseSite site)
    {
        List<OwnMember> members = [];
        if (inherited.FindInterfaceWith(type, name, site) is { } declaring && FindDeclared(NamedTypeOf(declaring), name, site) is { } ofObject)
            members.Add(ofObject);
        if (type.Type is InterfaceSymbol extending)
            members.AddRange(StaticMembersOfInterfaces(extending, name, site.Scope));
        return ChooseOfInterfaces(members, site) is { IsNestedType: false } member ? member : null;
    }

    /// <summary>
    /// Finds the member that <see cref="FindVisible"/> does among those that <paramref name="type"/> itself declares. A .NET type also has
    /// those that it inherits, but only its innermost member of the name: what a library hides stays hidden.
    /// </summary>
    private OwnMember? FindDeclared(NamedType type, string name, UseSite site)
        => type.Type is DeclaredTypeSymbol declared
            ? declared.OwnMembersNamed(name).FirstOrDefault(member => !member.IsNestedType && IsVisible(member, site))
            : FindMember(type, name, site) is { IsUsable: true, Member: { IsNestedType: false } member } ? member : null;

    /// <inheritdoc/>
    public bool DeclaresMember(NamedType type, string name, UseSite site)
        => type.Type is DeclaredTypeSymbol declared
            ? HasFailed(declared, name) || KnownMembersOf(declared, name).Any(member => IsVisible(member, site))
            : FindMember(type, name, site) is { IsUsable: true };

    /// <summary>
    /// Gets what <paramref name="type"/> itself declares under <paramref name="name"/>. Of nested types that failed, for example two of one
    /// name, it is not known which the name means, so they are not there.
    /// </summary>
    private IEnumerable<OwnMember> KnownMembersOf(DeclaredTypeSymbol type, string name)
        => type.OwnMembersNamed(name).Where(member => !member.IsNestedType || types.BodyOf(type).LookupLocalType(name) is DeclaredTypeSymbol);

    /// <summary>
    /// Gets whether <paramref name="name"/> after <paramref name="type"/> and a dot, or after a value of it, means something that the code at
    /// <paramref name="site"/> can use, also a nested type or a member that failed.
    /// </summary>
    public bool HasMemberOrType(NamedType type, string name, UseSite site)
        => FindVisible(type, name, site) is not null
            || types.HierarchyOf(type).Any(declaring => DeclaresMember(declaring, name, site) || types.FindOwnNestedType(declaring, name, site.Scope) is not null)
            || unknown.MayMeanFailed(type, name);

    /// <summary>
    /// Gets whether <paramref name="type"/> itself has a member or nested type <paramref name="name"/> with an error, so that what the name
    /// means is not known. Whether an interface has such a type is known only for it and those that it extends together.
    /// </summary>
    private bool HasFailed(DeclaredTypeSymbol type, string name)
        => unknown.HasFailed(type, name) || type is not InterfaceSymbol && types.BodyOf(type).LookupLocalType(name) == TypeSymbol.Error;

    /// <summary>
    /// Finds what <paramref name="name"/> means on an object of <paramref name="type"/> in <paramref name="scope"/>: a property or field that is
    /// not static, or such a method. If <paramref name="isCall"/>, a method comes first, also one that something else hides, as in C#.
    /// </summary>
    public OwnMember? FindMemberOfObject(NamedType type, string name, Scope scope, bool isCall = false)
    {
        var visible = FindVisible(type, name, UseSite.Of(type, isStatic: false, scope));
        var method = isCall || visible is { Kind: OwnMemberKind.Method }
            ? MethodsOf(type, name, isStatic: false, scope).SelectMany(static level => level).FirstOrDefault(static method => !method.IsStatic)
            : null;
        return method is not null ? OwnMember.Of(method)
            : visible is { Kind: OwnMemberKind.PropertyOrField, IsStatic: false } ? visible
            : null;
    }

    /// <summary>
    /// Gets whether a call of <paramref name="name"/> after <paramref name="type"/> and a dot can mean a static method.
    /// </summary>
    public bool HasStaticMethod(NamedType type, string name, Scope scope)
        => MethodsOf(type, name, isStatic: null, scope).Exists(static level => level.Any(static method => method.IsStatic));

    /// <summary>
    /// Finds the member <paramref name="name"/> of <paramref name="type"/>, its own or an inherited one, that is not visible to the code at
    /// <paramref name="site"/>, which can use no other one of the name, or returns <see langword="null"/> if there is none.
    /// </summary>
    private MissingMember.Inaccessible? FindInaccessible(DeclaredTypeSymbol type, string name, UseSite site)
        => FindHiddenMember(type, name, site) is { } hidden ? new(hidden, site) : null;

    /// <inheritdoc/>
    public HiddenMember? FindHiddenMember(DeclaredTypeSymbol type, string name, UseSite site)
    {
        var hidden = types.HierarchyOf(NamedTypeOf(type)).SelectMany(declaring => FindHiddenMembers(declaring, name, site));
        return ClosestToUsable(hidden.Concat(FindHiddenInInterfaces(type, name, site)), site);
    }

    /// <summary>
    /// Finds the property, methods or nested type <paramref name="name"/> that <paramref name="type"/> itself has and that
    /// the code at <paramref name="site"/> cannot use. In an interface that the code cannot use, that is every one, and its
    /// visibility is the one of the interface. A .NET type also has those that it inherits, and gives only one of them.
    /// </summary>
    public IEnumerable<HiddenMember> FindHiddenMembers(NamedType type, string name, UseSite site)
    {
        if (type.Type is not DeclaredTypeSymbol declared)
            return FindMember(type, name, site) is { IsUsable: false } found ? [found.AsHidden()] : [];

        var around = declared is InterfaceSymbol ? FindHiddenAround(declared, site.Scope) : null;
        return KnownMembersOf(declared, name)
            .Where(member => !IsVisible(member, site))
            .Select(member => new HiddenMember(declared, around?.Visibility.Keyword ?? member.VisibilityKeyword, member.Symbol));
    }

    /// <summary>
    /// Finds the members <paramref name="name"/> of the interfaces that <paramref name="type"/> has, as
    /// <see cref="FindHiddenMembers"/> does. Only an interface inherits those that are static or types.
    /// </summary>
    public IEnumerable<HiddenMember> FindHiddenInInterfaces(DeclaredTypeSymbol type, string name, UseSite site)
        => type.AllInterfaces.Select(NamedTypeOf)
            // The program is not told about an interface of a library that it cannot use.
            .Where(extended => extended.Definition is not { } library
                || IsVisible(library, site.Scope) && (type is InterfaceSymbol || FindMember(extended, name, site) is { Member.IsStatic: false }))
            .SelectMany(extended => FindHiddenMembers(extended, name, site));

    /// <summary>
    /// Finds the member <paramref name="name"/> of <c>Any</c> if it is not public, so that the code in <paramref name="scope"/> cannot use it
    /// on a type of the program that has no other one of the name, or returns <see langword="null"/>. Another receiver would not help.
    /// </summary>
    private MissingMember? FindInaccessibleOfAny(string name, Scope scope)
        => core.Object.OwnMembersNamed(name).FirstOrDefault() is { IsPublic: false } member
            ? new MissingMember.Inaccessible(new FoundMember(member, IsUsable: false).AsHidden(), new UseSite(scope, Receiver: null))
            : null;

    /// <summary>
    /// Finds the .NET member <paramref name="name"/> that <paramref name="type"/> inherits and that no program can use yet (see
    /// <see cref="ProgramTypes.FindUnusableInheritedMember"/>), or returns <see langword="null"/> if there is none.
    /// </summary>
    private MissingMember? FindUnusable(DeclaredTypeSymbol type, string name, Scope scope)
        => types.FindUnusableInheritedMember(type, name, scope) is var (declaring, obstacle) ? new MissingMember.Unusable(declaring, name, obstacle) : null;

    /// <summary>
    /// Looks up the property, field, constant or methods <paramref name="name"/> of <paramref name="type"/>.
    /// </summary>
    /// <param name="type">The type of the value, or the type itself, that the member is used through.</param>
    /// <param name="name">The name.</param>
    /// <param name="isStatic">Whether it is used through the type itself.</param>
    /// <param name="scope">The scope of the use.</param>
    /// <param name="isCall">Whether the program calls it. A value of the other kind is then found, because it can't be called either way.</param>
    public MemberLookup LookUpMemberOfType(NamedType type, string name, bool isStatic, Scope scope, bool isCall = false)
    {
        if (MayMeanUnknown(type, name, isStatic, scope))
            return new MemberLookup.Unknown();

        var site = UseSite.Of(type, isStatic, scope);
        switch (FindVisible(type, name, site))
        {
            case { Kind: OwnMemberKind.Event, DeclaringType: var declaring }:
                return new MemberLookup.Missing(new MissingMember.Unusable(declaring, name, MemberObstacle.Events));
            case { Symbol: ValueMemberSymbol declared }:
                var member = UsableDeclarationOf(declared, type.IsSuper, site);
                return member.Obstacle is { } obstacle ? new MemberLookup.Missing(new MissingMember.Unusable(declared.ContainingType!, name, obstacle))
                    : member.IsStatic != isStatic && !isCall ? new MemberLookup.Missing(new MissingMember.OfOtherKind(member.IsStatic))
                    : UnlessAmbiguous(type, member, site);
            case { Kind: OwnMemberKind.Method }:
                var method = MethodsOf(type, name, isStatic, scope).SelectMany(static level => level).FirstOrDefault(method => method.IsStatic == isStatic);
                return method is not null ? new MemberLookup.Found(method) : new MemberLookup.Missing(new MissingMember.OfOtherKind(!isStatic));
            default:
                return LookUpUnusable(type, name, isCall, site);
        }
    }

    /// <summary>
    /// Looks up why the code at <paramref name="site"/> can use no member <paramref name="name"/> of <paramref name="type"/>. A method may be
    /// meant if <paramref name="isCall"/>.
    /// </summary>
    private MemberLookup LookUpUnusable(NamedType type, string name, bool isCall, UseSite site)
    {
        // A nested type that failed has been reported.
        if (types.FindNestedType(type, name, site.Scope) is { Type: var nested })
            return nested == TypeSymbol.Error ? new MemberLookup.Unknown() : new MemberLookup.Missing(new MissingMember.OfOtherKind(IsStatic: true));

        var declared = type.InheritingType as DeclaredTypeSymbol;
        // On 'super' alone, what the code's own type may inherit has been considered.
        if (declared is not null && type.PlainSuperOf is null && unknown.MayInherit(declared, name, site.IsThroughType))
            return new MemberLookup.Unknown();
        if (!site.IsThroughType && inherited.LookUpExplicit(type, name, isCall, site) is { } @explicit)
            return @explicit;

        var reason = declared is not null
            ? FindInaccessible(declared, name, site) ?? FindUnusable(declared, name, site.Scope) ?? FindInaccessibleOfAny(name, site.Scope)
            : FindMember(type, name, site) switch
            {
                { IsUsable: false } hidden => new MissingMember.Inaccessible(hidden.AsHidden(), site),
                { Member: { Kind: OwnMemberKind.GenericNestedType, DeclaringType: var declaring } } => new MissingMember.Unusable(declaring, name, MemberObstacle.GenericTypes),
                _ => FindMissingBaseType(type, name),
            };
        return new MemberLookup.Missing(reason ?? new MissingMember.NotFound());
    }

    /// <summary>
    /// Finds <paramref name="member"/>, a property, field or constant that a use at <paramref name="site"/> on <paramref name="type"/> means,
    /// unless it can also mean one of another interface.
    /// </summary>
    private MemberLookup UnlessAmbiguous(NamedType type, ValueMemberSymbol member, UseSite site)
        => !member.IsStatic ? inherited.UnlessAmbiguous(type, member, site)
            : type.Type is NamedTypeSymbol { IsInterface: true } named ? UnlessAmbiguousStatic(named, member, site.Scope)
            : new MemberLookup.Found(member);

    /// <summary>
    /// Looks up the member of <paramref name="type"/> that the name <paramref name="name"/> alone means in its code, its own or an inherited
    /// one. If <paramref name="isStatic"/>, there is no <c>self</c> yet, so that it can mean only a static one. The code is in
    /// <paramref name="scope"/>.
    /// </summary>
    public MemberLookup LookUpMember(DeclaredTypeSymbol type, string name, bool isStatic, Scope scope)
    {
        var named = NamedTypeOf(type);
        var site = new UseSite(scope, type);
        if (unknown.MayMeanFailed(type, name))
            return new MemberLookup.Unknown();
        if (FindVisible(named, name, site) is not { Symbol: MemberSymbol member })
            return new MemberLookup.Missing(new MissingMember.NotFound());
        if (MayUseUnknownMember(named, name, isStatic, scope))
            return new MemberLookup.Unknown();

        // One with an obstacle is found, whichever is meant, so that its use reports the obstacle.
        return member is not ValueMemberSymbol value ? new MemberLookup.Found(member)
            : UsableDeclarationOf(value, isSuper: false, site) is { Obstacle: null } usable ? UnlessAmbiguous(named, usable, site)
            : new MemberLookup.Found(value);
    }

    /// <summary>
    /// Finds the innermost type around <paramref name="type"/> in whose own code <paramref name="name"/> alone would mean a member. The search
    /// stops at a type that may inherit one that is not known.
    /// </summary>
    /// <returns>The type and whether its member failed, or <see langword="null"/> if no type has one.</returns>
    public (DeclaredTypeSymbol Outer, bool HasFailed)? FindTypeAroundWith(DeclaredTypeSymbol type, string name, Scope scope)
    {
        for (var inner = type; inner.DeclaringType is { } outer && !unknown.MayInherit(inner, name, isStatic: false); inner = outer)
        {
            var hasFailed = unknown.MayMeanFailed(outer, name);
            if (hasFailed || FindVisible(NamedTypeOf(outer), name, new UseSite(scope, outer)) is { Symbol: MemberSymbol })
                return (outer, hasFailed);
        }

        return null;
    }

    /// <summary>
    /// Looks up the member or nested type <paramref name="name"/> of <paramref name="type"/>, whose code is in <paramref name="scope"/>, or
    /// of a type around it, that this code cannot use by the name alone. Returns <see langword="null"/> if there is none.
    /// </summary>
    public MemberLookup? LookUpUnusableName(DeclaredTypeSymbol type, string name, bool isCall, Scope scope)
        => inherited.LookUpExplicit(NamedTypeOf(type), name, isCall, new UseSite(scope, type))
            ?? MemberLookup.MissingIf(
                type.SelfAndTypesAround.Select(around => FindInaccessible(around, name, new UseSite(scope, around))).FirstOrDefault(static reason => reason is not null)
                ?? (types.FindHiddenInheritedType(name, scope) is { } hidden ? new MissingMember.Inaccessible(hidden, new UseSite(scope, Receiver: null)) : null)
                ?? type.SelfAndTypesAround.Select(around => FindUnusable(around, name, scope)).FirstOrDefault(static reason => reason is not null)
                ?? FindInaccessibleOfAny(name, scope));

    /// <summary>
    /// Gets whether the member <paramref name="name"/>, used on <paramref name="type"/> or on a value of it, may be one that is not known: one
    /// that failed (see <see cref="UnknownMembers.MayMeanFailedOrUndecided"/>), or one of a supertype that is not known (see
    /// <see cref="MayUseUnknownMember"/>).
    /// </summary>
    public bool MayMeanUnknown(NamedType type, string name, bool isStatic, Scope scope)
        => MayUseUnknownMember(type, name, isStatic, scope) || unknown.MayMeanFailedOrUndecided(type, name);

    /// <summary>
    /// Gets whether the member <paramref name="name"/>, used on <paramref name="type"/> or on a value of it and not called, may be one
    /// that is not known. That is so if a supertype that is not known may have it, unless a type that has that supertype declares the
    /// member itself. On <c>super</c>, what the code's own type lists beside the base class counts only if that has no such member.
    /// </summary>
    private bool MayUseUnknownMember(NamedType type, string name, bool isStatic, Scope scope)
    {
        var site = UseSite.Of(type, isStatic, scope);
        return type.PlainSuperOf is { } user && !HasMemberOrType(type with { PlainSuperOf = null }, name, site) ? unknown.MayInherit(user, name, isStatic)
            : type.Type is DeclaredTypeSymbol declared && unknown.MayInherit(declared, name, isStatic, hiding => Declares(hiding, name, isUsedOn: hiding == declared, site));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> itself declares a member <paramref name="name"/> that is meant instead of one that it
    /// inherits. If the member <paramref name="isUsedOn"/> the type itself, any one is. A type that inherits it may have the name from
    /// elsewhere too if the code at <paramref name="site"/> cannot use the member, or if it is an <c>override</c> in an interface.
    /// </summary>
    private bool Declares(DeclaredTypeSymbol type, string name, bool isUsedOn, UseSite site)
        => !unknown.HasFailed(type, name)
            && (types.BodyOf(type).LookupLocalType(name) is DeclaredTypeSymbol nested && (isUsedOn || IsVisible(nested, site.Scope))
                || types.MembersOf(type).LookupLocalValueCandidates(name).OfType<MemberSymbol>().Any(member => isUsedOn
                    || IsVisible(member, site) && !(type is InterfaceSymbol && member.IsMarkedOverride)));

    private NamedType NamedTypeOf(TypeSymbol type) => NamedType.Of(type, core);

    /// <summary>
    /// Gets the properties <paramref name="name"/> that <paramref name="type"/> inherits, from the closest base class out:
    /// each a <see cref="PropertySymbol"/>, or a <see cref="MetadataProperty"/>, which is the last. Those that it cannot
    /// use (see <see cref="InheritedMembers.IsInherited(PropertySymbol, DeclaredTypeSymbol)"/>) are not among them, and neither are the
    /// .NET ones that a subclass in another assembly cannot use.
    /// </summary>
    public IEnumerable<ValueMemberSymbol> InheritedPropertiesOf(DeclaredTypeSymbol type, string name)
    {
        foreach (var property in inherited.InheritedPropertiesOfProgram(type, name))
            yield return property;

        // The base classes of .NET come after those of the program.
        foreach (var declaring in types.HierarchyOf(NamedTypeOf(type)).Where(static declaring => declaring.Type is not DeclaredTypeSymbol))
        {
            // A use means the property of an interface or a base class instead, but the override is one of both.
            if (declaring.Definition?.LeftOutMembers.FirstOrDefault(member => member.Name == name && inherited.IsInheritedIfLeftOut(declaring, member)) is ValueMemberSymbol leftOut)
            {
                yield return leftOut;
            }
            else if (FindMember(declaring, name, new UseSite(types.MembersOf(type), type)) is { Member.Symbol: MetadataProperty { IsVisibleToDerivedTypes: true } dotNet })
            {
                yield return dotNet;
                yield break;
            }
        }
    }
}
