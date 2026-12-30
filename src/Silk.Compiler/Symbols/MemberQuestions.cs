using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// What methods and properties have in common, and how those of interfaces belong together, whether the program or another
/// assembly declares them.
/// </summary>
internal static class MemberQuestions
{
    /// <summary>
    /// Gets the methods and properties that <paramref name="type"/>, an interface, itself declares for those that have it.
    /// </summary>
    public static IEnumerable<MemberSymbol> PublicMembersOf(NamedTypeSymbol type) => type.InstanceMembers.Where(static member => member.Visibility != Visibility.Private);

    /// <summary>
    /// Gets the methods and properties that <paramref name="type"/>, one of the program or a .NET interface, declares, with the
    /// explicit implementations.
    /// </summary>
    public static IEnumerable<MemberSymbol> MembersOf(NamedTypeSymbol type) => type.InstanceMembers.Concat(type.ExplicitMembers);

    /// <summary>
    /// Gets the indexers that <paramref name="type"/>, an interface, declares. One of the program cannot declare any yet.
    /// </summary>
    public static IEnumerable<MemberSymbol> IndexersIn(NamedTypeSymbol type) => type is MetadataTypeSymbol dotNet ? dotNet.Indexers : [];

    /// <summary>
    /// Gets whether <paramref name="type"/>, or a base class of it in the program, can use <paramref name="member"/>, one of an
    /// interface that the type has, or one that the member overrides.
    /// </summary>
    public static bool IsKnownTo(NamedTypeSymbol type, MemberSymbol member)
        => member.Implemented.Prepend(member).Any(known => CanUseOwnerOf(type, known))
            || type is DeclaredTypeSymbol { BaseClass: { } baseClass } && IsKnownTo(baseClass, member);

    /// <summary>
    /// Gets whether <paramref name="type"/> can use the type that declares <paramref name="member"/>, such as an interface that it has. For
    /// a type of a library, that is whether any code of the program can.
    /// </summary>
    public static bool CanUseOwnerOf(NamedTypeSymbol type, MemberSymbol member)
        => member.ContainingType is not { } owner || type.CanUse(owner);

    /// <summary>
    /// Gets where the program declares <paramref name="member"/>, a type or a member of one, or <see langword="null"/> if .NET declares it.
    /// </summary>
    public static TextSpan? DeclaredAtOf(Symbol? member) => member switch
    {
        DeclaredTypeSymbol type => type.Declaration.Name.Span,
        PropertySymbol property => property.DeclaredAt,
        FunctionSymbol function => function.DeclaredAt,
        _ => null,
    };

    /// <summary>
    /// Gets whether <paramref name="member"/> has a getter and a setter if <paramref name="other"/> has them. A method has neither.
    /// </summary>
    public static bool HasAccessorsOf(MemberSymbol member, MemberSymbol other)
        => (member.GetMethod is not null || other.GetMethod is null) && (member.HasSetter || !other.HasSetter);

    /// <summary>
    /// Gets whether one of <paramref name="first"/> and <paramref name="second"/>, two members of interfaces, can only be
    /// read and the other only be assigned, so that a use can mean each.
    /// </summary>
    public static bool HaveNoAccessorInCommon(MemberSymbol first, MemberSymbol second) => !HasAccessorsOf(first, second) && !HasAccessorsOf(second, first);

    /// <summary>
    /// Gets whether <paramref name="member"/> is <paramref name="method"/>, or a .NET property with that accessor.
    /// </summary>
    public static bool IsOrHasAccessor(MemberSymbol member, MetadataMethod method)
        => member == method || member is MetadataProperty { GetMethod: var getter, SetMethod: var setter } && (getter == method || setter == method);

    /// <summary>
    /// Gets whether <paramref name="type"/>, a .NET class, has neither an implementation nor a default for
    /// <paramref name="member"/>, one of an interface.
    /// </summary>
    public static bool IsLeftToSubclasses(MetadataTypeSymbol type, MemberSymbol member) => member.Slots.Any(type.LeavesToSubclasses);

    /// <summary>
    /// Gets the member of a class or struct that <paramref name="member"/>, one of an interface, is implemented by, as the
    /// pairs of methods that .NET matches: the methods themselves, or the accessors of the properties.
    /// </summary>
    public static IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> MethodsToMatch(MemberSymbol member, MemberSymbol implementation)
    {
        if (member is FunctionSymbol method)
            return [(method, (FunctionSymbol)implementation)];

        var (property, own) = ((ValueMemberSymbol)member, (ValueMemberSymbol)implementation);
        return new[] { (Member: property.GetMethod, Implementation: own.GetMethod), (Member: property.SetMethod, Implementation: own.SetMethod) }
            .Where(static pair => pair is { Member: not null, Implementation: not null })
            .Select(static pair => (pair.Member!, pair.Implementation!));
    }

    /// <summary>
    /// Finds the member of <paramref name="interface"/> that <paramref name="slot"/> is or belongs to, or returns
    /// <see langword="null"/> if no program can implement it.
    /// </summary>
    public static MemberSymbol? FindNamedMember(MetadataTypeSymbol @interface, MetadataMethod slot)
        => PublicMembersOf(@interface).FirstOrDefault(member => member.DeclarationObstacle is null && IsOrHasAccessor(member, slot));

    /// <summary>
    /// Gets whether no program can name the overrides of <paramref name="inherited"/>, an interface that
    /// <paramref name="type"/> has. In an interface of a Silk assembly they are members, but a type does not inherit those of an
    /// interface that only its .NET base class has.
    /// </summary>
    public static bool HasUnnamedOverrides(NamedTypeSymbol type, NamedTypeSymbol inherited)
        => inherited is MetadataTypeSymbol dotNet && !(dotNet.IsSilkInterface && (type is not DeclaredTypeSymbol declared || declared.AllInterfaces.Contains(dotNet)));

    /// <summary>
    /// Gets the members of other interfaces to which <paramref name="inherited"/> gives another body, or none, if it
    /// <see cref="HasUnnamedOverrides"/> in <paramref name="type"/>.
    /// </summary>
    public static ImmutableArray<(MetadataMethod Overridden, bool IsAbstract)> UnnamedOverridesOf(NamedTypeSymbol type, NamedTypeSymbol inherited)
        => HasUnnamedOverrides(type, inherited) ? ((MetadataTypeSymbol)inherited).ExplicitImplementations : [];

    /// <summary>
    /// Gets whether an interface of Silk that <paramref name="type"/> has overrides <paramref name="slot"/>, a method or accessor of a
    /// .NET one. What implements that is a member of Silk then.
    /// </summary>
    public static bool IsOverriddenInSilk(DeclaredTypeSymbol type, MetadataMethod slot) => FindOverridingInSilk(type, slot) is not null;

    /// <summary>
    /// Finds the first interface of Silk among those of <paramref name="type"/> that overrides <paramref name="slot"/>, a method or
    /// accessor of a .NET one, or returns <see langword="null"/> if there is none.
    /// </summary>
    public static NamedTypeSymbol? FindOverridingInSilk(NamedTypeSymbol type, FunctionSymbol slot)
        => type.AllInterfaces.FirstOrDefault(@interface => @interface is InterfaceSymbol declared
            ? declared.Methods.Concat<MemberSymbol>(declared.Properties).Concat(declared.ExplicitMembers).SelectMany(static own => own.Methods).Any(own => own.CalledThrough.Contains(slot) || own.ExplicitlyImplemented.Contains(slot))
            : @interface is MetadataTypeSymbol { Assembly.IsSilk: true } dotNet && dotNet.ExplicitImplementations.Any(own => own.Overridden == slot));

    /// <summary>
    /// Gets <paramref name="member"/>, one of an interface, and all those among <paramref name="candidates"/>, members of the
    /// interfaces of one type, that .NET cannot implement apart from it, because one overrides the other or both override the
    /// same one. They have the same name and parameters.
    /// </summary>
    public static ImmutableArray<MemberSymbol> FindShared(MemberSymbol member, IEnumerable<MemberSymbol> candidates)
    {
        List<MemberSymbol> others = [.. candidates.Where(other => other != member && other.Name == member.Name)];
        var shared = ImmutableArray.CreateBuilder<MemberSymbol>();
        shared.Add(member);
        for (var i = 0; i < shared.Count; i++)
        {
            var current = shared[i];
            shared.AddRange(others.FindAll(AreShared));
            others.RemoveAll(AreShared);

            bool AreShared(MemberSymbol other) => current.Implemented.Contains(other) || other.Implemented.Contains(current);
        }

        return shared.DrainToImmutable();
    }

    /// <summary>
    /// Gets the declaration of <paramref name="symbol"/>, a function that the program declares.
    /// </summary>
    public static FunctionDeclaration DeclarationOf(FunctionSymbol symbol)
        => symbol.Declaration ?? throw new UnreachableException($"Function '{symbol.Name}' has no declaration.");

    /// <summary>
    /// Gets the declaration of <paramref name="property"/>, which the program declares.
    /// </summary>
    public static PropertyDeclaration DeclarationOf(PropertySymbol property)
        => property.Declaration ?? throw new UnreachableException($"Property '{property.Name}' is a constructor parameter.");
}
