using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The interface members that an abstract class leaves to its subclasses (rule 4.10). In .NET the class has an abstract member
/// for each, which C# code overrides, and so does a program that cannot name the interface (rule 4.10.3). For every other
/// class they are members of the interface alone, and what implements them is matched with the abstract members here (runtime
/// semantics 10.13).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether <paramref name="type"/>, a class of the program or the .NET class that it extends, can override
    /// <paramref name="member"/>, a .NET method or property, where a Silk compiler added that for an interface member (see
    /// <see cref="MetadataMethod.IsLeftOut"/>). Any other can be overridden as far as this is concerned. The member is one of the
    /// class only while it is abstract. A class that has the interfaces implements the members of these instead.
    /// </summary>
    private bool IsInheritedIfLeftOut(NamedType type, ValueSymbol member)
        => !IsLeftOut(member)
            || type.Definition!.StillLeavesOut(member)
                && !((type.InheritedBy ?? type.PlainSuperOf) is { } inheriting && HasInterfacesOf(inheriting, member));

    /// <summary>
    /// Gets the members <paramref name="name"/> that <paramref name="type"/>, a .NET class, leaves out and that are used through
    /// it, or that a class of the program inherits from it. For a value of the class itself they are those of the interface, as in
    /// the assembly of the class, unless the program cannot name that or the class implements them explicitly.
    /// </summary>
    /// <param name="type">The .NET class.</param>
    /// <param name="name">The name.</param>
    /// <param name="isOverridden">Gets whether the class of the program overrides a member, which is then left out of the result.</param>
    private IEnumerable<ValueSymbol> LeftOutMembersOf(NamedType type, string name, Func<ValueSymbol, bool>? isOverridden = null)
    {
        if (type.Definition is not { } dotNet)
            return [];

        var leftOut = AllLeftOutMembersOf(type, name).Where(member => isOverridden?.Invoke(member) is not true);
        return (type.InheritedBy ?? type.PlainSuperOf) is { } inheriting
            // The class can list another interface with a member that says more. If it has those of the member, only one that says
            // more than all that it can use is needed, unless it implements them explicitly.
            ? leftOut.Where(member => HasInterfacesOf(inheriting, member)
                ? !inheriting.AllInterfaces.Where(inheriting.CanUse).SelectMany(PublicMembersOf).Where(other => IsLike(other, member))
                    // Another type may be being inferred from this use. It is not needed if one that is known says enough.
                    .OrderByDescending(IsTypeKnown)
                    .Any(other => SaysAtLeast(other, member) || SlotsOf(other).Intersect(SlotsFor(member)).Any() && IsOnlyInInterface(inheriting, other))
                : !inheriting.AllInterfaces.SelectMany(PublicMembersOf).Any(other => IsLike(other, member)
                    && SaysAtLeast(other, member)
                    && !SaysTheSame(other, member)
                    && !IsOnlyInInterface(inheriting, other)))
            : leftOut.Select(member => dotNet.LeftOutInterfaces.SelectMany(PublicMembersOf)
                .FirstOrDefault(other => IsLike(other, member) && SaysTheSame(other, member) && IsLeftToSubclasses(dotNet, other) && !IsOnlyInInterface(dotNet, other)) ?? member);
    }

    /// <summary>
    /// Gets the members <paramref name="name"/> that <paramref name="type"/>, a .NET class, leaves out, also those that are not
    /// used through it because an interface has one that says more (see <see cref="LeftOutMembersOf"/>).
    /// </summary>
    private static IEnumerable<ValueSymbol> AllLeftOutMembersOf(NamedType type, string name)
        => type.Definition is { } dotNet ? dotNet.LeftOutMembers.Where(member => member.Name == name && dotNet.StillLeavesOut(member)) : [];

    /// <summary>
    /// Gets whether <paramref name="type"/>, a .NET class, has neither an implementation nor a default for
    /// <paramref name="member"/>, one of an interface.
    /// </summary>
    private static bool IsLeftToSubclasses(MetadataTypeSymbol type, ValueSymbol member) => SlotsOf(member).OfType<MetadataMethod>().Any(type.LeavesToSubclasses);

    private static bool IsLeftOut(ValueSymbol? member) => member is MetadataMethod { IsLeftOut: true } or MetadataProperty { IsLeftOut: true };

    /// <summary>
    /// Gets whether <paramref name="type"/> has the interface of <paramref name="member"/> only because its .NET base class
    /// leaves out others of its members (see <see cref="MetadataTypeSymbol.LeftOutInterfaces"/>), and implements this one. As
    /// long as the program does not list the interface again, that implementation stays, and the type may have another member
    /// like it. That is only so below a class that is not from Silk, because a type inherits all interfaces of one that is
    /// (rule 4.10.3).
    /// </summary>
    private static bool IsKeptFromLibrary(NamedTypeSymbol type, ValueSymbol member)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { LeftOutInterfaces.IsEmpty: false } baseClass }
            || baseClass.AllInterfaces.Contains(member.ContainingType)
            || !SlotsOf(member).All(slot => slot is MetadataMethod method && baseClass.Implements(method)))
        {
            return false;
        }

        HashSet<NamedTypeSymbol> own = [.. SlotsOf(member).Select(static slot => slot.ContainingType).OfType<NamedTypeSymbol>(), member.ContainingType!];
        for (var current = type as DeclaredTypeSymbol; current is not null; current = BaseClassOf(current))
        {
            if (current.Interfaces.Any(listed => own.Contains(listed) || own.Overlaps(listed.AllInterfaces)))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Gets the methods and accessors of interfaces that <paramref name="type"/> keeps from its .NET base class (see
    /// <see cref="IsKeptFromLibrary"/>), but for which .NET would take a method of the type if that listed the interface.
    /// </summary>
    private IEnumerable<MetadataMethod> KeptWithMethodLike(ClassSymbol type)
        => type.DotNetBaseClass is not { LeftOutInterfaces.IsEmpty: false } ? [] : type.AllInterfaces
            .SelectMany(PublicMembersOf)
            .Where(member => IsKeptFromLibrary(type, member))
            .SelectMany(SlotsOf)
            .OfType<MetadataMethod>()
            .Where(slot => FindMethodLike(type, slot) is not null)
            .Distinct();

    /// <summary>
    /// Finds the method or accessor that <paramref name="type"/> or a base class in the program declares and that .NET would
    /// match with <paramref name="slot"/>, one of an interface.
    /// </summary>
    private FunctionSymbol? FindMethodLike(ClassSymbol type, MetadataMethod slot)
        => FunctionsLike(type, slot).FirstOrDefault(static own => own is { IsVirtual: true, EnclosingType: not null });

    /// <summary>
    /// Finds the <see cref="ClassSymbol.InterfacesLeftToLibrary"/> of <paramref name="type"/>.
    /// </summary>
    private ImmutableArray<NamedTypeSymbol> FindInterfacesLeftToLibrary(ClassSymbol type)
    {
        HashSet<NamedTypeSymbol> declaring = [.. KeptWithMethodLike(type).Select(static slot => slot.DeclaringType)];
        return declaring.Count == 0 ? [] : [.. type.AllInterfaces.Where(inherited => declaring.Contains(inherited) || declaring.Overlaps(inherited.AllInterfaces))];
    }

    /// <summary>
    /// Reports each member that <paramref name="type"/> implements but cannot, because it would have to list the interface in
    /// .NET, which would then take a method of the program for another member that the .NET base class implements. The base
    /// class has no abstract member that could be overridden instead (rule 4.10.3).
    /// </summary>
    private void ReportReplacedInLibrary(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } baseClass } @class)
            return;

        var kept = KeptWithMethodLike(@class).ToLookup(static slot => slot.DeclaringType);
        if (kept.Count == 0)
            return;

        HashSet<MetadataMethod> represented = [.. baseClass.LeftOutMembers.SelectMany(SlotsFor)];
        foreach (var slots in kept)
        {
            // One that the class does not implement either is reported for that.
            if (slots.Key.Methods.FirstOrDefault(method => method is { IsVirtual: true, IsStatic: false }
                && baseClass.LeavesToSubclasses(method)
                && !represented.Contains(method)
                && !(FindNamedMember(slots.Key, method) is { } named && FindRunning(type, named) is null)) is not { } leftOut)
            {
                continue;
            }

            var replaced = slots.First();
            var own = FindMethodLike(@class, replaced)!;
            var (implementing, owner) = TypeNames.Of(type, slots.Key);
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.CannotImplement,
                type.Declaration.Name.Span,
                implementing,
                $"{owner}.{NameOf(leftOut)}",
                $".NET would then run '{own.EnclosingType!.Name}.{(own is AccessorSymbol accessor ? accessor.Property.Name : own.Name)}' for '{owner}.{NameOf(replaced)}'");

            string NameOf(MetadataMethod slot) => (FindNamedMember(slots.Key, slot) ?? slot).Name;
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class of the program, knows every interface member that its .NET base class leaves
    /// to <paramref name="leftOut"/> (see <see cref="IsKnownTo"/>), so that it implements these like a class in the assembly of the
    /// base class. A class of C# can implement them all explicitly and still leave the abstract member, which a subclass must then
    /// override itself.
    /// </summary>
    private bool HasInterfacesOf(DeclaredTypeSymbol type, ValueSymbol leftOut)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } baseClass })
            return false;

        HashSet<FunctionSymbol> known = [.. type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => IsLike(member, leftOut) && IsKnownTo(type, member)).SelectMany(SlotsOf)];
        List<MetadataMethod> slots = [.. SlotsFor(leftOut)];
        return slots.Where(baseClass.LeavesToSubclasses).All(known.Contains)
            && !(slots.TrueForAll(baseClass.Implements) && baseClass.StillLeavesOut(leftOut));
    }

    /// <summary>
    /// Gets the methods and accessors of interfaces that <paramref name="leftOut"/> stands for, a member that a Silk compiler
    /// added to a class of another assembly: those that this class leaves out.
    /// </summary>
    private IEnumerable<MetadataMethod> SlotsFor(ValueSymbol leftOut)
    {
        var declaring = MethodsOf(leftOut).OfType<MetadataMethod>().First().DeclaringType;
        return declaring.Supertypes.Types
            .Where(static supertype => supertype.IsInterface)
            .SelectMany(PublicMembersOf)
            .Where(member => IsLike(member, leftOut))
            .SelectMany(SlotsOf)
            .OfType<MetadataMethod>()
            .Where(declaring.LeavesToSubclasses)
            .Distinct();
    }

    /// <summary>
    /// Gets whether <paramref name="member"/> and <paramref name="other"/> have the same name, and are two properties or two
    /// methods with the same parameters.
    /// </summary>
    private bool IsLike(ValueSymbol member, ValueSymbol other) => member.Name == other.Name && AreSameMember(member, other);

    /// <summary>
    /// Gets the methods that .NET matches for <paramref name="member"/>, one of an interface: it or its accessors, or for an
    /// override those that it overrides.
    /// </summary>
    private static IEnumerable<FunctionSymbol> SlotsOf(ValueSymbol member) => MethodsOf(member).SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method));

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class that can be created, must be reported for not overriding
    /// <paramref name="member"/>, an abstract one of its .NET base class. That is so for every member that a Silk compiler did not
    /// add for one of an interface. For the others it depends on whether the type has the interfaces:
    /// <list type="bullet">
    /// <item>If it does, it is reported for the members of these instead (see also <see cref="FindMissingLikeLeftOut"/>).</item>
    /// <item>If it does not, it is, unless it has been for a member of the other kind that .NET would match (rule 4.10.7).</item>
    /// </list>
    /// </summary>
    private bool LacksDotNetMember(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (!IsLeftOut(member))
            return true;

        return !HasInterfacesOf(type, member)
            && !InterfacesOfDotNetBase(type).SelectMany(PublicMembersOf).Any(other => IsLike(other, member) && IsTakenOfOtherKind(type, other));
    }

    /// <summary>
    /// Gets whether <paramref name="member"/>, an abstract one of an interface that <paramref name="type"/> has, runs a body in
    /// an interface of C# that no program can name.
    /// </summary>
    private bool HasOnlyUnnamedBody(DeclaredTypeSymbol type, ValueSymbol member)
        => IsAbstract(member) && !IsAbstractIn(type, member) && FindRunning(type, member) is null;

    /// <summary>
    /// Gets whether .NET runs <paramref name="leftOut"/>, a member that a Silk compiler added to a class of another assembly, for
    /// <paramref name="member"/>, one of an interface, unless a class overrides it: it was added for that, or it has the same
    /// signature.
    /// </summary>
    private bool StandsInDotNetFor(ValueSymbol leftOut, ValueSymbol member)
        => HasRuntimeMatch(leftOut, member) || MethodsOf(member).Intersect(SlotsFor(leftOut)).Any();

    /// <summary>
    /// Finds what runs for <paramref name="member"/>, one of an interface that <paramref name="type"/> has, on the objects of
    /// that class: a member of it or a base class, or else a default.
    /// </summary>
    /// <returns>The member, which can be abstract if it is one of a class, or <see langword="null"/> if the class leaves it out.</returns>
    private ValueSymbol? FindRunning(DeclaredTypeSymbol type, ValueSymbol member)
        => FindExplicitImplementation(type, member)
            ?? FindImplementation(type, member)
            ?? FindDefaultAmong([.. type.AllInterfaces], member);

    /// <summary>
    /// Adds the <see cref="ClassSymbol.LeftOutMembers"/> to every abstract class of the program that one of another assembly can
    /// extend, and finds what its subclasses, and those of a class of another Silk assembly, need to override these in .NET.
    /// The types of all members must be known, and so must the other bridges.
    /// </summary>
    private void DefineLeftOutMembers(Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        // Nothing is emitted for a program with an error, whose members may not fit together.
        if (_programDiagnostics.HasErrors)
            return;

        Dictionary<ClassSymbol, ImmutableArray<LeftOutMember>> known = [];
        foreach (var type in _typesInOrder.OfType<ClassSymbol>())
        {
            Stack<ClassSymbol> pending = [];
            for (var current = type; current is not null && !known.ContainsKey(current); current = BaseClassOf(current))
                pending.Push(current);
            foreach (var current in pending)
                known.Add(current, DefineLeftOutMembers(current, BaseClassOf(current) is { } baseClass ? known[baseClass] : FromLibrary(current), forwarders));
        }

        ImmutableArray<LeftOutMember> FromLibrary(ClassSymbol type)
        {
            if (type.DotNetBaseClass is not { } dotNet)
                return [];

            ImmutableArray<MetadataMethod> bridged = [.. dotNet.InheritedBridges];
            return
            [
                .. dotNet.LeftOutMembers.Select(member =>
                {
                    ImmutableHashSet<FunctionSymbol> slots = [.. SlotsFor(member)];
                    var earlier = EarlierInLibrary(dotNet, member);
                    return new LeftOutMember(member, slots, [.. MethodsOf(member)])
                    {
                        IsOpen = dotNet.StillLeavesOut(member),
                        RunsInLibrary = !dotNet.StillLeavesOut(member),
                        Matched = slots,
                        Replaced = ReplacedInLibrary(dotNet, member),
                        Earlier = earlier,
                        Apart = [.. bridged.Where(slot => MethodsOf(member).Concat(earlier).Any(own => IsMatched(type, own, slot)))],
                    };
                }),
            ];
        }
    }

    /// <summary>
    /// Does what <see cref="DefineLeftOutMembers(Dictionary{FunctionSymbol, MethodSymbol})"/> does for <paramref name="type"/>,
    /// whose base class has <paramref name="inherited"/>.
    /// </summary>
    /// <returns>Those that the subclasses of <paramref name="type"/> have.</returns>
    private ImmutableArray<LeftOutMember> DefineLeftOutMembers(ClassSymbol type, ImmutableArray<LeftOutMember> inherited, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        List<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges = [];
        List<LeftOutMember> members = [.. inherited.Select(member => LeadReplaced(type, OverrideLeftOut(type, member, bridges, forwarders), bridges))];
        if (inherited.Zip(members).Where(static pair => pair.First.Methods.Length > pair.Second.Methods.Length || pair.First.Running != pair.Second.Running)
            .Select(pair => FindHiddenRunWith(type, pair.First.Member))
            .FirstOrDefault(static hidden => hidden is not null) is { } hidden)
        {
            ReportNeedForHidden(type, hidden);
        }

        members.RemoveAll(static member => member.Methods.IsEmpty);
        if (type.IsAbstract && CanBeExtendedOutside(type))
            AddLeftOutMembers(type, members, bridges);
        ImmutableArray<(FunctionSymbol Member, FunctionSymbol Implementation)> past = [.. BridgesPastLeftOut(type, forwarders)];
        type.LeftOutBridges = [.. bridges, .. past.Where(added => !type.Bridges.Concat(bridges).Any(bridge => bridge.Member == added.Member))];
        // A subclass that has another default for one of these needs a bridge of its own.
        return [.. members.Select(member => member with { Apart = member.Apart.Union(past.Select(static bridge => bridge.Member).Where(slot => MethodsOf(member.Member).Any(own => IsMatched(type, own, slot)))) })];
    }

    /// <summary>
    /// Finds a method of an interface that .NET matches with <paramref name="leftOut"/>, an abstract member of a base class, so that
    /// it would run what <paramref name="type"/> has for that. But the type has a default for the method, and no bridge can lead
    /// there, because the type cannot use the interface that has it.
    /// </summary>
    private MetadataMethod? FindHiddenRunWith(ClassSymbol type, ValueSymbol leftOut)
        => type.DotNetBaseClass is not { } dotNetBase ? null
            : type.AllInterfaces.SelectMany(PublicMembersOf)
                .Where(member => IsLike(member, leftOut)
                    && FindRunning(type, member) is { ContainingType: { IsInterface: true } declaring }
                    && !CanUse(type, declaring))
                .SelectMany(MethodsOf)
                .OfType<MetadataMethod>()
                .FirstOrDefault(method => method.CalledThrough.IsEmpty
                    && !dotNetBase.HasBodyFor(method)
                    && IsLookedUpIn(leftOut.ContainingType!, method.DeclaringType)
                    && MethodsOf(leftOut).Any(own => own.Name == method.Name && HasRuntimeSignatureOf(own, method)));

    /// <summary>
    /// Gets whether .NET looks in <paramref name="type"/>, a class, for the methods of <paramref name="interface"/>, although a
    /// base class has that too: directly below an abstract class, or if the type lists the interface.
    /// </summary>
    private static bool IsLookedUpIn(NamedTypeSymbol type, NamedTypeSymbol @interface)
        => type is MetadataTypeSymbol dotNet
            ? dotNet.SilkBaseClass is not { Kind: not MetadataTypeKind.AbstractClass } || dotNet.ListedInterfaces.Contains(@interface)
            : type is ClassSymbol { HasAbstractBaseClass: true } || ((DeclaredTypeSymbol)type).ReimplementedInterfaces.Any(listed => listed == @interface || listed.AllInterfaces.Contains(@interface));

    /// <summary>
    /// Makes what runs in <paramref name="type"/> for an interface member override <paramref name="leftOut"/>, the abstract member
    /// that a base class has for it. A method that the class declares under its name and with its signature does so itself. For
    /// any other there is a bridge.
    /// </summary>
    /// <returns>What the subclasses have, without the methods that a public member of the class overrides from here on.</returns>
    private LeftOutMember OverrideLeftOut(
        ClassSymbol type, LeftOutMember leftOut, List<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        var methods = leftOut.Methods.RemoveAll(method => FunctionsNamed(type, method.Name).Any(own => own.Overridden is not null && (own.Overridden == method || OverridesInDotNet(type, own, method))));
        var result = leftOut with { Methods = methods };

        // One of another assembly is a member of a class that lacks the interfaces, which overrides it like any other.
        if (methods.IsEmpty || IsLeftOut(leftOut.Member) && !HasInterfacesOf(type, leftOut.Member))
            return result;

        ImmutableArray<ValueSymbol> alike = [.. type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => IsLike(member, leftOut.Member) && IsKnownTo(type, member))];
        ImmutableArray<ValueSymbol> represented = [.. alike.Where(member => SlotsOf(member).Any(leftOut.Slots.Contains))];
        // It runs what the member with its own type does.
        var main = represented.FirstOrDefault(member => SaysTheSame(member, leftOut.Member)) ?? represented.FirstOrDefault();
        // An explicit implementation may not be specific enough for an interface that a subclass adds, which leaves both out again.
        var running = main is not null && FindRunning(type, main) is { } found && !HasMoreSpecificType(leftOut.Member, found) ? found : null;
        if (main is not null && running?.ContainingType is not ClassSymbol && IsLeftToDotNet(type, main))
        {
            // The .NET base class implements that one, but the class can have a default for another.
            return result with { Apart = result.Apart.Union(BridgesPast(type, leftOut, result, isNew: false, alike, bridges, forwarders)) };
        }

        if (main is not null)
            result = result with { IsOpen = running is null };
        var isNew = running is not null
            && running != leftOut.Running
            && !(leftOut.RunsInLibrary && running.ContainingType is { IsInterface: true } declaring && HasDotNetInterface(type, declaring));
        if (isNew)
        {
            foreach (var (method, implementation) in MethodsToMatch(leftOut.Member, running!).Where(pair => methods.Contains(pair.Member)))
            {
                var isOfClass = IsPublicMemberOfClass(running!);
                if (isOfClass && CanOverride(implementation, method))
                    implementation.OverriddenLeftOut = method;
                else
                    bridges.Add((method, CalledIn(type, implementation, forwarders)));
                // What overrides the member of the class then runs, too.
                if (isOfClass)
                    result = result with { Methods = result.Methods.Remove(method) };
            }

            result = result with { Running = running, RunsInLibrary = false };
        }

        return result with { Apart = result.Apart.Union(BridgesPast(type, leftOut, result, isNew, alike, bridges, forwarders)) };

        // A method has one 'MethodImpl' for a base class, and overrides the closest one with its name and signature without it. A
        // method with a more specific type cannot override one that already has a bridge: .NET would not load a class below it.
        bool CanOverride(FunctionSymbol implementation, FunctionSymbol method)
            => implementation.EnclosingType == type
                && implementation.OverriddenLeftOut is null
                && (implementation.Overridden is not { } overridden || OverridesInDotNet(method, overridden) || leftOut.Replaced.Any(replaced => replaced.Method == overridden && replaced.Abstract == method))
                && (implementation.ReturnType.DotNetType != method.ReturnType.DotNetType ? !leftOut.HasBridge : implementation.Name == method.Name && IsClosestLike(type, implementation, method));
    }

    /// <summary>
    /// Adds a bridge for each method of <paramref name="alike"/>, interface members like the one that <paramref name="leftOut"/>
    /// is for, for which .NET would run what overrides that, but <paramref name="type"/> has another default. .NET takes a method
    /// of a class before any default.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="leftOut">The abstract member, as the base class has it.</param>
    /// <param name="own">The same as <paramref name="type"/> has it.</param>
    /// <param name="isNew">Whether something else runs for it than in the base class.</param>
    /// <param name="alike">The interface members.</param>
    /// <param name="bridges">The bridges of the class.</param>
    /// <param name="forwarders">See <see cref="ForwarderTo"/>.</param>
    /// <returns>The methods.</returns>
    private List<FunctionSymbol> BridgesPast(
        ClassSymbol type,
        LeftOutMember leftOut,
        LeftOutMember own,
        bool isNew,
        ImmutableArray<ValueSymbol> alike,
        List<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges,
        Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        List<FunctionSymbol> apart = [];
        foreach (var member in alike)
        {
            // A member of a class for it is matched like any other, and what the .NET base class has for it stays. No bridge can call
            // one of an interface that the type cannot use, so it is reported where .NET would need that (see 'FindHiddenRunWith'),
            // nor can one be for a member that Silk cannot declare (see 'CheckDefaultsLikeLeftOut').
            if (DeclarationObstacleOf(member) is not null || IsImplementedByDotNet(type, member) || FindRunning(type, member) is not { ContainingType: { IsInterface: true } declaring } running || !CanUse(type, declaring))
                continue;

            var isInherited = BaseClassOf(type) is { } baseClass
                ? baseClass.IsOrImplements(member.ContainingType!) && FindRunning(baseClass, member) == running
                : HasDotNetInterface(type, declaring);
            if (isInherited && !isNew)
                continue;

            foreach (var (method, implementation) in MethodsToMatch(member, running).Where(pair => pair.Member.CalledThrough.IsEmpty && CanUse(type, pair.Member.ContainingType)))
            {
                var isMatched = own.Matched.Contains(method)
                    || HasDotNetInterface(type, member.ContainingType)
                    || MethodsOf(leftOut.Member).Concat(leftOut.Earlier).Any(slot => slot.Name == method.Name && HasRuntimeSignatureOf(slot, method));
                if (isMatched && (running != own.Running || own.Apart.Contains(method) || leftOut.RunsInLibrary))
                {
                    if (!type.Bridges.Concat(bridges).Any(bridge => bridge.Member == method))
                        bridges.Add((method, CalledIn(type, implementation, forwarders)));
                    apart.Add(method);
                }
            }
        }

        return apart;
    }

    /// <summary>
    /// Gets the method that a bridge in <paramref name="type"/> calls to run <paramref name="implementation"/>.
    /// </summary>
    private static FunctionSymbol CalledIn(ClassSymbol type, FunctionSymbol implementation, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
        => implementation.EnclosingType == type || implementation.ExplicitlyImplemented.IsEmpty ? implementation : ForwarderTo(implementation, forwarders);

    private static bool IsPublicMemberOfClass(ValueSymbol member) => !IsExplicit(member) && member.ContainingType is { IsInterface: false };

    /// <summary>
    /// Adds an abstract member to <paramref name="type"/> for each member of its interfaces that it leaves out, and that a class
    /// could also declare there itself as an <c>abstract override</c>.
    /// </summary>
    /// <param name="type">The abstract class.</param>
    /// <param name="members">Those that it has from its base class, to which the new ones are added or whose place they take.</param>
    /// <param name="bridges">The bridges of the class.</param>
    private void AddLeftOutMembers(ClassSymbol type, List<LeftOutMember> members, List<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges)
    {
        List<ValueSymbol> remaining =
        [
            .. type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => DeclarationObstacleOf(member) is null
                && IsKnownTo(type, member)
                && FindRunning(type, member) is null
                && !IsImplementedByDotNet(type, member)
                && IsAbstractIn(type, member)),
        ];
        foreach (var member in remaining.ToList())
            LeadOverriddenFrom(member);

        while (remaining is [var first, ..])
        {
            ImmutableArray<ValueSymbol> alike = [.. remaining.Where(member => IsLike(member, first))];
            remaining.RemoveAll(alike.Contains);

            // One member implements them all, so it is the one that says the most (rule 4.9.1).
            if (alike.FirstOrDefault(member => alike.All(other => SaysAtLeast(member, other))) is not { } main)
                continue;

            // Another member stands for one that a base class implements only for its interface.
            ImmutableHashSet<FunctionSymbol> slots = [.. alike.SelectMany(SlotsOf)];
            var known = members.Find(member => member.IsOpen && IsLike(member.Member, main) && member.Slots.Overlaps(slots));
            ValueSymbol? overridden = null;
            if (known is not null && SaysTheSame(known.Member, main))
            {
                var leading = BridgesToLeftOut(known.Member);
                members[members.IndexOf(known)] = known with { Slots = known.Slots.Union(slots), Matched = known.Matched.Union(leading), Apart = known.Apart.Except(leading) };
                continue;
            }

            if (!CanDeclareLeftOut(type, main, alike, out overridden))
                continue;

            var added = CreateLeftOut(type, main, alike);
            type.LeftOutMembers = type.LeftOutMembers.Add(added);
            var leadingToAdded = BridgesToLeftOut(added);
            var leftOut = new LeftOutMember(added, slots, [.. MethodsOf(added)])
            {
                IsOpen = true,
                Matched = [.. known?.Matched ?? [], .. leadingToAdded],
                Replaced = Replace(type, added, known, overridden, members, bridges),
                Earlier = known is null ? [] : [.. known.Earlier, .. MethodsOf(known.Member)],
                Apart = known?.Apart.Except(leadingToAdded) ?? [],
            };
            if (known is not null)
                members.Remove(known);
            // The closest one comes first, because a method overrides that if both have its signature.
            members.Insert(0, leftOut);

            // .NET finds one with exactly the signature of the interface member itself, and the one that it replaces leads here. An
            // override in an interface is called through those that it overrides, also if a base class implements these.
            List<FunctionSymbol> BridgesToLeftOut(ValueSymbol target)
            {
                List<(FunctionSymbol Member, FunctionSymbol Implementation)> needed =
                [
                    .. alike.SelectMany(member => MethodsToMatch(member, target))
                        .SelectMany(static pair => pair.Member.CalledThrough.DefaultIfEmpty(pair.Member).Select(slot => (Member: slot, pair.Implementation)))
                        .Distinct()
                        .Where(pair => CanUse(type, pair.Member.ContainingType) && (known?.Apart.Contains(pair.Member) is true || !IsReached(pair.Member, pair.Implementation))),
                ];
                bridges.AddRange(needed);
                return needed.ConvertAll(static pair => pair.Member);
            }

            bool IsReached(FunctionSymbol method, FunctionSymbol implementation)
                => known?.Matched.Contains(method) is true
                    || HasRuntimeSignatureOf(implementation, method)
                        && !IsKeptApart(method)
                        && !members.Exists(other => other != known && (other.Matched.Contains(method) || MethodsOf(other.Member).Any(slot => slot.Name == method.Name && HasRuntimeSignatureOf(slot, method))))
                    || known?.Methods.Any(slot => slot.Name == method.Name && HasRuntimeSignatureOf(slot, method)) is true;

            // A class that only inherits the abstract member would keep the implementation of the .NET base class, unless the
            // abstract member overrides that.
            bool IsKeptApart(FunctionSymbol method)
                => overridden is null && method is MetadataMethod slot && type.DotNetBaseClass?.HasBodyFor(slot) is true;
        }

        // The class can leave out a member because a base class implements what that overrides with a member of .NET which does not
        // fit, but which another one hides (rule 4.10.3). An abstract member would not override the hidden one, so it is for the
        // overridden interface members, too. If the hiding member fits all that is left out, it is for them instead.
        void LeadOverriddenFrom(ValueSymbol member)
        {
            if (FindMemberLike(type, member, kept: []) is not { } hiding || hiding == FindMemberLike(type, member))
                return;

            ImmutableArray<ValueSymbol> together = [.. FindSharedMembers(member, type).Where(remaining.Contains)];
            ImmutableArray<ValueSymbol> overridden = [.. together.SelectMany(ImplementedBy).Distinct()];
            if (together.All(other => CanImplement(hiding, other) && FindMethodThatNeedsGenericTypes(type, other, hiding) is null))
            {
                remaining.RemoveAll(together.Contains);
                bridges.AddRange(overridden.SelectMany(other => BridgesTo(type, other, hiding)));
            }
            else
            {
                remaining.AddRange(overridden.RemoveAll(remaining.Contains));
            }
        }
    }

    /// <summary>
    /// Creates the abstract member of <paramref name="type"/> for <paramref name="alike"/>, members of its interfaces, with the
    /// signature of <paramref name="main"/>.
    /// </summary>
    private ValueSymbol CreateLeftOut(ClassSymbol type, ValueSymbol main, ImmutableArray<ValueSymbol> alike)
    {
        if (main is ValueMemberSymbol ofInterface)
        {
            var property = new PropertySymbol(type, ofInterface);
            property.Implement([.. alike.Cast<ValueMemberSymbol>()]);
            return property;
        }

        var method = MethodSymbol.CreateLeftOut(type, (FunctionSymbol)main);
        Implement(method, type, alike, compared: null);
        return method;
    }

    /// <summary>
    /// Gets whether a class can implement both <paramref name="member"/> and <paramref name="other"/> with a member that has the
    /// type and the accessors of the first.
    /// </summary>
    private bool SaysAtLeast(ValueSymbol member, ValueSymbol other)
        => HasAccessorsOf(member, other) && (TypeOf(member) == TypeOf(other) || !HasSetter(member) && !HasSetter(other) && IsSubtypeForOverride(TypeOf(member), TypeOf(other)));

    private static bool SaysTheSame(ValueSymbol member, ValueSymbol other) => TypeOf(member) == TypeOf(other) && HasAccessorsOf(member, other) && HasAccessorsOf(other, member);

    /// <summary>
    /// Gets whether <paramref name="member"/> has a getter and a setter if <paramref name="other"/> has them. A method has neither.
    /// </summary>
    private static bool HasAccessorsOf(ValueSymbol member, ValueSymbol other)
        => (HasGetter(member) || !HasGetter(other)) && (HasSetter(member) || !HasSetter(other));

    /// <summary>
    /// Gets whether a class of another assembly can extend <paramref name="type"/>, which is <c>abstract</c>.
    /// </summary>
    private static bool CanBeExtendedOutside(ClassSymbol type)
        => TypesAround(type).All(static around => around.Visibility == Visibility.Public
            || around is { Visibility: Visibility.Protected, DeclaringType: ClassSymbol { CanBeExtended: true } });

    /// <summary>
    /// Gets whether <paramref name="type"/> can have an abstract member for <paramref name="alike"/>, those of its interfaces that
    /// it leaves out, with the signature of <paramref name="main"/>: whoever sees the class sees the types in the signature, and
    /// no other member of the class has the name, unless it can be overridden.
    /// </summary>
    /// <param name="type">The abstract class.</param>
    /// <param name="main">The interface member.</param>
    /// <param name="alike">All those that it stands for.</param>
    /// <param name="overridden">The member of a base class that it overrides, or <see langword="null"/>.</param>
    private bool CanDeclareLeftOut(ClassSymbol type, ValueSymbol main, ImmutableArray<ValueSymbol> alike, out ValueSymbol? overridden)
    {
        overridden = null;
        IEnumerable<TypeSymbol> shown = main is FunctionSymbol { Parameters: var parameters } ? parameters.Select(static parameter => parameter.Type).Append(TypeOf(main)) : [TypeOf(main)];
        if (main is not FunctionSymbol && IsNameOfMethodOfAny(main.Name)
            || shown.Any(shown => WithoutArrays(shown) is NamedTypeSymbol named && FindLessVisible(named, Visibility.Public, type) is not null)
            || type.FindProperty(main.Name) is not null
            || type.Methods.Any(method => method.Name == main.Name && (main is not FunctionSymbol || AreSameMember(method, main)))
            || type.FindNestedType(main.Name) is not null
            || type.LeftOutMembers.Any(other => other.Name == main.Name && !AreSameMember(other, main) && (main is not FunctionSymbol || other is not FunctionSymbol)))
        {
            return false;
        }

        overridden = main is FunctionSymbol called
            ? InheritedMethodsOf(type, main.Name).FirstOrDefault(method => HasParametersOf(method, called, type))
            : InheritedPropertiesOf(type, main.Name).FirstOrDefault();
        if (overridden is not null ? !CanOverride(overridden) : FindMemberHiddenBy(type, main) is { Declaring.IsInterface: false })
            return false;

        // .NET does not tell a method such as 'get_X' from the getter of 'X' (rule 4.10.7), and a class has only one of a signature.
        if (MethodsOf(main).Any(method => FunctionsLike(type, method).Any(own => IsAccessor(own) != IsAccessor(method))
            || FunctionsNamed(type, method.Name).Any(own => HasRuntimeSignatureOf(own, method))
            || type.LeftOutMembers.SelectMany(MethodsOf).Any(own => own.Name == method.Name && HasRuntimeSignatureOf(own, method))))
        {
            return false;
        }

        // .NET runs an abstract member of a class before a body that only an interface of C# has, which no method can call. It
        // also takes the abstract member for another one that has such a body, in the class or in a subclass.
        return !IsRunForUnnamed(type, main, alike) && !_typesInOrder.OfType<ClassSymbol>().Any(other => other.IsOrExtends(type)
            && (alike.Any(member => member.ContainingType is MetadataTypeSymbol && HasOnlyUnnamedBody(other, member)) || IsTakenForSettled(other, main)));

        bool CanOverride(ValueSymbol inherited)
            => IsPublicInstanceMember(inherited)
                && inherited switch
                {
                    MetadataMethod { Obstacle: not null } or MetadataProperty { Obstacle: not null } => false,
                    FunctionSymbol method => FindReasonNotToOverride(method) is null,
                    ValueMemberSymbol property => CanBeOverridden(property) && (!property.HasSetter || property.SetterVisibility == Visibility.Public),
                    _ => false,
                }
                && SaysAtLeast(main, inherited);
    }

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method or accessor that <paramref name="type"/> declares, overrides
    /// <paramref name="method"/>, one of a base class, in .NET if it has no slot of its own: that is the closest one with its name
    /// and signature. An accessor never overrides a method, nor a method an accessor (rule 4.10.7).
    /// </summary>
    private bool OverridesInDotNet(ClassSymbol type, FunctionSymbol own, FunctionSymbol method)
        => own is { IsVirtual: true, HasMoreSpecificReturnType: false }
            && own.Name == method.Name
            && IsAccessor(own) == IsAccessor(method)
            && (own.Overridden is not { } overridden || own.Name == overridden.Name)
            && IsClosestLike(type, own, method);

    /// <summary>
    /// Gets whether <paramref name="method"/> is the closest virtual one with the name and signature of <paramref name="own"/> in
    /// the base classes of <paramref name="type"/>.
    /// </summary>
    private bool IsClosestLike(ClassSymbol type, FunctionSymbol own, FunctionSymbol method)
    {
        for (var current = BaseClassOf(type); current is not null; current = BaseClassOf(current))
        {
            if (current.LeftOutMembers.SelectMany(MethodsOf).Concat(FunctionsNamed(current, own.Name).Where(static other => other.IsVirtual)).FirstOrDefault(IsMatched) is { } closest)
                return closest == method;
        }

        return type.DotNetBaseClass is { } dotNet
            && dotNet.LookupLevels.Types
                .SelectMany(static level => level)
                .SelectMany(static declaring => declaring.Methods.Concat(declaring.ProtectedMethods))
                .FirstOrDefault(other => other.IsVirtual && HasRuntimeSignatureOf(other, own, dotNet) && other.Name == own.Name) == method;

        bool IsMatched(FunctionSymbol other) => other.Name == own.Name && HasRuntimeSignatureOf(other, own);
    }

    /// <summary>Gets whether <paramref name="method"/> overrides <paramref name="overridden"/> in .NET, directly or not.</summary>
    private static bool OverridesInDotNet(FunctionSymbol method, FunctionSymbol overridden)
    {
        for (var next = method.OverriddenInDotNet; next is not null; next = next.OverriddenInDotNet)
        {
            if (next == overridden)
                return true;
        }

        return false;
    }

    /// <summary>
    /// An abstract member that a class has for members of interfaces, and what the class or its base classes run for it.
    /// </summary>
    /// <param name="Member">The method or property, of the program or another assembly.</param>
    /// <param name="Slots">The methods and accessors of interfaces that it stands for.</param>
    /// <param name="Methods">The method, or those of the accessors that no public member of a class overrides yet.</param>
    private sealed record LeftOutMember(ValueSymbol Member, ImmutableHashSet<FunctionSymbol> Slots, ImmutableArray<FunctionSymbol> Methods)
    {
        /// <summary>Gets whether the class leaves out the interface members, so that nothing runs.</summary>
        public bool IsOpen { get; init; }

        /// <summary>
        /// Gets the member that runs, or <see langword="null"/> if there is none, or if it is not known because a class of
        /// another assembly has it.
        /// </summary>
        public ValueSymbol? Running { get; init; }

        /// <summary>Gets whether a class of another assembly has a member or a default that runs.</summary>
        public bool RunsInLibrary { get; init; }

        /// <summary>Gets whether a bridge of a class leads from the abstract member to what runs.</summary>
        public bool HasBridge => Running is not null || RunsInLibrary;

        /// <summary>Gets the methods that base classes declare and that the abstract member takes the place of.</summary>
        public ImmutableArray<ReplacedMethod> Replaced { get; init; } = [];

        /// <summary>Gets the abstract methods of base classes, with other signatures, that this one overrides.</summary>
        public ImmutableArray<FunctionSymbol> Earlier { get; init; } = [];

        /// <summary>
        /// Gets the methods of interfaces that .NET matches with this one although it has another signature, because of a bridge.
        /// </summary>
        public ImmutableHashSet<FunctionSymbol> Matched { get; init; } = [];

        /// <summary>
        /// Gets the methods of interfaces that .NET would match with this one, but that a class has a bridge of their own for.
        /// </summary>
        public ImmutableHashSet<FunctionSymbol> Apart { get; init; } = [];
    }
}
