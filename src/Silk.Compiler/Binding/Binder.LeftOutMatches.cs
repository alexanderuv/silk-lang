using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members of interfaces for which .NET would run the abstract member that a class has for another one which it leaves out
/// (runtime semantics 10.13). The two have the same .NET name and signature, but only one is an accessor (rule 4.10.7), or only
/// one has a default or an explicit implementation.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds the bridges with which <paramref name="type"/> keeps what runs for the members of its interfaces, where .NET would
    /// run one of the <see cref="ClassSymbol.LeftOutMembers"/> of the class or a base class.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesPastLeftOut(ClassSymbol type, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        FunctionSymbol[] own = [.. type.LeftOutMembers.SelectMany(MethodsOf)];
        List<FunctionSymbol> inherited = [.. type.DotNetBaseClass?.LeftOutMethods ?? []];
        for (var current = BaseClassOf(type); current is not null; current = BaseClassOf(current))
            inherited.AddRange(current.LeftOutMembers.SelectMany(MethodsOf));

        foreach (var (slot, @default) in DefaultsWhere(type, IsTakenByOwn))
        {
            if (@default.Body is { } body)
                yield return (slot, CalledIn(type, body, forwarders));
        }

        // For the same kind, what overrides the inherited member has them (see 'BridgesPast').
        foreach (var (slot, @default) in DefaultsWhere(type, slot => !IsTakenByOwn(slot) && inherited.Exists(leftOut => IsMatchedOfOtherKind(type, leftOut, slot))))
        {
            if (@default.Body is { } body && !HasBridgeInBase(slot, @default))
                yield return (slot, CalledIn(type, body, forwarders));
        }

        // .NET keeps an implementation of a base class, unless a class that lists the interface has another method like it itself.
        foreach (var member in own.Length == 0 ? [] : type.ReimplementedInterfaces.SelectMany(PublicMembersOf))
        {
            if (FindExplicitImplementation(type, member) is not { ContainingType: ClassSymbol declaring } implementation || declaring == type)
                continue;

            foreach (var (slot, running) in MethodsToMatch(member, implementation).Where(static pair => pair.Member.CalledThrough.IsEmpty))
            {
                if (IsTakenByOwn(slot))
                    yield return (slot, CalledIn(type, running, forwarders));
            }
        }

        bool IsTakenByOwn(FunctionSymbol slot) => Array.Exists(own, leftOut => IsMatched(type, leftOut, slot));

        // A class in C# has no bridge.
        bool HasBridgeInBase(FunctionSymbol slot, InterfaceDefault @default)
            => BaseClassOf(type) is { } baseClass
                ? (baseClass.IsOrImplements(slot.ContainingType!) || HasDotNetInterface(type, slot.ContainingType)) && FindDefault(baseClass, slot) == @default
                : HasDotNetInterface(type, @default.Declaring) && type.DotNetBaseClass!.HasBodyFor((MetadataMethod)slot);
    }

    /// <summary>
    /// Reports the members of interfaces whose body no bridge can call, if .NET would run a member instead that the .NET base
    /// class of <paramref name="type"/> has for one which it leaves out: those of the other kind (rule 4.10.7), and those that
    /// no program can name. Those of the base class have been reported there, and see <see cref="FindMissingLikeLeftOut"/> for
    /// the rest.
    /// </summary>
    private void CheckDefaultsLikeLeftOut(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase } @class)
            return;

        FunctionSymbol[] leftOut = [.. dotNetBase.LeftOutMethods];
        if (leftOut.Length == 0)
            return;

        HashSet<FunctionSymbol> known = [.. BaseClassOf(type) is { } baseClass ? WithoutBridge(baseClass) : []];
        HashSet<(NamedTypeSymbol Interface, string Name)> reported = [];
        foreach (var slot in WithoutBridge(@class).Where(slot => !known.Contains(slot)))
        {
            var @interface = slot.DeclaringType;
            var member = FindNamedMember(@interface, slot);
            var described = @interface.DescribeMemberOf(slot);
            // .NET takes a member of the class itself first. One of the other kind has been reported.
            if ((member is not null ? IsInConflict(type, member) || FindMatchOfOtherKind(type, member) is not null : FunctionsLike(type, slot).Any(static own => own.IsVirtual))
                || !reported.Add((@interface, described.Name)))
            {
                continue;
            }

            if (member is not null)
                ReportOtherKind(type, slot, FindOverrideOf(Array.Find(leftOut, own => IsMatchedOfOtherKind(@class, own, slot))!), member);
            else
                ReportUndeclarableMember(type, @interface, described.Name, described.Obstacle ?? "it is not accessible", SpanOfListed(type, @interface));
        }

        // What overrides the abstract method runs, and is what the program can see. An explicit implementation is no override of it.
        FunctionSymbol FindOverrideOf(FunctionSymbol abstractMethod)
        {
            var leftOutMember = MemberWith(abstractMethod);
            var overriding = leftOutMember is FunctionSymbol method
                ? type.Methods.Where(own => own.Name == method.Name)
                    .Concat(InheritedMethodsOf(type, method.Name))
                    .FirstOrDefault(own => !IsLeftOut(own) && HasParametersOf(own, method, type))
                : (ValueSymbol?)type.FindProperty(leftOutMember.Name) ?? PropertiesToInheritOf(type, leftOutMember.Name).FirstOrDefault();
            return overriding is null ? abstractMethod
                : MethodsToMatch(leftOutMember, overriding).FirstOrDefault(pair => pair.Member == abstractMethod).Implementation ?? abstractMethod;
        }

        IEnumerable<MetadataMethod> WithoutBridge(ClassSymbol current)
            => DefaultsWhere(current, slot => Array.Exists(leftOut, own => IsMatched(current, own, slot)
                    && (IsAccessor(own) != IsAccessor(slot) || slot is MetadataMethod method && FindNamedMember(method.DeclaringType, method) is null)))
                .Where(other => other.Default.Body is null && !HasDotNetInterface(current, other.Default.Declaring))
                .Select(static other => (MetadataMethod)other.Slot);
    }

    /// <summary>
    /// Finds the members of interfaces that <paramref name="type"/>, a class that can be created, must implement itself although
    /// an interface of C# gives them a body: .NET would run a member of the same kind instead that the .NET base class has for one
    /// which it leaves out, and no bridge can call the body. A base class that can be created has been checked itself.
    /// </summary>
    private IEnumerable<ValueSymbol> FindMissingLikeLeftOut(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { LeftOutMembers.IsEmpty: false } dotNetBase } @class)
            return [];

        var checkedBase = CheckedBaseClassOf(type);
        return type.AllInterfaces.SelectMany(PublicMembersOf)
            .Where(member => dotNetBase.LeftOutMembers.Any(leftOut => leftOut is FunctionSymbol == member is FunctionSymbol && StandsInDotNetFor(leftOut, member))
                // One that no class can implement is reported itself.
                && DeclarationObstacleOf(member) is null
                && !IsInConflict(type, member)
                && HasUnnamedBody(@class, member)
                && !(checkedBase is not null && HasUnnamedBody(checkedBase, member)));

        // A library has a bridge to a default in one of its interfaces, also if the program cannot use that. The bridge can be for
        // the abstract member. An abstract class need not have one for a body in an interface of C#.
        bool HasUnnamedBody(ClassSymbol current, ValueSymbol member)
            => MethodsOf(member).Any(slot => FindDefault(current, slot) is { Body: null } body
                && !(HasDotNetInterface(current, body.Declaring)
                    && (body.Declaring is MetadataTypeSymbol { IsSilkInterface: true } || dotNetBase.HasBodyFor((MetadataMethod)slot))));
    }

    /// <summary>
    /// Gets whether .NET would run an abstract member of <paramref name="type"/> with the signature of <paramref name="main"/>
    /// where no bridge can call what should run: the body of an interface member, in the class or a subclass of the program, or
    /// an implementation in the .NET base class. One that says something else about null does not run for <paramref name="alike"/>,
    /// the members that the abstract one stands for.
    /// </summary>
    private bool IsRunForUnnamed(ClassSymbol type, ValueSymbol main, ImmutableArray<ValueSymbol> alike)
        => _typesInOrder.OfType<ClassSymbol>().Any(other => other.IsOrExtends(type)
                && DefaultsWhere(other, slot => MethodsOf(main).Any(own => IsMatched(other, own, slot))).Any(static found => found.Default.Body is null))
            || type.ReimplementedInterfaces.OfType<MetadataTypeSymbol>()
                .SelectMany(SlotsOf)
                .Any(slot => MethodsOf(main).Any(own => IsMatched(type, own, slot))
                    && IsImplementedByDotNet(type, slot)
                    && !alike.Any(member => MethodsOf(member)
                        .Any(method => method.CalledThrough.Contains(slot) && DiffersInNull(type, slot, member.ContainingType!, IsNeverNull(method)))));

    /// <summary>
    /// Finds the methods and accessors of interfaces that <paramref name="isIncluded"/> is true for and that run a default in the
    /// objects of <paramref name="type"/>.
    /// </summary>
    private IEnumerable<(FunctionSymbol Slot, InterfaceDefault Default)> DefaultsWhere(ClassSymbol type, Func<FunctionSymbol, bool> isIncluded)
        => InterfacesOfDotNetBase(type).Union(type.AllInterfaces)
            .SelectMany(static inherited => inherited is MetadataTypeSymbol dotNet ? SlotsOf(dotNet) : PublicMembersOf(inherited).SelectMany(MethodsOf).Where(static slot => slot.CalledThrough.IsEmpty))
            .Where(isIncluded)
            .Select(slot => (slot, Default: FindDefault(type, slot)))
            .Where(static found => found.Default is not null)
            .Select(static found => (found.slot, found.Default!));

    /// <summary>
    /// Gets whether .NET matches <paramref name="slot"/>, a method or accessor of an interface, with <paramref name="own"/>, one of
    /// <paramref name="type"/>, by their names and signatures.
    /// </summary>
    private bool IsMatched(ClassSymbol type, FunctionSymbol own, FunctionSymbol slot) => own.Name == slot.Name && HasRuntimeSignatureOf(own, slot, type.DotNetBaseClass);

    /// <summary>
    /// Gets what <see cref="IsMatched"/> does, if only one of the two is an accessor.
    /// </summary>
    private bool IsMatchedOfOtherKind(ClassSymbol type, FunctionSymbol own, FunctionSymbol slot) => IsAccessor(own) != IsAccessor(slot) && IsMatched(type, own, slot);

    /// <summary>
    /// Finds the default that runs for <paramref name="slot"/>, a method or accessor of an interface, in the objects of
    /// <paramref name="type"/>, or returns <see langword="null"/> if a class implements it or nothing does.
    /// </summary>
    private InterfaceDefault? FindDefault(ClassSymbol type, FunctionSymbol slot)
    {
        var declaring = slot.ContainingType!;
        var dotNet = slot as MetadataMethod;
        var member = dotNet is not null ? FindNamedMember(dotNet.DeclaringType, dotNet) : MemberWith(slot);
        if (dotNet is not null && IsImplementedByDotNet(type, dotNet)
            || member is not null && type.AllInterfaces.Contains(declaring)
                && (FindImplementation(type, member) is not null || FindExplicitImplementation(type, member) is { ContainingType.IsInterface: false }))
        {
            return null;
        }

        // No program can name the body that an interface of C# gives to the member of another.
        if (dotNet is not null && OverridesInInterfacesOf(type, dotNet).Find(static other => !other.IsAbstract).Interface is MetadataTypeSymbol { IsSilkInterface: false } settling)
            return new InterfaceDefault(settling, Body: null);
        if (member is null)
            return slot.IsAbstract ? null : new InterfaceDefault(declaring, Body: null);

        ImmutableArray<NamedTypeSymbol> interfaces = [.. InterfacesOfDotNetBase(type).Union(type.AllInterfaces)];
        var running = type.AllInterfaces.Contains(declaring) ? FindDefaultAmong(interfaces, member) : FindDefaultApart(interfaces, member);
        if (running is null
            || MethodsToMatch(member, running).FirstOrDefault(pair => pair.Member == slot).Implementation is not { } body)
            return null;

        return new InterfaceDefault(running.ContainingType!, IsHidden(declaring) || IsHidden(running.ContainingType!) ? null : body);

        static bool IsHidden(NamedTypeSymbol type) => type is MetadataTypeSymbol { IsVisibleToSubclasses: false };
    }

    /// <summary>The body in an interface that runs for a method or accessor of an interface.</summary>
    /// <param name="Declaring">The interface that has the body.</param>
    /// <param name="Body">What a bridge calls to run it, or <see langword="null"/> if no program can name that.</param>
    private sealed record InterfaceDefault(NamedTypeSymbol Declaring, FunctionSymbol? Body);
}
