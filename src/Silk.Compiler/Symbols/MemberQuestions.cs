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
    public static IEnumerable<ValueSymbol> PublicMembersOf(NamedTypeSymbol type) => type.InstanceMembers.Where(static member => VisibilityOf(member) != Visibility.Private);

    /// <summary>
    /// Gets the methods and properties that <paramref name="type"/>, one of the program or a .NET interface, declares, with the
    /// explicit implementations.
    /// </summary>
    public static IEnumerable<ValueSymbol> MembersOf(NamedTypeSymbol type) => type.InstanceMembers.Concat(type.ExplicitMembers);

    /// <summary>
    /// Gets the indexers that <paramref name="type"/>, an interface, declares. One of the program cannot declare any yet.
    /// </summary>
    public static IEnumerable<ValueSymbol> IndexersIn(NamedTypeSymbol type) => type is MetadataTypeSymbol dotNet ? dotNet.Indexers : [];

    /// <summary>
    /// Gets whether <paramref name="type"/>, or a base class of it in the program, can use <paramref name="member"/>, one of an
    /// interface that the type has, or one that the member overrides.
    /// </summary>
    public static bool IsKnownTo(NamedTypeSymbol type, ValueSymbol member)
        => ImplementedBy(member).Prepend(member).Any(known => CanUseOwnerOf(type, known))
            || type is DeclaredTypeSymbol { BaseClass: { } baseClass } && IsKnownTo(baseClass, member);

    /// <summary>
    /// Gets whether <paramref name="type"/> can use the type that declares <paramref name="member"/>, such as an interface that it has. For
    /// a type of a library, that is whether any code of the program can.
    /// </summary>
    public static bool CanUseOwnerOf(NamedTypeSymbol type, ValueSymbol member)
        => member.ContainingType is not { } owner || type.CanUse(owner);

    /// <summary>
    /// Gets the return type of a method, or the type of a property.
    /// </summary>
    public static TypeSymbol TypeOf(ValueSymbol member) => member switch
    {
        FunctionSymbol function => function.ReturnType,
        ValueMemberSymbol property => property.Type,
        _ => throw new UnreachableException($"'{member.Name}' is neither a method nor a property."),
    };

    /// <summary>
    /// Gets whether a method or property says that its value is never a null reference.
    /// </summary>
    public static bool IsNeverNull(ValueSymbol member) => member is FunctionSymbol { IsNeverNull: true } or ValueMemberSymbol { IsNeverNull: true };

    /// <summary>
    /// Gets whether the value of a method or property of the type <paramref name="type"/> is a reference that may be null.
    /// </summary>
    public static bool MayBeNull(ValueSymbol member, TypeSymbol type) => member switch
    {
        FunctionSymbol function => function.MayBeNull(type),
        ValueMemberSymbol property => property.MayBeNull(type),
        _ => throw new UnreachableException($"'{member.Name}' is neither a method nor a property."),
    };

    /// <summary>
    /// Gets whether <paramref name="member"/> is one of an interface that a .NET class leaves out (see <see cref="MetadataMethod.IsLeftOut"/>).
    /// </summary>
    public static bool IsLeftOut(ValueSymbol? member) => member is MetadataMethod { IsLeftOut: true } or MetadataProperty { IsLeftOut: true };

    /// <summary>
    /// Gets the property that <paramref name="member"/> is if it is an indexer, or the member itself.
    /// </summary>
    public static ValueSymbol PropertyOf(ValueSymbol member) => member is MetadataIndexer { Property: var property } ? property : member;

    /// <summary>
    /// Gets the type that declares <paramref name="member"/>, a method or a property.
    /// </summary>
    public static TypeSymbol OwnerOf(ValueSymbol member)
        => member.ContainingType?.SilkType ?? throw new UnreachableException($"No type declares '{member.Name}'.");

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
    /// Gets the modifiers that the program writes for <paramref name="member"/>.
    /// </summary>
    public static IReadOnlyList<Modifier> ModifiersOf(ValueSymbol member) => member switch
    {
        MethodSymbol method => method.Declaration?.Modifiers ?? [],
        PropertySymbol property => property.Modifiers,
        _ => [],
    };

    /// <summary>
    /// Gets the visibility of <paramref name="member"/>. The setter of a property can have a lower one.
    /// </summary>
    public static Visibility VisibilityOf(ValueSymbol member) => member is FunctionSymbol method ? method.Visibility : ((ValueMemberSymbol)member).Visibility;

    /// <summary>
    /// Gets whether <paramref name="member"/> is <c>public</c> and not static.
    /// </summary>
    public static bool IsPublicInstanceMember(ValueSymbol member)
        => member is FunctionSymbol { Visibility: Visibility.Public, IsStatic: false } or ValueMemberSymbol { Visibility: Visibility.Public, IsStatic: false };

    /// <summary>
    /// Gets whether <paramref name="member"/> has no body, so that subclasses or implementing types supply it.
    /// </summary>
    public static bool IsAbstract(ValueSymbol member) => member is FunctionSymbol { IsAbstract: true } or ValueMemberSymbol { IsAbstract: true };

    /// <summary>
    /// Gets whether <paramref name="member"/> implements one of an interface explicitly, with the name of that before its own.
    /// </summary>
    public static bool IsExplicit(ValueSymbol member) => member.ExplicitName is not null;

    /// <summary>
    /// Gets whether the program marks <paramref name="member"/> with <c>override</c>.
    /// </summary>
    public static bool IsMarkedOverride(ValueSymbol member) => member is MethodSymbol { IsOverride: true } or PropertySymbol { IsOverride: true };

    /// <summary>
    /// Gets the member of a base class that <paramref name="member"/> overrides, or <see langword="null"/> if there is none.
    /// </summary>
    public static ValueSymbol? OverriddenBy(ValueSymbol member) => member switch
    {
        FunctionSymbol function => function.Overridden,
        ValueMemberSymbol property => property.Overridden,
        _ => null,
    };

    /// <summary>
    /// Gets why nothing in the program can override <paramref name="inherited"/>, a member of a class, or <see langword="null"/> if a
    /// member of a subclass can.
    /// </summary>
    public static string? FindReasonNotToOverride(ValueSymbol inherited) => inherited switch
    {
        MethodSymbol { CanBeOverridden: true } or PropertySymbol { CanBeOverridden: true } => null,
        MethodSymbol { IsFinal: true } or PropertySymbol { IsFinal: true } => ModifierAdvice.MarkedFinal,
        MethodSymbol => ModifierAdvice.NotOpen,
        MetadataProperty property => FindReasonNotToOverride(AccessorOf(property)) ?? property.DeclarationObstacle,
        ValueMemberSymbol => ModifierAdvice.NotOpen,
        MetadataMethod { Name: "Finalize", Parameters: [], IsVirtual: true } => "Silk does not support finalizers",
        MetadataMethod { IsVirtual: true, IsFinal: false } method => method.DeclarationObstacle,
        // A Silk compiler marks only overrides as final in a class that can be extended, and .NET knows one that only implements
        // a member of an interface as no override.
        MetadataMethod { IsFinal: true } method when method.IsOverride || method.DeclaringType.Assembly.IsSilk => ModifierAdvice.MarkedFinal,
        MetadataMethod { DeclaringType.Assembly.IsSilk: true } => ModifierAdvice.NotOpen,
        _ => UndeclarableMember.NotVirtual,
    };

    private static MetadataMethod AccessorOf(MetadataProperty property)
        => property.Getter?.Method ?? property.Setter?.Method ?? throw new UnreachableException("A property that a class inherits has an accessor that it can use.");

    /// <summary>
    /// Gets whether the program leaves out the type of <paramref name="member"/>, so that it is inferred from the body.
    /// </summary>
    public static bool IsTypeInferred(ValueSymbol member) => member is FunctionSymbol { IsReturnTypeInferred: true } or PropertySymbol { IsTypeInferred: true };

    /// <summary>
    /// Gets whether asking for the type of <paramref name="member"/> infers nothing: it is written, or has been inferred.
    /// </summary>
    public static bool IsTypeKnown(ValueSymbol member) => member is not (FunctionSymbol { IsReturnTypeKnown: false } or PropertySymbol { IsTypeKnown: false });

    /// <summary>
    /// Gets whether <paramref name="member"/> can be read.
    /// </summary>
    public static bool HasGetter(ValueSymbol member) => PropertyOf(member) is ValueMemberSymbol { GetMethod: not null };

    /// <summary>
    /// Gets whether <paramref name="member"/> can be assigned.
    /// </summary>
    public static bool HasSetter(ValueSymbol member) => PropertyOf(member) is ValueMemberSymbol { HasSetter: true };

    /// <summary>
    /// Gets whether <paramref name="member"/> has a getter and a setter if <paramref name="other"/> has them. A method has neither.
    /// </summary>
    public static bool HasAccessorsOf(ValueSymbol member, ValueSymbol other)
        => (HasGetter(member) || !HasGetter(other)) && (HasSetter(member) || !HasSetter(other));

    /// <summary>
    /// Gets whether one of <paramref name="first"/> and <paramref name="second"/>, two members of interfaces, can only be
    /// read and the other only be assigned, so that a use can mean each.
    /// </summary>
    public static bool HaveNoAccessorInCommon(ValueSymbol first, ValueSymbol second) => !HasAccessorsOf(first, second) && !HasAccessorsOf(second, first);

    /// <summary>
    /// Gets whether <paramref name="member"/> is <paramref name="method"/>, or a .NET property with that accessor.
    /// </summary>
    public static bool IsOrHasAccessor(ValueSymbol member, MetadataMethod method)
        => member == method || member is MetadataProperty { GetMethod: var getter, SetMethod: var setter } && (getter == method || setter == method);

    /// <summary>
    /// Gets whether another assembly declares <paramref name="member"/>, so that the program has to take it as it is.
    /// </summary>
    public static bool IsFromLibrary(ValueSymbol member) => member.ContainingType is MetadataTypeSymbol;

    /// <summary>
    /// Gets why no program can use <paramref name="member"/>, one of another assembly, as far as the member itself is the reason, or
    /// <see langword="null"/> if there is no such reason.
    /// </summary>
    public static MemberObstacle? OwnObstacleOf(ValueSymbol? member) => member switch
    {
        MetadataMethod method => method.OwnObstacle,
        MetadataProperty property => property.OwnObstacle,
        _ => null,
    };

    /// <summary>
    /// Gets whether <paramref name="member"/> is one of .NET that no Silk compiler emitted, so that its nulls only mean what its own language checks.
    /// </summary>
    public static bool IsOfOtherLanguage(ValueSymbol member)
        => member.ContainingType is { IsFromSilk: false };

    /// <summary>
    /// Gets <paramref name="member"/> itself if it is a method, or its accessors.
    /// </summary>
    public static IEnumerable<FunctionSymbol> MethodsOf(ValueSymbol member)
        => PropertyOf(member) is ValueMemberSymbol { GetMethod: var getter, SetMethod: var setter } ? new[] { getter, setter }.OfType<FunctionSymbol>() : [(FunctionSymbol)member];

    /// <summary>
    /// Gets the interface members that <paramref name="member"/>, a method or property, implements, or overrides if it is one of
    /// an interface.
    /// </summary>
    public static IEnumerable<ValueSymbol> ImplementedBy(ValueSymbol member) => member switch
    {
        FunctionSymbol function => function.Implemented,
        ValueMemberSymbol property => property.Implemented,
        _ => [],
    };

    /// <summary>
    /// Gets the methods that .NET matches for <paramref name="member"/>, one of an interface: it or its accessors, or for an
    /// override those that it overrides.
    /// </summary>
    public static IEnumerable<FunctionSymbol> SlotsOf(ValueSymbol member) => MethodsOf(member).SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method));

    /// <summary>
    /// Gets those of <see cref="SlotsOf"/> that another assembly declares.
    /// </summary>
    public static IEnumerable<MetadataMethod> SlotsInLibraryOf(ValueSymbol member) => SlotsOf(member).OfType<MetadataMethod>();

    /// <summary>
    /// Gets whether <paramref name="type"/>, a .NET class, has neither an implementation nor a default for
    /// <paramref name="member"/>, one of an interface.
    /// </summary>
    public static bool IsLeftToSubclasses(MetadataTypeSymbol type, ValueSymbol member) => SlotsOf(member).Any(type.LeavesToSubclasses);

    /// <summary>
    /// Gets the member of a class or struct that <paramref name="member"/>, one of an interface, is implemented by, as the
    /// pairs of methods that .NET matches: the methods themselves, or the accessors of the properties.
    /// </summary>
    public static IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> MethodsToMatch(ValueSymbol member, ValueSymbol implementation)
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
    public static ValueSymbol? FindNamedMember(MetadataTypeSymbol @interface, MetadataMethod slot)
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
            ? declared.Methods.Concat<ValueSymbol>(declared.Properties).Concat(declared.ExplicitMembers).SelectMany(MethodsOf).Any(own => own.CalledThrough.Contains(slot) || own.ExplicitlyImplemented.Contains(slot))
            : @interface is MetadataTypeSymbol { Assembly.IsSilk: true } dotNet && dotNet.ExplicitImplementations.Any(own => own.Overridden == slot));

    /// <summary>
    /// Gets <paramref name="member"/>, one of an interface, and all those among <paramref name="candidates"/>, members of the
    /// interfaces of one type, that .NET cannot implement apart from it, because one overrides the other or both override the
    /// same one. They have the same name and parameters.
    /// </summary>
    public static ImmutableArray<ValueSymbol> FindShared(ValueSymbol member, IEnumerable<ValueSymbol> candidates)
    {
        List<ValueSymbol> others = [.. candidates.Where(other => other != member && other.Name == member.Name)];
        var shared = ImmutableArray.CreateBuilder<ValueSymbol>();
        shared.Add(member);
        for (var i = 0; i < shared.Count; i++)
        {
            var current = shared[i];
            shared.AddRange(others.FindAll(AreShared));
            others.RemoveAll(AreShared);

            bool AreShared(ValueSymbol other) => ImplementedBy(current).Contains(other) || ImplementedBy(other).Contains(current);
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

    /// <summary>
    /// Gets whether <paramref name="function"/> has a body in braces and no return type, so that it returns nothing.
    /// </summary>
    public static bool LacksReturnType(FunctionSymbol function) => function.Declaration is { ReturnType: null, Body: BlockFunctionBody };
}
