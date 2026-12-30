using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Answers which members a type has from its base classes and interfaces, which of them hide, override or implement others, and which are
/// ambiguous. It reports nothing, so it can be asked anywhere, also where code is only tried out. Code in a body asks for what a use means;
/// the checks of members and the bridges still ask step by step.
/// </summary>
/// <param name="types">The types of the program, and the names of types.</param>
/// <param name="unknown">The members that are not known because of an error.</param>
/// <param name="memberTypes">The types of the members, which some answers depend on.</param>
/// <param name="comparison">Compares what two members say.</param>
/// <param name="core">The .NET types of the program's references.</param>
internal sealed partial class InheritedMembers(ProgramTypes types, UnknownMembers unknown, IMemberTypes memberTypes, MemberComparison comparison, CoreTypes core)
{
    /// <summary>
    /// Finds which of the interfaces of <paramref name="type"/> has the member <paramref name="name"/> that the code at
    /// <paramref name="site"/> means, for a type that has none of that name itself or from its base classes. Where one has a method and
    /// another a property, it is the property.
    /// </summary>
    public NamedTypeSymbol? FindInterfaceWith(NamedType type, string name, UseSite site)
        => type.InheritingType is { } inheriting ? FindInterfaceWith(inheriting, name, type.IsSuper, site) : null;

    /// <summary>
    /// Gets the methods <paramref name="name"/> that <paramref name="type"/> has from its interfaces, as far as the code at
    /// <paramref name="site"/> can mean them, together with <paramref name="leftOut"/>, those that its .NET base class leaves out.
    /// </summary>
    public ImmutableArray<FunctionSymbol> MethodsFromInterfaces(NamedType type, string name, ImmutableArray<FunctionSymbol> leftOut, UseSite site)
    {
        var methods = type.InheritingType is { } inheriting ? InterfaceMethodsOf(inheriting, name, type.IsSuper, site) : [];
        // An abstract method that a library class has for interfaces which the code cannot use can say more than the others.
        if (!site.IsThroughType)
            methods = [.. methods.Where(method => !leftOut.Any(other => MemberSignatures.AreSameMember(method, other) && !comparison.SaysAtLeast(method, other)))];
        return [.. methods, .. leftOut.Where(method => !methods.Any(other => MemberSignatures.AreSameMember(method, other)))];
    }

    /// <summary>
    /// Gets the members <paramref name="name"/> of interfaces that <paramref name="type"/>, a .NET class, leaves out and that are used
    /// through it, or that a class of the program inherits from it. A use through the type itself means none of them, so if
    /// <paramref name="isThroughType"/>, they are all there, and no type is needed to find out which are used.
    /// </summary>
    /// <param name="type">The .NET class.</param>
    /// <param name="name">The name.</param>
    /// <param name="isThroughType">Whether they are used through the type itself.</param>
    /// <param name="isOverridden">Gets whether the class of the program overrides a member, which is then not used, and whose type is not needed.</param>
    public IEnumerable<MemberSymbol> LeftOutMembersOf(NamedType type, string name, bool isThroughType, Func<MemberSymbol, bool>? isOverridden = null)
        => isThroughType ? AllLeftOutMembersOf(type, name) : LeftOutMembersOf(type, name, isOverridden);

    /// <summary>
    /// Gets whether a use of <paramref name="member"/> on a value of <paramref name="type"/>, if that is an interface of another assembly,
    /// does not mean it, because another one of its interfaces has a member instead or implements it explicitly.
    /// </summary>
    public bool IsReplaced(MetadataTypeSymbol type, MemberSymbol member)
        => member is ValueMemberSymbol value ? IsReplacedInInterfaces(type, value) || IsHiddenInDotNet(type, value) : IsOnlyInInterfaceOfLibrary(type, member);

    /// <summary>
    /// Gets the properties <paramref name="name"/> of interfaces that a use at <paramref name="site"/> on a value of <paramref name="type"/>
    /// can mean, without those that another one overrides or hides.
    /// </summary>
    public IEnumerable<ValueMemberSymbol> PropertiesOfInterfaces(NamedType type, string name, UseSite site)
        => type.InheritingType is { } inheriting ? EffectiveMembersOf(inheriting, name, type.IsSuper, site).OfType<ValueMemberSymbol>()
            : type.Definition is { IsInterface: true } library ? FindPropertiesInInterfaces(library, name)
            : [];

    /// <summary>
    /// Finds <paramref name="property"/>, used at <paramref name="site"/> on a value of <paramref name="type"/>, unless the use can also mean
    /// one of another interface. That is not known if the two have been reported, or if the type may inherit one that settles it.
    /// </summary>
    public MemberLookup UnlessAmbiguous(NamedType type, ValueMemberSymbol property, UseSite site)
    {
        if (type.IsSuper)
            return UnlessAmbiguousOnSuper(type, property, site);

        var declared = type.InheritingType as DeclaredTypeSymbol;
        if (declared is not null && unknown.IsInConflict(declared, property))
            return new MemberLookup.Unknown();
        if (property.ContainingType is not { IsInterface: true }
            || PropertiesOfInterfaces(type, property.Name, site).FirstOrDefault(other => other != property && CanMeanEither(property, other)) is not { } other)
        {
            return new MemberLookup.Found(property);
        }

        return declared is not null && unknown.IsUnchecked(declared, property.Name)
            ? new MemberLookup.Unknown()
            : new MemberLookup.Ambiguous([property, other]);
    }

    /// <summary>
    /// Gets whether a use can mean each of two properties of unrelated interfaces, because neither has the type, or the accessors, for both.
    /// </summary>
    private bool CanMeanEither(ValueMemberSymbol property, ValueMemberSymbol other)
        // A type that Silk does not support cannot be compared. It is another one, but matters only to a setter, which needs the same type.
        => other.Obstacle is not null ? property.HasSetter || other.HasSetter
            : comparison.HaveAmbiguousTypes(property, other) || HaveNoAccessorInCommon(property, other);

    /// <summary>
    /// Looks up a member <paramref name="name"/>, used at <paramref name="site"/> on a value of <paramref name="type"/>, that the type has
    /// only through an interface, or through several, because it is implemented explicitly. If <paramref name="isCall"/>, a method is meant
    /// before a property.
    /// </summary>
    /// <returns>Which interfaces have it, or that it is not known, or <see langword="null"/> if there is no such member.</returns>
    public MemberLookup? LookUpExplicit(NamedType type, string name, bool isCall, UseSite site)
        => (type.Definition is { } library ? LookUpExplicitInLibrary(library, name, isCall) : null)
            ?? (type.InheritingType is { } inheriting ? LookUpExplicitMember(inheriting, name, type.IsSuper, isCall, site) : null);
}
