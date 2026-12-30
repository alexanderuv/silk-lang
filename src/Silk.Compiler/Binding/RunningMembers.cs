using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Decides which member the objects of a class or struct run for each member of an interface, and which of them can change the struct.
/// </summary>
internal sealed class RunningMembers(UnknownMembers unknown, InheritedMembers inherited, IMemberTypes memberTypes)
{
    /// <summary>Finds what the objects of <paramref name="type"/> run for <paramref name="member"/>, one of an interface that it has.</summary>
    public RunningMember Find(DeclaredTypeSymbol type, MemberSymbol member)
    {
        if (unknown.IsInConflict(type, member))
            return new RunningMember.Unknown();
        if (!type.AllInterfaces.Contains(member.ContainingType))
            return FindForDotNetBase(type, member);
        if (inherited.FindExplicitImplementation(type, member) is { } @explicit)
        {
            if (@explicit.ContainingType is not { IsInterface: true } declaring)
                return new RunningMember.OfClass(@explicit);
            if (declaring == type)
                return new RunningMember.Default(declaring, @explicit);
            // What the .NET base class implements for an interface of its own comes before every body in an interface.
            if (inherited.IsKeptByDotNet(type, member) || RunsWhatItOverrides(type, member))
                return type.HasDotNetInterface(member.ContainingType) ? new RunningMember.FromDotNet(Member: null) : new RunningMember.None(ReasonNotToRun.KeptByDotNet);
            return FindSeveral(type, member) ?? (RunningMember)new RunningMember.Default(declaring, @explicit);
        }

        if (inherited.FindSettlingInterface(type, member) is { } settling)
            return new RunningMember.Default(settling, Member: null);

        var like = inherited.FindMemberLike(type, member);
        var fitting = like is not null && inherited.CanImplement(like, member) ? like : null;
        var unusable = fitting is null ? null : inherited.FindMethodThatNeedsGenericTypes(type, member, fitting);
        if (inherited.IsLeftToDotNet(type, member))
        {
            if ((fitting is null || unusable is not null) && FindKeptInLibrary(type, member) is { } kept)
                return new RunningMember.None(ReasonNotToRun.KeptInLibrary, kept);
            if (!DiffersInNothing(type, member, like))
                return new RunningMember.FromDotNet(unusable is null ? fitting : null);
        }

        if (unusable is not null)
            return new RunningMember.None(ReasonNotToRun.NeedsGenericTypes, like, unusable);
        if (fitting is not null)
            return new RunningMember.OfClass(fitting);

        // A base class keeps what it implements, unless the type lists the interface again. An override of the kept member runs instead,
        // even if it doesn't fit.
        if (!type.OwnInterfaces.Contains(member.ContainingType)
            && !HasDefaultInBase(type, member)
            && inherited.FindKeptImplementations(type, member) is [var keptInBase]
            && inherited.CanImplement(keptInBase, member))
        {
            return like is null || like.Methods.Any(own => keptInBase.Methods.Any(own.Overrides))
                ? new RunningMember.None(ReasonNotToRun.DoesNotFit, like)
                : new RunningMember.OfClass(keptInBase);
        }

        if (like is not null)
            return new RunningMember.None(ReasonNotToRun.DoesNotFit, like);
        if (inherited.MembersLike(type, member).Any())
            return new RunningMember.None(ReasonNotToRun.NotPublic, inherited.FindMemberLikeThatIsNotPublic(type, member));
        if (RunsWhatItOverrides(type, member))
            return new RunningMember.None(ReasonNotToRun.KeptByDotNet);

        return (RunningMember?)FindSeveral(type, member) ?? FindDefault(type, member) ?? (RunningMember)new RunningMember.None(ReasonNotToRun.Missing);
    }

    /// <summary>
    /// Finds the default that runs for <paramref name="member"/>, one of an interface, on <paramref name="type"/>, which can be one of a library.
    /// Unlike <see cref="Find"/>, this doesn't ask for the types of members, which may still be inferred while a body is bound.
    /// </summary>
    /// <returns>The default, or <see langword="null"/> if another member runs or nothing does.</returns>
    public RunningMember.Default? FindDefaultOn(NamedTypeSymbol type, MemberSymbol member)
        => inherited.FindExplicitImplementation(type, member) switch
        {
            { ContainingType: { IsInterface: true } declaring } body => new RunningMember.Default(declaring, body),
            null when !inherited.HasMemberLike(type, member) || inherited.FindSettlingInterface(type, member) is not null => FindDefault(type, member),
            _ => null,
        };

    /// <summary>
    /// Finds the member that changes <paramref name="type"/> when <paramref name="function"/>, a method or getter of an interface, is called on
    /// an object that holds the struct. That is what runs if it is <c>mutating</c>, or one that the default which runs may call.
    /// </summary>
    /// <param name="type">The struct.</param>
    /// <param name="function">The method or getter.</param>
    /// <param name="property">The .NET property that the call reads, if it reads one.</param>
    public MemberSymbol? FindChangeByCall(StructSymbol type, FunctionSymbol function, MetadataProperty? property)
    {
        MemberSymbol member = function is AccessorSymbol accessor ? accessor.Property : property is null ? function : property;
        if (member.ContainingType is not { IsInterface: true } owner)
            return null;

        // Nothing implements or overrides a 'private' method.
        if (function.Visibility == Visibility.Private)
            return FindChangeFrom(type, owner);

        return Find(type, member) switch
        {
            RunningMember.Default(var declaring, _) => FindChangeFrom(type, declaring),
            RunningMember.OfClass(MethodSymbol { IsMutating: true } own) => own,
            _ => null, // A getter of a struct never changes it.
        };
    }

    /// <summary>
    /// Finds the first <c>mutating</c> member of <paramref name="type"/> that a default in <paramref name="start"/> may call. The default reaches
    /// the members of that interface, of those it extends, and of those that override one of these members with a default.
    /// </summary>
    public MemberSymbol? FindChangeFrom(NamedTypeSymbol type, NamedTypeSymbol start)
    {
        List<MemberSymbol> changing = [.. ChangingImplementationsOf(type)];
        if (changing.Count == 0)
            return null;

        HashSet<NamedTypeSymbol> reached = [];
        Stack<NamedTypeSymbol> pending = new([start]);
        while (pending.TryPop(out var next))
        {
            if (!reached.Add(next))
                continue;

            foreach (var extended in next.AllInterfaces)
                pending.Push(extended);
            foreach (var member in next.PublicMembers)
            {
                if (FindDefaultOn(type, member) is not { } running)
                    continue;

                pending.Push(running.Declaring);
                foreach (var method in member.Methods.OfType<MetadataMethod>())
                {
                    foreach (var overriding in OverridesInInterfacesOf(type, method))
                        pending.Push(overriding.Interface);
                }
            }
        }

        return changing.Find(member => inherited.ImplementedIn(type, member)
            .Any(implemented => implemented is not ValueMemberSymbol { HasSetter: false } && reached.Contains(implemented.ContainingType!)));
    }

    /// <summary>
    /// Gets what <see cref="StructSymbol.ChangingImplementations"/> does, also for a struct of another assembly.
    /// </summary>
    private IEnumerable<MemberSymbol> ChangingImplementationsOf(NamedTypeSymbol type) => type switch
    {
        StructSymbol declared => declared.ChangingImplementations,
        { IsValueType: true } => type.DeclaredMembers.Where(member
            => (member is ValueMemberSymbol { SetMethod: var setter } ? setter : (FunctionSymbol)member) is { IsMutating: true }
                && inherited.ImplementedIn(type, member).Any(implemented => implemented is not ValueMemberSymbol { HasSetter: false })),
        _ => [],
    };

    /// <summary>
    /// Finds what runs for an interface that only the .NET base class has. What that class runs stays, or an override of it, and a member of
    /// the type doesn't implement the interface.
    /// </summary>
    private RunningMember FindForDotNetBase(DeclaredTypeSymbol type, MemberSymbol member)
        => inherited.IsImplementedByDotNet(type, member) || type is ClassSymbol { DotNetBaseClass: { } library } && member.Slots.All(library.HasBodyFor)
            ? new RunningMember.FromDotNet(Member: null)
            : !inherited.IsLeftOutByDotNet(type, member) && FindDefaultApart([.. type.InterfacesOfDotNetBase], member) is { } running
                ? new RunningMember.Default(running.ContainingType!, running)
            : new RunningMember.None(ReasonNotToRun.Missing);

    /// <summary>
    /// Finds the default for a member among the interfaces of a type. There is none if an override without a body leaves open a member
    /// that .NET can only implement together with this one.
    /// </summary>
    public static MemberSymbol? FindDefaultAmong(ImmutableArray<NamedTypeSymbol> interfaces, MemberSymbol member)
    {
        List<MemberSymbol> withoutBody =
        [
            .. FindShared(member, interfaces.SelectMany(static inherited => inherited.PublicMembers)).Where(static shared => shared.IsAbstract && shared.Implemented.Count > 0),
        ];
        // One that another interface overrides again takes nothing away.
        if (withoutBody.Count > 0 && withoutBody.Except(interfaces.SelectMany(static inherited => inherited.DeclaredMembers).SelectMany(static own => own.Implemented)).Any())
            return null;

        return FindDefaultApart(interfaces, member);
    }

    /// <summary>
    /// Finds the default for a member that a base class of another language can implement apart from others, so only an override of the
    /// member itself takes it away.
    /// </summary>
    public static MemberSymbol? FindDefaultApart(ImmutableArray<NamedTypeSymbol> interfaces, MemberSymbol member)
    {
        var overrides = FindClosestOverrides(interfaces, member);
        return overrides.Exists(static own => own.IsAbstract) ? null
            : overrides is [var first, ..] ? first
            : member.IsAbstract ? null : member;
    }

    /// <summary>Finds the first interface of <paramref name="type"/> that gives <paramref name="method"/> a body which no program can name.</summary>
    public static NamedTypeSymbol? FindInterfaceWithBody(NamedTypeSymbol type, FunctionSymbol method)
        => method is MetadataMethod dotNet
            ? OverridesInInterfacesOf(type, dotNet).Find(static other => other is { IsAbstract: false, IsNamed: false }).Interface
            : null;

    /// <summary>Finds the body that the interfaces of <paramref name="type"/> give <paramref name="member"/>, whatever the classes declare.</summary>
    public static RunningMember.Default? FindDefault(NamedTypeSymbol type, MemberSymbol member)
    {
        if (member.Slots.Select(slot => FindInterfaceWithBody(type, slot)).FirstOrDefault(static declaring => declaring is not null) is { } unnamed)
            return IsAbstractIn(type, member) ? null : new RunningMember.Default(unnamed, Member: null);

        return FindDefaultAmong([.. type.AllInterfaces], member) is { } running && !(running == member && IsAbstractIn(type, member))
            ? new RunningMember.Default(running.ContainingType!, running)
            : null;
    }

    /// <summary>Finds two overrides that compete, if one is explicit. <see cref="MemberChecks"/> compares implicit ones itself.</summary>
    private static RunningMember.Several? FindSeveral(DeclaredTypeSymbol type, MemberSymbol member)
        => FindClosestOverrides(type.AllInterfaces, member) is [var first, .., var second] overrides && overrides.Exists(static own => own.IsExplicit)
            ? new RunningMember.Several(first, second)
            : null;

    /// <summary>Finds the member that an abstract .NET base class keeps for <paramref name="member"/>, although it does not fit.</summary>
    public MemberSymbol? FindKeptInLibrary(DeclaredTypeSymbol type, MemberSymbol member)
        => type is ClassSymbol { DotNetBaseClass.IsAbstract: true }
            ? inherited.FindKeptImplementations(type, member).FirstOrDefault(own => !inherited.CanImplement(own, member))
            : null;

    /// <summary>.NET takes any <c>void</c> method for one that returns nothing, but in Silk <c>Nothing</c> counts only as itself.</summary>
    private bool DiffersInNothing(DeclaredTypeSymbol type, MemberSymbol member, MemberSymbol? like)
        => member is MetadataMethod { DeclaringType: var @interface }
            && !type.HasDotNetInterface(@interface)
            && like is MetadataMethod
            && (memberTypes.TypeOf(like) == TypeSymbol.Nothing) != (memberTypes.TypeOf(member) == TypeSymbol.Nothing);

    /// <summary>Gets whether the base class of <paramref name="type"/> runs a default for <paramref name="member"/>.</summary>
    private bool HasDefaultInBase(DeclaredTypeSymbol type, MemberSymbol member)
        => type.BaseClass is ClassSymbol baseClass ? baseClass.IsOrImplements(member.ContainingType!) && Find(baseClass, member) is RunningMember.Default
            : type is ClassSymbol { DotNetBaseClass: { } library } && library.InheritedBridges.Intersect(member.Slots).Any();

    /// <summary>Gets whether the .NET base class implements what <paramref name="member"/> overrides.</summary>
    private bool RunsWhatItOverrides(DeclaredTypeSymbol type, MemberSymbol member)
        => member.Methods.Any(method => method.CalledThrough.Any(overridden
            => overridden is MetadataMethod dotNet && type.HasDotNetInterface(dotNet.DeclaringType) && inherited.IsImplementedByDotNet(type, dotNet)));
}
