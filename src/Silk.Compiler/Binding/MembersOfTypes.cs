using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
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
/// <param name="topLevelScope">The scope of the program outside of its types.</param>
internal sealed class MembersOfTypes(ProgramTypes types, UnknownMembers unknown, InheritedMembers inherited, CoreTypes core, TopLevelScope topLevelScope) : IMembersOfTypes
{
    /// <inheritdoc/>
    public FoundMember? FindMember(NamedType type, string name, UseSite? site = null)
    {
        if (type.Definition is { } definition && NumericConversion.Find(type.Type, name) is not null)
            return new FoundMember(definition, Member: null, IsUsable: true);

        FoundMember? hidden = null;
        FoundMember? ofMethods = null;
        // The first static member or type of interfaces where the use is on a value, or the first other one where it is through the type.
        FoundMember? ofOtherKind = null;
        foreach (var declaring in type.Levels.SelectMany(static level => level))
        {
            if (HasMethodInLibrary(type.Definition, declaring, name) || site is { } use && ProtectedMethodsOf(declaring, name, use).Any())
            {
                ofMethods ??= new FoundMember(declaring, Member: null, IsUsable: true);
                if (type.Definition is not { IsInterface: true })
                    return ofMethods;
                continue;
            }

            if (declaring.FindOtherMember(name) is not { } member || ofOtherKind?.Declaring.AllInterfaces.Contains(declaring) is true)
                continue;

            var value = member.Kind == MetadataMemberKind.PropertyOrField ? declaring.FindValueMember(name) : null;
            if (value is not null
                && (inherited.IsReplaced(type.Definition!, value) || IsPassedOverStatic(type.Definition!, value, site?.Scope ?? topLevelScope) || value.IsLeftOut))
            {
                continue;
            }

            var found = new FoundMember(declaring, member, member.IsPublic || site is { } other && IsProtectedMemberUsable(declaring, member, other));
            if (found.IsUsable && declaring.IsInterface && site is { } place && member.IsStatic != place.IsThroughType)
            {
                ofOtherKind ??= found;
                continue;
            }

            if (found.IsUsable && (ofMethods is null || member.Kind == MetadataMemberKind.PropertyOrField))
                return found;
            if (hidden is null || site is { } here && FindClassOfReceiver(hidden.AsHidden(), here) is null && FindClassOfReceiver(found.AsHidden(), here) is not null)
                hidden = found;
        }

        if (ofOtherKind is not null && (ofMethods is null || ofOtherKind.Member?.Kind == MetadataMemberKind.PropertyOrField))
            return ofOtherKind;

        // Those of interfaces come after the members of every class.
        return ofMethods ?? inherited.LeftOutMembersOf(type, name, isThroughType: site is { IsThroughType: true }).FirstOrDefault() switch
        {
            MetadataMethod method => new FoundMember(method.DeclaringType, Member: null, IsUsable: true),
            MetadataProperty property => new FoundMember(property.DeclaringType, property.DeclaringType.FindOtherMember(name), IsUsable: true),
            _ => hidden,
        };
    }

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
    /// Gets whether <paramref name="declaring"/>, which <paramref name="type"/> is or derives from, has a public method
    /// <paramref name="name"/> that <paramref name="type"/> does not only have through the interface.
    /// </summary>
    private bool HasMethodInLibrary(MetadataTypeSymbol? type, MetadataTypeSymbol declaring, string name)
        => declaring.MethodsNamed(name).Any(method => !(type is not null && inherited.IsReplaced(type, method)));

    /// <summary>
    /// Gets the <c>protected</c> methods <paramref name="name"/> that <paramref name="declaring"/> itself declares and that
    /// the code at <paramref name="site"/> can use. Finalizers are no members in Silk.
    /// </summary>
    private static IEnumerable<MetadataMethod> ProtectedMethodsOf(MetadataTypeSymbol declaring, string name, UseSite site)
        => declaring.ProtectedMethods.Where(method => method.IsNamed(name)
            && method is not { Name: "Finalize", Parameters: [], IsVirtual: true }
            && IsUsableInSubclass(declaring, site.ForMember(method.IsStatic)));

    /// <summary>
    /// Gets whether <paramref name="member"/> of <paramref name="declaring"/>, one that is not a method, is a
    /// <c>protected</c> one that the code at <paramref name="site"/> can use.
    /// </summary>
    private static bool IsProtectedMemberUsable(MetadataTypeSymbol declaring, MetadataMember member, UseSite site)
    {
        if (member.Kind == MetadataMemberKind.Method || member.Visibility != Visibility.Protected.Keyword)
            return false;

        return IsUsableInSubclass(declaring, site.ForMember(member.IsStatic));
    }

    /// <summary>
    /// Gets the property, field or constant <paramref name="name"/>, which <paramref name="declaring"/>
    /// declares. An override that no program can use leaves the property it overrides, whose accessors
    /// run the override, unless it is used on <c>super</c>.
    /// </summary>
    private static ValueMemberSymbol FindUsableMember(MetadataTypeSymbol declaring, string name, bool isSuper = false)
    {
        var member = declaring.FindValueMember(name)
            ?? throw new UnreachableException($"'{declaring.FullName}' has a member '{name}'.");
        if (member.Obstacle is null || isSuper)
            return member;

        for (var overridden = member.Overridden; overridden is not null; overridden = overridden.Overridden)
        {
            if (overridden.Obstacle is null)
                return overridden;
        }

        return member;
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
                .FindMembers(owner => owner.MethodsNamed(name).Where(method => !inherited.IsReplaced(declaring.Definition!, method)).Concat(ProtectedMethodsOf(owner, name, site)))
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
    /// Gets whether <paramref name="method"/>, one of a type of the program, is looked up at the level that first declared what it
    /// overrides, and not at that of its own type. One that implements a member of an interface counts as declared
    /// by its own type, also if the program knows that member only as an abstract one of a library's class.
    /// </summary>
    public static bool IsAtLevelOfOverridden(FunctionSymbol method)
        => method is MethodSymbol { Overridden: { } overridden } && !overridden.IsLeftOut || method is MethodSymbol { IsOverrideInInterface: true };

    /// <summary>
    /// Finds which of the .NET interfaces that <paramref name="type"/> extends the static member <paramref name="name"/> is
    /// one of, for an interface of the program that does not declare the name itself. Where one has a method and another a
    /// property, it is the property, because a call finds the method itself (see <see cref="StaticMethodsOfInterfaces"/>).
    /// </summary>
    /// <returns>The interface, or <see langword="null"/> if there is none or if <paramref name="type"/> is any other type.</returns>
    public MetadataTypeSymbol? FindInterfaceWithStatic(NamedType type, string name, UseSite site)
    {
        if (type.Type is not InterfaceSymbol extending)
            return null;

        return StaticValuesOf(extending.AllInterfaces, name, site.Scope) is [var value, ..]
            ? value.DeclaringType
            : StaticMethodsOfInterfaces(extending, name, site.Scope).FirstOrDefault()?.DeclaringType;
    }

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
                .Where(type => type.FindOtherMember(name) is { IsPublic: true, Kind: MetadataMemberKind.PropertyOrField })
                .Select(type => type.FindValueMember(name))
                .OfType<MetadataValueMember>()
                .Where(static value => value.IsStatic),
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
    /// Finds <paramref name="member"/>, a static property, field or constant that <paramref name="type"/> has from an interface, unless
    /// it also has another one from an unrelated interface.
    /// </summary>
    private static MemberLookup UnlessAmbiguousStatic(NamedTypeSymbol type, ValueMemberSymbol member, Scope scope)
        => type.IsInterface
            && member.ContainingType is { IsInterface: true }
            && StaticValuesOf(type.AllInterfaces.Prepend(type), member.Name, scope).Find(value => value != member) is { } other
                ? new MemberLookup.Ambiguous([member, other])
                : new MemberLookup.Found(member);

    /// <summary>
    /// Finds which of <paramref name="type"/>, the classes that it extends and the interfaces that it has the member
    /// <paramref name="name"/> is one of: the innermost that has one that the code at
    /// <paramref name="site"/> can use, or one that failed.
    /// </summary>
    /// <returns>The type, or <paramref name="type"/> if none has it, whose only member of the name can then be one of <c>Any</c>.</returns>
    public NamedType FindOwner(NamedType type, string name, UseSite site)
    {
        if (types.HierarchyOf(type).FirstOrDefault(declaring => DeclaresMember(declaring, name, site)) is { } own)
            return own;

        // A static member and one that is not can come from two interfaces.
        var withStatic = FindInterfaceWithStatic(type, name, site);
        var owner = site.IsThroughType && withStatic is not null
            ? withStatic
            : type.InheritingType is not null ? inherited.FindInterfaceWith(type, name, site) ?? withStatic : null;
        return owner is null ? type : NamedTypeOf(owner);
    }

    /// <inheritdoc/>
    public bool DeclaresMember(NamedType type, string name, UseSite site)
        => type.Type is DeclaredTypeSymbol declared
            ? DeclaresOwnMember(declared, name, site, unknown)
                || declared is not InterfaceSymbol && types.FindOwnNestedType(type, name, site.Scope) is not null
            : FindMember(type, name, site) is { IsUsable: true };

    /// <summary>
    /// Gets whether <paramref name="type"/> itself declares a property or method <paramref name="name"/> that the code at
    /// <paramref name="site"/> can use, or may, because one of that name is among the <paramref name="unknown"/> ones.
    /// </summary>
    public static bool DeclaresOwnMember(DeclaredTypeSymbol type, string name, UseSite site, UnknownMembers unknown)
        => unknown.HasFailed(type, name)
            || type.FindProperty(name) is { } property && IsVisible(property.Visibility, type, site)
            || type.FindMethods(name).Any(method => !type.IsMethodOfAny(method) && IsVisible(method, site));

    /// <summary>
    /// Gets whether the innermost member <paramref name="name"/> of <paramref name="owner"/>, a result of
    /// <see cref="FindOwner"/>, that the code at <paramref name="site"/> can use is a method.
    /// </summary>
    private bool HasMethod(NamedType owner, string name, UseSite site)
        => owner.Type is DeclaredTypeSymbol declared
            ? declared.FindProperty(name) is null && declared.FindMethods(name).Any(method => IsVisible(method, site))
            : FindMember(owner, name, site) is { Member: null };

    /// <summary>
    /// Gets whether <paramref name="type"/> has a member <paramref name="name"/> that the code at
    /// <paramref name="site"/> can use.
    /// </summary>
    public bool HasVisibleMember(NamedType type, string name, UseSite site)
        => types.HierarchyOf(type).Any(declaring => DeclaresMember(declaring, name, site))
            || inherited.FindInterfaceWith(type, name, site) is not null
            || FindInterfaceWithStatic(type, name, site) is not null
            || type.Type is InterfaceSymbol && types.FindOwnNestedType(type, name, site.Scope) is not null
            || type.Type is DeclaredTypeSymbol declared && declared.FindMethods(name).Any(method => IsVisible(method, site));

    /// <summary>
    /// Gets whether an object of <paramref name="type"/> has a property, field or method <paramref name="name"/> that the
    /// code in <paramref name="scope"/> can use through it, and not only a static one.
    /// </summary>
    public bool HasMemberOfObject(NamedType type, string name, Scope scope)
    {
        var site = UseSite.Of(type, isStatic: false, scope);
        var owner = FindOwner(type, name, site);
        if (owner.Type is DeclaredTypeSymbol declared)
        {
            // The methods of a type of the program include the static one that it inherits from 'Any'.
            if (!declared.FindMethods(name).Any())
                return HasVisibleMember(type, name, site);
        }
        else if (FindMember(owner, name, site) is { Member: { IsStatic: false } member } found)
        {
            return found.IsUsable && member.Kind == MetadataMemberKind.PropertyOrField;
        }

        return MethodsOf(type, name, isStatic: false, scope).Exists(static level => level.Any(static method => !method.IsStatic));
    }

    /// <summary>
    /// Gets whether a use of <paramref name="name"/>, a <see cref="HasMemberOfObject">member of an object</see> of
    /// <paramref name="type"/>, means its methods, and not a property or field that hides them.
    /// </summary>
    public bool HasMethodOfObject(NamedType type, string name, Scope scope)
    {
        var site = UseSite.Of(type, isStatic: false, scope);
        var owner = FindOwner(type, name, site);
        var hasValue = owner.Type is DeclaredTypeSymbol declared
            ? declared.FindProperty(name) is not null
            : FindMember(owner, name, site) is { Member.Kind: MetadataMemberKind.PropertyOrField };
        return !hasValue && MethodsOf(type, name, isStatic: false, scope).Exists(static level => level.Any(static method => !method.IsStatic));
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
    public MissingMember.Inaccessible? FindInaccessible(DeclaredTypeSymbol type, string name, UseSite site)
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

        var (property, methods) = (declared.FindProperty(name), declared.FindMethods(name));
        if (declared is InterfaceSymbol && FindHiddenAround(declared, site.Scope) is { } around)
        {
            return (property is null ? methods : methods.Prepend<MemberSymbol>(property))
                .Select(member => new HiddenMember(declared, around.Visibility.Keyword, member));
        }

        if (types.BodyOf(declared).LookupLocalType(name) is DeclaredTypeSymbol nested && !IsVisible(nested, site.Scope))
            return [new HiddenMember(declared, nested.Visibility.Keyword, nested)];
        if (property is not null && !IsVisible(property, site))
            return [new HiddenMember(declared, property.Visibility.Keyword, property)];

        return methods.Where(method => !IsVisible(method, site)).Select(method => new HiddenMember(declared, method.Visibility.Keyword, method));
    }

    /// <summary>
    /// Finds the members <paramref name="name"/> of the interfaces that <paramref name="type"/> has, as
    /// <see cref="FindHiddenMembers"/> does. Only an interface inherits those that are static or types.
    /// </summary>
    public IEnumerable<HiddenMember> FindHiddenInInterfaces(DeclaredTypeSymbol type, string name, UseSite site)
        => type.AllInterfaces.Select(NamedTypeOf)
            .Where(extended => type is InterfaceSymbol || extended.Type is DeclaredTypeSymbol || FindMember(extended, name, site) is { Member.IsStatic: false })
            .SelectMany(extended => FindHiddenMembers(extended, name, site));

    /// <summary>
    /// Finds the member <paramref name="name"/> of <c>Any</c> if it is not public, so that the code in <paramref name="scope"/> cannot use it
    /// on a type of the program that has no other one of the name, or returns <see langword="null"/>. Another receiver would not help.
    /// </summary>
    private MissingMember? FindInaccessibleOfAny(string name, Scope scope)
        => FindMember(NamedTypeOf(core.Object), name) is { IsUsable: false } found ? new MissingMember.Inaccessible(found.AsHidden(), new UseSite(scope, Receiver: null)) : null;

    /// <summary>
    /// Finds the .NET member <paramref name="name"/> that <paramref name="type"/> inherits and that no program can use yet (see
    /// <see cref="ProgramTypes.FindUnusableInheritedMember"/>), or returns <see langword="null"/> if there is none.
    /// </summary>
    private MissingMember? FindUnusable(DeclaredTypeSymbol type, string name, Scope scope)
        => types.FindUnusableInheritedMember(type, name, scope) is var (declaring, obstacle) ? new MissingMember.Unusable(declaring, name, obstacle) : null;

    /// <summary>
    /// Looks up the member <paramref name="name"/> of <paramref name="type"/>, which is not called: a property, field or constant, or the
    /// methods of the name. It is used in <paramref name="scope"/>, through the type itself if <paramref name="isStatic"/>. A type
    /// nested in <paramref name="type"/> is not looked for.
    /// </summary>
    public MemberLookup LookUpMemberOfType(NamedType type, string name, bool isStatic, Scope scope)
    {
        if (MayMeanUnknown(type, name, isStatic, scope))
            return new MemberLookup.Unknown();

        var site = UseSite.Of(type, isStatic, scope);
        var owner = FindOwner(type, name, site);
        if (!HasMethod(owner, name, site))
        {
            var found = LookUpValueMember(type, owner, name, isStatic, scope);
            return found is MemberLookup.Found { Member: ValueMemberSymbol member } && member.IsStatic != isStatic
                ? new MemberLookup.Missing(new MissingMember.OfOtherKind(member.IsStatic))
                : found;
        }

        var method = MethodsOf(type, name, isStatic, scope).SelectMany(static level => level).FirstOrDefault(method => method.IsStatic == isStatic);
        return method is not null ? new MemberLookup.Found(method) : new MemberLookup.Missing(new MissingMember.OfOtherKind(!isStatic));
    }

    /// <summary>
    /// Looks up the property, field or constant <paramref name="memberName"/> of <paramref name="type"/>, which
    /// has no visible method of the name.
    /// </summary>
    /// <param name="type">The type of the value, or the type itself, that the member is used through.</param>
    /// <param name="owner">Which of it and the classes that it extends has the name, a result of <see cref="FindOwner"/>.</param>
    /// <param name="memberName">The name.</param>
    /// <param name="isStatic">Whether it is used through the type itself.</param>
    /// <param name="scope">The scope of the use.</param>
    /// <param name="isCall">Whether the program calls it, so that a method may be meant.</param>
    public MemberLookup LookUpValueMember(NamedType type, NamedType owner, string memberName, bool isStatic, Scope scope, bool isCall = false)
    {
        var site = UseSite.Of(type, isStatic, scope);

        // The class may also inherit it from another type that its header lists, which has been reported.
        if (type.PlainSuperOf is { } user
            && unknown.MayInherit(user, memberName, isStatic)
            && !HasVisibleMember(type, memberName, site))
        {
            return new MemberLookup.Unknown();
        }

        if (owner.Type is DeclaredTypeSymbol declaringType)
        {
            // An interface can have a property of its own beside a type of an unrelated one.
            if (declaringType.FindProperty(memberName) is { } own && IsVisible(own, site) || types.FindOwnNestedType(owner, memberName, scope) is not { } nested)
                return LookUpProperty(type, declaringType, memberName, isStatic, site, isCall);

            // One that failed has been reported.
            return nested.Type == TypeSymbol.Error ? new MemberLookup.Unknown() : new MemberLookup.Missing(new MissingMember.OfOtherKind(IsStatic: true));
        }

        if (FindMember(owner, memberName, site) is { Declaring: var declaring, Member: { } found } usage)
        {
            MissingMember? reason = found.Kind switch
            {
                _ when !usage.IsUsable => new MissingMember.Inaccessible(usage.AsHidden(), site),
                MetadataMemberKind.Event => new MissingMember.Unusable(declaring, found.Name, MemberObstacle.Events),
                MetadataMemberKind.GenericNestedType => new MissingMember.Unusable(declaring, found.Name, MemberObstacle.GenericTypes),
                MetadataMemberKind.NestedType => new MissingMember.OfOtherKind(IsStatic: true),
                _ => null,
            };
            if (reason is not null)
                return new MemberLookup.Missing(reason);

            var member = FindUsableMember(declaring, found.Name, type.IsSuper);
            if (member.Obstacle is { } obstacle)
                return new MemberLookup.Missing(new MissingMember.Unusable(declaring, member.Name, obstacle));

            // A type of the program, or an interface, may have the property from several interfaces.
            return !declaring.IsInterface || isStatic && !member.IsStatic ? new MemberLookup.Found(member)
                : isStatic ? UnlessAmbiguousStatic((NamedTypeSymbol)type.Type, member, scope)
                : inherited.UnlessAmbiguous(type, member, site);
        }

        // The member may be one of a base type that the references do not have.
        if (type.Definition is { LookupLevels.Missing: { } missing } definition)
            return new MemberLookup.Missing(new MissingMember.Unusable(definition, memberName, missing));

        // An interface of another assembly may have it only through one that it extends.
        return (isStatic ? null : inherited.LookUpExplicit(type, memberName, isCall, site))
            ?? new MemberLookup.Missing((type.PlainSuperOf is { } around ? FindInaccessible(around, memberName, site) : null) ?? (MissingMember)new MissingMember.NotFound());
    }

    /// <summary>
    /// Looks up the property <paramref name="name"/> of <paramref name="type"/>, which <paramref name="owner"/> declares, if the code at
    /// <paramref name="site"/> can use it. It is used through the type itself if <paramref name="isStatic"/>.
    /// On <c>super</c>, its own accessors run. A method may be meant if <paramref name="isCall"/>.
    /// </summary>
    private MemberLookup LookUpProperty(NamedType type, DeclaredTypeSymbol owner, string name, bool isStatic, UseSite site, bool isCall)
    {
        if (owner.FindProperty(name) is { } property && IsVisible(property, site))
        {
            var found = isStatic && !type.IsSuper ? new MemberLookup.Found(property) : inherited.UnlessAmbiguous(type, property, site);
            return found is MemberLookup.Found && !type.IsSuper ? new MemberLookup.Found(WithVisibleSetter(property, site)) : found;
        }

        var declared = type.InheritingType as DeclaredTypeSymbol ?? throw new UnreachableException($"'{type.Name}' is a type of the program.");
        if (unknown.MayInherit(declared, name, isStatic))
            return new MemberLookup.Unknown();

        return (isStatic ? null : inherited.LookUpExplicit(type, name, isCall, site))
            ?? new MemberLookup.Missing(FindInaccessible(declared, name, site)
                ?? FindUnusable(declared, name, site.Scope)
                ?? FindInaccessibleOfAny(name, site.Scope)
                ?? new MissingMember.NotFound());
    }

    /// <summary>
    /// Gets the declaration of <paramref name="property"/>, or of what it overrides, whose setter the code at
    /// <paramref name="site"/> can use, or the property itself if there is none. The code in a base class can use the
    /// <c>protected</c> setter that it declares, but not the one that overrides it. Properties with a setter have the
    /// same type as what they override.
    /// </summary>
    private static PropertySymbol WithVisibleSetter(PropertySymbol property, UseSite site)
    {
        for (var declared = property; declared is { HasSetter: true }; declared = declared.Overridden as PropertySymbol)
        {
            if (IsVisible(declared.SetterVisibility, declared.DeclaringType, site))
                return declared;
        }

        return property;
    }

    /// <summary>
    /// Looks up the member of <paramref name="type"/> that the name <paramref name="name"/> alone means in its code, its own or an inherited
    /// one. If <paramref name="isStatic"/>, there is no <c>self</c> yet, so that it can mean only a static one. The code is in
    /// <paramref name="scope"/>.
    /// </summary>
    public MemberLookup LookUpMember(DeclaredTypeSymbol type, string name, bool isStatic, Scope scope)
        => FindNamedMember(type, name, scope) switch
        {
            null => new MemberLookup.Missing(new MissingMember.NotFound()),
            VariableSymbol { IsOfFailedDeclaration: true } => new MemberLookup.Unknown(),
            MemberSymbol member when unknown.MayMeanFailed(type, name)
                || member.ContainingType is DeclaredTypeSymbol declaring && unknown.MayMeanFailed(declaring, name)
                || MayUseUnknownMember(NamedTypeOf(type), name, isStatic, scope) => new MemberLookup.Unknown(),
            // One with an obstacle is found, whichever is meant, so that its use reports the obstacle.
            ValueMemberSymbol { Obstacle: null, IsStatic: true } member => UnlessAmbiguousStatic(type, member, scope),
            ValueMemberSymbol { Obstacle: null } member => inherited.UnlessAmbiguous(type, member, new UseSite(scope, type)),
            var member => new MemberLookup.Found(member),
        };

    /// <summary>
    /// Finds the first member that <see cref="LookUpMember"/> looks up, also if another one may be meant. One that failed is a variable of the
    /// error type.
    /// </summary>
    private ValueSymbol? FindNamedMember(DeclaredTypeSymbol type, string name, Scope scope)
    {
        var site = new UseSite(scope, type);
        var own = types.MembersOf(type).LookupLocalValueCandidates(name);
        return own.FirstOrDefault(member => member is not FunctionSymbol method || !type.IsMethodOfAny(method))
            ?? types.HierarchyOf(NamedTypeOf(type)).Skip(1).Select(FindValue).FirstOrDefault(static member => member is not null)
            ?? FindValueOfInterfaces()
            ?? own.FirstOrDefault();

        // A property comes before a method, and then one that is not static before one that is.
        ValueSymbol? FindValueOfInterfaces()
        {
            var ofObject = inherited.FindInterfaceWith(NamedTypeOf(type), name, site) is { } declaring ? FindValue(NamedTypeOf(declaring)) : null;
            if (ofObject is not (null or FunctionSymbol))
                return ofObject;

            var ofType = FindInterfaceWithStatic(NamedTypeOf(type), name, site) is { } withStatic ? FindValue(NamedTypeOf(withStatic)) : null;
            return ofType is null or FunctionSymbol ? ofObject ?? ofType : ofType;
        }

        ValueSymbol? FindValue(NamedType declaring)
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                return types.MembersOf(declared).LookupLocalValueCandidates(name).FirstOrDefault(member => member switch
                {
                    FunctionSymbol method => !declared.IsMethodOfAny(method) && IsVisible(method, site),
                    PropertySymbol property => IsVisible(property.Visibility, declared, site),
                    _ => true,
                });
            }

            return FindMember(declaring, name, site) switch
            {
                // They are used on 'self', which is an object of the class, as 'super' is.
                { Member: null } => MethodsOf(declaring with { IsSuper = true }, name, isStatic: false, scope).SelectMany(static level => level).FirstOrDefault(),
                { IsUsable: true, Declaring: var dotNet, Member.Kind: MetadataMemberKind.PropertyOrField } => FindUsableMember(dotNet, name),
                _ => null,
            };
        }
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
            if (hasFailed || FindNamedMember(outer, name, scope) is MemberSymbol)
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
    public bool MayUseUnknownMember(NamedType type, string name, bool isStatic, Scope scope)
    {
        var site = UseSite.Of(type, isStatic, scope);
        return type.PlainSuperOf is { } user && !HasVisibleMember(type with { PlainSuperOf = null }, name, site) ? unknown.MayInherit(user, name, isStatic)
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
            else if (FindMember(declaring, name, new UseSite(types.MembersOf(type), type)) is { Declaring: var owner, Member.Kind: MetadataMemberKind.PropertyOrField }
                && owner.FindValueMember(name) is MetadataProperty { IsVisibleToDerivedTypes: true } dotNet)
            {
                yield return dotNet;
                yield break;
            }
        }
    }
}
