using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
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
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The interface members that an abstract class leaves to its subclasses. In .NET the class has an abstract member
/// for each, which C# code overrides, and so does a program that cannot name the interface. For every other
/// class they are members of the interface alone, and what implements them is matched with the abstract members here.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds the <see cref="ClassSymbol.InterfacesLeftToLibrary"/> of <paramref name="type"/>.
    /// </summary>
    private ImmutableArray<NamedTypeSymbol> FindInterfacesLeftToLibrary(ClassSymbol type)
    {
        HashSet<NamedTypeSymbol> declaring = [.. _inherited.KeptWithMethodLike(type).Select(static slot => slot.DeclaringType)];
        return declaring.Count == 0 ? [] : [.. type.AllInterfaces.Where(inherited => declaring.Contains(inherited) || declaring.Overlaps(inherited.AllInterfaces))];
    }

    /// <summary>
    /// Adds the <see cref="ClassSymbol.LeftOutMembers"/> to every abstract class of the program that one of another assembly can
    /// extend, and finds what its subclasses, and those of a class of another Silk assembly, need to override these in .NET.
    /// The types of all members must be known, and so must the other bridges.
    /// </summary>
    private void DefineLeftOutMembers(Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        // Nothing is emitted for a program with an error, whose members may not fit together.
        if (HasErrors)
            return;

        Dictionary<ClassSymbol, ImmutableArray<LeftOutMember>> known = [];
        foreach (var type in _types.InOrder.OfType<ClassSymbol>())
        {
            Stack<ClassSymbol> pending = [];
            for (var current = type; current is not null && !known.ContainsKey(current); current = current.BaseClass)
                pending.Push(current);
            foreach (var current in pending)
                known.Add(current, DefineLeftOutMembers(current, current.BaseClass is { } baseClass ? known[baseClass] : FromLibrary(current), forwarders));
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
                    ImmutableHashSet<FunctionSymbol> slots = [.. _inherited.SlotsFor(member)];
                    var earlier = EarlierInLibrary(dotNet, member);
                    return new LeftOutMember(member, slots, [.. MethodsOf(member)])
                    {
                        IsOpen = dotNet.StillLeavesOut(member),
                        RunsInLibrary = !dotNet.StillLeavesOut(member),
                        Matched = slots,
                        Replaced = ReplacedInLibrary(dotNet, member),
                        Earlier = earlier,
                        Apart = [.. bridged.Where(slot => MethodsOf(member).Concat(earlier).Any(own => _inherited.IsMatched(type, own, slot)))],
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
        return [.. members.Select(member => member with { Apart = member.Apart.Union(past.Select(static bridge => bridge.Member).Where(slot => MethodsOf(member.Member).Any(own => _inherited.IsMatched(type, own, slot)))) })];
    }

    /// <summary>
    /// Finds a method of an interface that .NET matches with <paramref name="leftOut"/>, an abstract member of a base class, so that
    /// it would run what <paramref name="type"/> has for that. But the type has a default for the method, and no bridge can lead
    /// there, because the type cannot use the interface that has it.
    /// </summary>
    private MetadataMethod? FindHiddenRunWith(ClassSymbol type, ValueSymbol leftOut)
        => type.DotNetBaseClass is not { } dotNetBase ? null
            : type.AllInterfaces.SelectMany(PublicMembersOf)
                .Where(member => MemberSignatures.AreLike(member, leftOut)
                    && _inherited.FindRunning(type, member) is { ContainingType: { IsInterface: true } declaring }
                    && !type.CanUse(declaring))
                .SelectMany(MethodsOf)
                .OfType<MetadataMethod>()
                .FirstOrDefault(method => method.CalledThrough.IsEmpty
                    && !dotNetBase.HasBodyFor(method)
                    && IsLookedUpIn(leftOut.ContainingType!, method.DeclaringType)
                    && MethodsOf(leftOut).Any(own => MemberSignatures.HaveSameSlot(own, method)));

    /// <summary>
    /// Gets whether .NET looks in <paramref name="type"/>, a class, for the methods of <paramref name="interface"/>, although a
    /// base class has that too: directly below an abstract class, or if the type lists the interface.
    /// </summary>
    private static bool IsLookedUpIn(NamedTypeSymbol type, NamedTypeSymbol @interface)
        => type is MetadataTypeSymbol dotNet
            ? dotNet.SilkBaseClass is not { IsAbstract: false } || dotNet.ListedInterfaces.Contains(@interface)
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
        var methods = leftOut.Methods.RemoveAll(method => _inherited.FunctionsNamed(type, method.Name).Any(own => own.Overridden is not null && (own.Overridden == method || OverridesInDotNet(type, own, method))));
        var result = leftOut with { Methods = methods };

        // One of another assembly is a member of a class that lacks the interfaces, which overrides it like any other.
        if (methods.IsEmpty || IsLeftOut(leftOut.Member) && !_inherited.HasInterfacesOf(type, leftOut.Member))
            return result;

        ImmutableArray<ValueSymbol> alike = [.. type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => MemberSignatures.AreLike(member, leftOut.Member) && IsKnownTo(type, member))];
        ImmutableArray<ValueSymbol> represented = [.. alike.Where(member => SlotsOf(member).Any(leftOut.Slots.Contains))];
        // It runs what the member with its own type does.
        var main = represented.FirstOrDefault(member => _inherited.SaysTheSame(member, leftOut.Member)) ?? represented.FirstOrDefault();
        // An explicit implementation may not be specific enough for an interface that a subclass adds, which leaves both out again.
        var running = main is not null && _inherited.FindRunning(type, main) is { } found && !_inherited.HasMoreSpecificType(leftOut.Member, found) ? found : null;
        if (main is not null && running?.ContainingType is not ClassSymbol && _inherited.IsLeftToDotNet(type, main))
        {
            // The .NET base class implements that one, but the class can have a default for another.
            return result with { Apart = result.Apart.Union(BridgesPast(type, leftOut, result, isNew: false, alike, bridges, forwarders)) };
        }

        if (main is not null)
            result = result with { IsOpen = running is null };
        var isNew = running is not null
            && running != leftOut.Running
            && !(leftOut.RunsInLibrary && running.ContainingType is { IsInterface: true } declaring && type.HasDotNetInterface(declaring));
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
            if (member.DeclarationObstacle is not null || _inherited.IsImplementedByDotNet(type, member) || _inherited.FindRunning(type, member) is not { ContainingType: { IsInterface: true } declaring } running || !type.CanUse(declaring))
                continue;

            var isInherited = type.BaseClass is { } baseClass
                ? baseClass.IsOrImplements(member.ContainingType!) && _inherited.FindRunning(baseClass, member) == running
                : type.HasDotNetInterface(declaring);
            if (isInherited && !isNew)
                continue;

            foreach (var (method, implementation) in MethodsToMatch(member, running).Where(pair => pair.Member.CalledThrough.IsEmpty && CanUseOwnerOf(type, pair.Member)))
            {
                var isMatched = own.Matched.Contains(method)
                    || type.HasDotNetInterface(member.ContainingType)
                    || MethodsOf(leftOut.Member).Concat(leftOut.Earlier).Any(slot => MemberSignatures.HaveSameSlot(slot, method));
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
            .. type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => member.DeclarationObstacle is null
                && IsKnownTo(type, member)
                && _inherited.FindRunning(type, member) is null
                && !_inherited.IsImplementedByDotNet(type, member)
                && IsAbstractIn(type, member)),
        ];
        foreach (var member in remaining.ToList())
            LeadOverriddenFrom(member);

        while (remaining is [var first, ..])
        {
            ImmutableArray<ValueSymbol> alike = [.. remaining.Where(member => MemberSignatures.AreLike(member, first))];
            remaining.RemoveAll(alike.Contains);

            // One member implements them all, so it is the one that says the most.
            if (alike.FirstOrDefault(member => alike.All(other => _inherited.SaysAtLeast(member, other))) is not { } main)
                continue;

            // Another member stands for one that a base class implements only for its interface.
            ImmutableHashSet<FunctionSymbol> slots = [.. alike.SelectMany(SlotsOf)];
            var known = members.Find(member => member.IsOpen && MemberSignatures.AreLike(member.Member, main) && member.Slots.Overlaps(slots));
            ValueSymbol? overridden = null;
            if (known is not null && _inherited.SaysTheSame(known.Member, main))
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
                        .Where(pair => CanUseOwnerOf(type, pair.Member) && (known?.Apart.Contains(pair.Member) is true || !IsReached(pair.Member, pair.Implementation))),
                ];
                bridges.AddRange(needed);
                return needed.ConvertAll(static pair => pair.Member);
            }

            bool IsReached(FunctionSymbol method, FunctionSymbol implementation)
                => known?.Matched.Contains(method) is true
                    || MemberSignatures.HaveSameSlot(implementation, method)
                        && !IsKeptApart(method)
                        && !members.Exists(other => other != known && (other.Matched.Contains(method) || MethodsOf(other.Member).Any(slot => MemberSignatures.HaveSameSlot(slot, method))))
                    || known?.Methods.Any(slot => MemberSignatures.HaveSameSlot(slot, method)) is true;

            // A class that only inherits the abstract member would keep the implementation of the .NET base class, unless the
            // abstract member overrides that.
            bool IsKeptApart(FunctionSymbol method)
                => overridden is null && type.DotNetBaseClass?.HasBodyFor(method) is true;
        }

        // The class can leave out a member because a base class implements what that overrides with a member of .NET which does not
        // fit, but which another one hides. An abstract member would not override the hidden one, so it is for the
        // overridden interface members, too. If the hiding member fits all that is left out, it is for them instead.
        void LeadOverriddenFrom(ValueSymbol member)
        {
            if (_inherited.FindMemberLike(type, member, kept: []) is not { } hiding || hiding == _inherited.FindMemberLike(type, member))
                return;

            ImmutableArray<ValueSymbol> together = [.. FindSharedMembers(member, type).Where(remaining.Contains)];
            ImmutableArray<ValueSymbol> overridden = [.. together.SelectMany(ImplementedBy).Distinct()];
            if (together.All(other => _inherited.CanImplement(hiding, other) && _inherited.FindMethodThatNeedsGenericTypes(type, other, hiding) is null))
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
    /// Gets whether a class of another assembly can extend <paramref name="type"/>, which is <c>abstract</c>.
    /// </summary>
    private static bool CanBeExtendedOutside(ClassSymbol type)
        => type.SelfAndTypesAround.All(static around => around.Visibility == Visibility.Public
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
        IEnumerable<TypeSymbol> shown = main is FunctionSymbol { Parameters: var parameters } ? parameters.Select(static parameter => parameter.Type).Append(_inference.TypeOf(main)) : [_inference.TypeOf(main)];
        if (main is not FunctionSymbol && _core.IsNameOfMethodOfAny(main.Name)
            || shown.Any(shown => WithoutArrays(shown) is NamedTypeSymbol named && FindLessVisible(named, Visibility.Public, type) is not null)
            || type.FindProperty(main.Name) is not null
            || type.Methods.Any(method => method.Name == main.Name && (main is not FunctionSymbol || MemberSignatures.AreSameMember(method, main)))
            || type.FindNestedType(main.Name) is not null
            || type.LeftOutMembers.Any(other => other.Name == main.Name && !MemberSignatures.AreSameMember(other, main) && (main is not FunctionSymbol || other is not FunctionSymbol)))
        {
            return false;
        }

        overridden = main is FunctionSymbol called
            ? _inherited.InheritedMethodsOf(type, main.Name).FirstOrDefault(method => MemberSignatures.AreSame(method, called, LookupLevels.Of(type)))
            : _members.InheritedPropertiesOf(type, main.Name).FirstOrDefault();
        if (overridden is not null ? !CanOverride(overridden) : _inherited.FindMemberHiddenBy(type, main) is { Declaring.IsInterface: false })
            return false;

        // .NET does not tell a method such as 'get_X' from the getter of 'X', and a class has only one of a signature.
        if (MethodsOf(main).Any(method => _inherited.FunctionsLike(type, method).Any(own => own.IsSpecialName != method.IsSpecialName)
            || _inherited.FunctionsNamed(type, method.Name).Any(own => MemberSignatures.HaveSameSlot(own, method))
            || type.LeftOutMembers.SelectMany(MethodsOf).Any(own => MemberSignatures.HaveSameSlot(own, method))))
        {
            return false;
        }

        // .NET runs an abstract member of a class before a body that only an interface of C# has, which no method can call. It
        // also takes the abstract member for another one that has such a body, in the class or in a subclass.
        return !IsRunForUnnamed(type, main, alike) && !_types.InOrder.OfType<ClassSymbol>().Any(other => other.IsOrExtends(type)
            && (alike.Any(member => member.ContainingType is MetadataTypeSymbol && _inherited.HasOnlyUnnamedBody(other, member)) || _inherited.IsTakenForSettled(other, main)));

        bool CanOverride(ValueSymbol inherited)
            => IsPublicInstanceMember(inherited)
                && inherited.Obstacle is null
                && FindReasonNotToOverride(inherited) is null
                && inherited is not ValueMemberSymbol { HasSetter: true, SetterVisibility: not Visibility.Public }
                && _inherited.SaysAtLeast(main, inherited);
    }

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method or accessor that <paramref name="type"/> declares, overrides
    /// <paramref name="method"/>, one of a base class, in .NET if it has no slot of its own: that is the closest one with its name
    /// and signature. An accessor never overrides a method, nor a method an accessor.
    /// </summary>
    private bool OverridesInDotNet(ClassSymbol type, FunctionSymbol own, FunctionSymbol method)
        => own is { IsVirtual: true, HasMoreSpecificReturnType: false }
            && own.Name == method.Name
            && own.IsSpecialName == method.IsSpecialName
            && (own.Overridden is not { } overridden || own.Name == overridden.Name)
            && IsClosestLike(type, own, method);

    /// <summary>
    /// Gets whether <paramref name="method"/> is the closest virtual one with the name and signature of <paramref name="own"/> in
    /// the base classes of <paramref name="type"/>.
    /// </summary>
    private bool IsClosestLike(ClassSymbol type, FunctionSymbol own, FunctionSymbol method)
    {
        for (var current = type.BaseClass; current is not null; current = current.BaseClass)
        {
            if (current.LeftOutMembers.SelectMany(MethodsOf).Concat(_inherited.FunctionsNamed(current, own.Name).Where(static other => other.IsVirtual)).FirstOrDefault(IsMatched) is { } closest)
                return closest == method;
        }

        return type.DotNetBaseClass is { } dotNet
            && dotNet.LookupLevels.Types
                .SelectMany(static level => level)
                .SelectMany(static declaring => declaring.Methods.Concat(declaring.ProtectedMethods))
                .FirstOrDefault(other => other.IsVirtual && MemberSignatures.HaveSameSlot(other, own, dotNet.LookupLevels)) == method;

        bool IsMatched(FunctionSymbol other) => MemberSignatures.HaveSameSlot(other, own);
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
