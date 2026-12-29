using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

internal sealed partial class Binder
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
                && (IsReplacedInInterfaces(type.Definition!, value) || IsHiddenInDotNet(type.Definition!, value) || IsPassedOverStatic(type.Definition!, value, site?.Scope ?? _topLevelScope) || IsLeftOut(value)))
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

        // Those of interfaces come after the members of every class. A use through the type itself means none of
        // them, so it takes no types to find out which of them there are.
        var leftOut = site is { IsThroughType: true } ? AllLeftOutMembersOf(type, name) : LeftOutMembersOf(type, name);
        return ofMethods ?? leftOut.FirstOrDefault() switch
        {
            MetadataMethod method => new FoundMember(method.DeclaringType, Member: null, IsUsable: true),
            MetadataProperty property => new FoundMember(property.DeclaringType, property.DeclaringType.FindOtherMember(name), IsUsable: true),
            _ => hidden,
        };
    }

    /// <summary>
    /// Gets whether <paramref name="declaring"/>, which <paramref name="type"/> is or derives from, has a public method
    /// <paramref name="name"/> that <paramref name="type"/> does not only have through the interface.
    /// </summary>
    private bool HasMethodInLibrary(MetadataTypeSymbol? type, MetadataTypeSymbol declaring, string name)
        => declaring.Methods.Any(method => method.IsNamed(name) && !method.IsLeftOut && !IsOnlyInInterfaceOfLibrary(type, method));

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
    private static MetadataValueMember FindUsableMember(MetadataTypeSymbol declaring, string name, bool isSuper = false)
    {
        var member = declaring.FindValueMember(name)
            ?? throw new UnreachableException($"'{declaring.FullName}' has a member '{name}'.");
        if (member.Obstacle is null || isSuper)
            return member;

        for (var overridden = (member as MetadataProperty)?.Overridden; overridden is not null; overridden = overridden.Overridden)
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
    /// program has, whose order a call finds itself (see <see cref="WithoutExtended"/>), and those of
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
    private List<ImmutableArray<FunctionSymbol>> MethodsOf(NamedType type, string name, bool? isStatic, Scope scope)
    {
        var site = UseSite.Of(type, isStatic ?? false, scope);
        List<ImmutableArray<FunctionSymbol>> levels = [];
        ImmutableArray<FunctionSymbol> ofAny = [];
        var isDotNet = false;
        ImmutableArray<FunctionSymbol> leftOut = [];
        // For each overridden method, the override of it that a call names.
        Dictionary<FunctionSymbol, FunctionSymbol> overrides = [];
        foreach (var declaring in _types.HierarchyOf(type))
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
                .FindMembers(owner => owner.Methods.Where(method => method.IsNamed(name) && !IsOnlyInInterfaceOfLibrary(declaring.Definition, method) && !method.IsLeftOut).Concat(ProtectedMethodsOf(owner, name, site)))
                .Select(level => level.Select(OverrideOf).ToImmutableArray()));
            ofAny = [];
            isDotNet = true;
            leftOut =
            [
                // A use through the type itself means none of them, so it takes no types to find out which of them there are.
                .. (site.IsThroughType
                    ? AllLeftOutMembersOf(declaring, name)
                    : LeftOutMembersOf(
                        declaring with { PlainSuperOf = type.PlainSuperOf },
                        name,
                        member => overrides.Keys.Any(overridden => IsLeftOut(overridden) && AreSameMember(member, overridden))))
                    .OfType<FunctionSymbol>(),
            ];
        }

        var ofInterfaces = InheritingTypeOf(type) is { } inheriting ? InterfaceMethodsOf(inheriting, name, type.IsSuper, site) : [];
        // An abstract method that a library class has for interfaces which the code cannot use can say more than the others.
        if (!site.IsThroughType)
            ofInterfaces = [.. ofInterfaces.Where(method => !leftOut.Any(other => AreSameMember(method, other) && !SaysAtLeast(method, other)))];
        ofInterfaces = [.. ofInterfaces, .. leftOut.Where(method => !ofInterfaces.Any(other => AreSameMember(method, other)))];
        if (type.Type is InterfaceSymbol extending)
            ofInterfaces = [.. ofInterfaces, .. StaticMethodsOfInterfaces(extending, name, scope)];
        // The last level of a .NET class is that of `Any`.
        if (!ofInterfaces.IsEmpty || InheritingTypeOf(type) is not null)
            levels.Insert(isDotNet ? levels.Count - 1 : levels.Count, ofInterfaces);
        levels.Add(ofAny);
        return levels;

        // The .NET classes between the one that first declares a method and the closest may override it too. The override does
        // not replace a method that the overridden one hides, but hides it as well, with its own parameter names.
        FunctionSymbol OverrideOf(FunctionSymbol method)
        {
            if (method is not MetadataMethod inherited)
                return method;

            var overriding = overrides.FirstOrDefault(pair => pair.Key is MetadataMethod overridden && overridden.DeclaringType.RunTheSame(overridden, inherited)).Value;
            if (overriding is not null && (type.IsSuper || IsVisible(overriding, site)))
                return overriding;

            return inherited.Hiders.IsEmpty ? inherited : inherited.HiddenBy([.. inherited.Hiders.Select(OverrideOf)]);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="method"/>, one of a type of the program, is looked up at the level that first declared what it
    /// overrides, and not at that of its own type. One that implements a member of an interface counts as declared
    /// by its own type, also if the program knows that member only as an abstract one of a library's class.
    /// </summary>
    private static bool IsAtLevelOfOverridden(FunctionSymbol method)
        => method is MethodSymbol { Overridden: { } overridden } && !IsLeftOut(overridden) || IsOverrideInInterface(method);
}
