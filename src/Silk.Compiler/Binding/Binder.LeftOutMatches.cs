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
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members of interfaces for which .NET would run the abstract member that a class has for another one which it leaves out.
/// The two have the same .NET name and signature, but only one is an accessor, or only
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
        for (var current = type.BaseClass; current is not null; current = current.BaseClass)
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
            => type.BaseClass is { } baseClass
                ? (baseClass.IsOrImplements(slot.ContainingType!) || type.HasDotNetInterface(slot.ContainingType)) && FindDefault(baseClass, slot) == @default
                : type.HasDotNetInterface(@default.Declaring) && type.DotNetBaseClass!.HasBodyFor(slot);
    }

    /// <summary>
    /// Gets whether .NET would run an abstract member of <paramref name="type"/> with the signature of <paramref name="main"/>
    /// where no bridge can call what should run: the body of an interface member, in the class or a subclass of the program, or
    /// an implementation in the .NET base class. One that says something else about null does not run for <paramref name="alike"/>,
    /// the members that the abstract one stands for.
    /// </summary>
    private bool IsRunForUnnamed(ClassSymbol type, ValueSymbol main, ImmutableArray<ValueSymbol> alike)
        => _types.InOrder.OfType<ClassSymbol>().Any(other => other.IsOrExtends(type)
                && DefaultsWhere(other, slot => MethodsOf(main).Any(own => IsMatched(other, own, slot))).Any(static found => found.Default.Body is null))
            || type.ReimplementedInterfaces.OfType<MetadataTypeSymbol>()
                .SelectMany(static @interface => @interface.InterfaceSlots)
                .Any(slot => MethodsOf(main).Any(own => IsMatched(type, own, slot))
                    && IsImplementedByDotNet(type, slot)
                    && !alike.Any(member => MethodsOf(member)
                        .Any(method => method.CalledThrough.Contains(slot) && DiffersInNull(type, slot, member.ContainingType!, method.IsNeverNull))));

    /// <summary>
    /// Finds the methods and accessors of interfaces that <paramref name="isIncluded"/> is true for and that run a default in the
    /// objects of <paramref name="type"/>.
    /// </summary>
    private IEnumerable<(FunctionSymbol Slot, InterfaceDefault Default)> DefaultsWhere(ClassSymbol type, Func<FunctionSymbol, bool> isIncluded)
        => type.InterfacesOfDotNetBase.Union(type.AllInterfaces)
            .SelectMany(static inherited => inherited is MetadataTypeSymbol dotNet ? dotNet.InterfaceSlots : PublicMembersOf(inherited).SelectMany(MethodsOf).Where(static slot => slot.CalledThrough.IsEmpty))
            .Where(isIncluded)
            .Select(slot => (slot, Default: FindDefault(type, slot)))
            .Where(static found => found.Default is not null)
            .Select(static found => (found.slot, found.Default!));

    /// <summary>
    /// Gets whether .NET matches <paramref name="slot"/>, a method or accessor of an interface, with <paramref name="own"/>, one of
    /// <paramref name="type"/>, by their names and signatures.
    /// </summary>
    private bool IsMatched(ClassSymbol type, FunctionSymbol own, FunctionSymbol slot) => MemberSignatures.HaveSameSlot(own, slot, type.DotNetBaseClass?.LookupLevels);

    /// <summary>
    /// Gets what <see cref="IsMatched"/> does, if only one of the two is an accessor.
    /// </summary>
    private bool IsMatchedOfOtherKind(ClassSymbol type, FunctionSymbol own, FunctionSymbol slot) => own.IsSpecialName != slot.IsSpecialName && IsMatched(type, own, slot);

    /// <summary>
    /// Finds the default that runs for <paramref name="slot"/>, a method or accessor of an interface, in the objects of
    /// <paramref name="type"/>, or returns <see langword="null"/> if a class implements it or nothing does.
    /// </summary>
    private InterfaceDefault? FindDefault(ClassSymbol type, FunctionSymbol slot)
    {
        var declaring = slot.ContainingType!;
        var dotNet = slot as MetadataMethod;
        var member = dotNet is not null ? FindNamedMember(dotNet.DeclaringType, dotNet) : slot.AccessedMember;
        if (dotNet is not null && IsImplementedByDotNet(type, dotNet)
            || member is not null && type.AllInterfaces.Contains(declaring)
                && (FindImplementation(type, member) is not null || FindExplicitImplementation(type, member) is { ContainingType.IsInterface: false }))
        {
            return null;
        }

        // No program can name the body that an interface of C# gives to the member of another.
        if (dotNet is not null && OverridesInInterfacesOf(type, dotNet).Find(static other => !other.IsAbstract).Interface is { IsFromSilk: false } settling)
            return new InterfaceDefault(settling, Body: null);
        if (member is null)
            return slot.IsAbstract ? null : new InterfaceDefault(declaring, Body: null);

        ImmutableArray<NamedTypeSymbol> interfaces = [.. type.InterfacesOfDotNetBase.Union(type.AllInterfaces)];
        var running = type.AllInterfaces.Contains(declaring) ? FindDefaultAmong(interfaces, member) : FindDefaultApart(interfaces, member);
        if (running is null
            || MethodsToMatch(member, running).FirstOrDefault(pair => pair.Member == slot).Implementation is not { } body)
            return null;

        return new InterfaceDefault(running.ContainingType!, declaring.CanBeNamed && running.ContainingType!.CanBeNamed ? body : null);
    }

    /// <summary>The body in an interface that runs for a method or accessor of an interface.</summary>
    /// <param name="Declaring">The interface that has the body.</param>
    /// <param name="Body">What a bridge calls to run it, or <see langword="null"/> if no program can name that.</param>
    private sealed record InterfaceDefault(NamedTypeSymbol Declaring, FunctionSymbol? Body);
}
