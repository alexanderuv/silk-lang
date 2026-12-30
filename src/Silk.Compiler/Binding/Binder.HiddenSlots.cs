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
/// The members of interfaces of a Silk library that a class of the program has but cannot use, such as those of an
/// <c>internal</c> one. The class cannot list the interface, so what .NET runs for them is compared here with
/// what the class has for them.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Adds a bridge to every class of the program for each member of a hidden interface for which .NET would run something else
    /// than the program means, or reports the class if no bridge can call that. The other bridges must be known.
    /// </summary>
    private void DefineHiddenBridges(Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        if (HasErrors)
            return;

        Dictionary<ClassSymbol, ImmutableArray<HiddenSlot>> known = [];
        foreach (var type in _types.InOrder.OfType<ClassSymbol>().Where(static type => type.DotNetBaseClass is not null))
        {
            Stack<ClassSymbol> pending = [];
            for (var current = type; current is not null && !known.ContainsKey(current); current = current.BaseClass)
                pending.Push(current);
            foreach (var current in pending)
            {
                var inherited = current.BaseClass is { } baseClass ? known[baseClass] : HiddenSlotsOf(current);
                known.Add(current, inherited.IsEmpty ? [] : DefineHiddenBridges(current, inherited, forwarders));
            }
        }
    }

    /// <summary>
    /// Does what <see cref="DefineHiddenBridges(Dictionary{FunctionSymbol, MethodSymbol})"/> does for <paramref name="type"/>,
    /// whose base class has <paramref name="inherited"/>.
    /// </summary>
    /// <returns>What the class has.</returns>
    private ImmutableArray<HiddenSlot> DefineHiddenBridges(ClassSymbol type, ImmutableArray<HiddenSlot> inherited, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        var slots = ImmutableArray.CreateBuilder<HiddenSlot>(inherited.Length);
        List<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges = [];
        FunctionSymbol? needed = null;
        foreach (var slot in inherited)
        {
            // What the class has a method of its own for is meant. .NET does not load one with two for a member.
            if (FindOwn(type, slot.Method) is { } own)
            {
                slots.Add(slot with { Run = [own] });
                continue;
            }

            var found = FindFound(type, slot);
            // A subclass may be unable to use an interface that its base class can, such as a nested one that is 'protected'.
            if (type.CanUse(slot.Method.DeclaringType) || FindMeant(type, slot) is var meant && RunTheSame(type, meant.Running, found.Running))
            {
                slots.Add(found);
                continue;
            }

            slots.Add(meant);
            if (meant.Running is { } running && FindCalledFor(running, slot.Method) is { } called)
                bridges.Add((slot.Method, called));
            else
                needed ??= found.Running?.ContainingType == type ? found.Running : slot.Method;
        }

        type.Bridges = [.. type.Bridges, .. bridges];
        if (needed is not null)
            ReportNeedForHidden(type, needed);
        return slots.MoveToImmutable();

        FunctionSymbol? FindCalledFor(FunctionSymbol running, FunctionSymbol member)
            => !CanUseOwnerOf(type, running) ? null
                : running is MetadataMethod { ExplicitName: null, DeclaringType.IsInterface: false } ? FindCalledByBridge(type, member, running)
                : CalledIn(type, running, forwarders);
    }

    /// <summary>
    /// Gets the methods and accessors of the interfaces that <paramref name="type"/> has from its .NET base class and that not every
    /// program can use, with what runs for them there.
    /// </summary>
    private static ImmutableArray<HiddenSlot> HiddenSlotsOf(ClassSymbol type)
        =>
        [
            .. type.InterfacesOfDotNetBase.OfType<MetadataTypeSymbol>()
                .Where(inherited => inherited is { IsSilkInterface: true, IsPublicType: false })
                .SelectMany(static inherited => PublicMembersOf(inherited).SelectMany(member => MethodsOf(member).OfType<MetadataMethod>()
                    .Where(static method => method.CalledThrough.IsEmpty)
                    .Select(method => (Member: member, Method: method))))
                .Select(slot => new HiddenSlot(slot.Member, slot.Method, [.. type.DotNetBaseClass!.FindRunFor(slot.Method)])),
        ];

    /// <summary>
    /// Finds what the program means <paramref name="type"/> to run for <paramref name="slot"/>, given what the base class runs. A
    /// member that knows nothing of the interface does not implement it, unless it overrides one of the library.
    /// </summary>
    private HiddenSlot FindMeant(ClassSymbol type, HiddenSlot slot)
    {
        var inherited = WithOverrides(type, slot);
        if (!type.AllInterfaces.Contains(slot.Method.DeclaringType)
            || FindRunning(type, slot.Member) is not { } running
            || MethodsToMatch(slot.Member, running).FirstOrDefault(pair => pair.Member == slot.Method).Implementation is not { } implementation)
        {
            return inherited;
        }

        // One member implements all that .NET cannot implement apart.
        var shared = FindSharedMembers(slot.Member, type);
        var isNew = implementation switch
        {
            { ContainingType.IsInterface: true } => !type.HasDotNetInterface(implementation.ContainingType),
            { EnclosingType: null } => shared.Any(other => !type.HasDotNetInterface(other.ContainingType)),
            _ => IsExplicit(running) || shared.Any(other => IsKnownTo(type, other)) || OverridesLibrary(running),
        };
        return isNew ? slot with { Run = [implementation] } : inherited;

        // A setter that a property adds overrides nothing itself.
        static bool OverridesLibrary(ValueSymbol member)
        {
            while (OverriddenBy(member) is { } overridden)
                member = overridden;
            return IsFromLibrary(member);
        }
    }

    /// <summary>
    /// Finds the method that <paramref name="type"/> has a <c>MethodImpl</c> for <paramref name="slot"/> with: an explicit
    /// implementation of its own, or what a bridge calls.
    /// </summary>
    private static FunctionSymbol? FindOwn(ClassSymbol type, MetadataMethod slot)
    {
        var bridged = type.Bridges.Concat(type.LeftOutBridges).FirstOrDefault(bridge => bridge.Member == slot).Implementation;
        return bridged switch
        {
            null => type.ExplicitMembers.SelectMany(MethodsOf).FirstOrDefault(own => own.ExplicitlyImplemented is [var first, ..] && first == slot),
            // It can call the explicit implementation of another type by way of a method there (see 'ForwarderTo').
            MethodSymbol method => method.DeclaringType.Forwarders.FirstOrDefault(pair => pair.Method == method).Implementation ?? method,
            _ => bridged,
        };
    }

    /// <summary>
    /// Finds what .NET runs for <paramref name="slot"/> on the objects of <paramref name="type"/>, which has no
    /// <see cref="FindOwn"/>, given what it runs in the base class. As long as no class has any method for the slot, .NET takes one
    /// with its name and signature in a subclass of an abstract class.
    /// </summary>
    private HiddenSlot FindFound(ClassSymbol type, HiddenSlot slot)
    {
        if (!slot.Run.IsEmpty || !type.HasAbstractBaseClass)
            return WithOverrides(type, slot);

        return type.LeftOutMembers.SelectMany(MethodsOf).Concat(FunctionsNamed(type, slot.Method.Name))
            .FirstOrDefault(own => own is { IsVirtual: true, Visibility: Visibility.Public } && MemberSignatures.HaveSameSlot(own, slot.Method)) is { } match
                ? slot with { Run = [match] }
                : slot;
    }

    /// <summary>
    /// Gets <paramref name="slot"/> of the base class of <paramref name="type"/> with the methods that this class overrides
    /// replaced, by one that it declares or by a bridge.
    /// </summary>
    private static HiddenSlot WithOverrides(ClassSymbol type, HiddenSlot slot)
    {
        foreach (var (i, called) in slot.Run.Index())
        {
            if (type.LeftOutBridges.Concat(type.SlotBridges).FirstOrDefault(bridge => Overrides(type, bridge.Item1, called)) is ({ } member, { } implementation))
                return slot with { Run = member == implementation ? [.. slot.Run[..i], implementation] : [.. slot.Run[..(i + 1)], implementation] };
            if (type.Methods.Concat(type.Properties.Concat(type.LeftOutMembers).SelectMany(MethodsOf)).FirstOrDefault(own => Overrides(type, own, called)) is { } overriding)
                return slot with { Run = [.. slot.Run[..i], overriding] };
        }

        return slot;
    }

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method or accessor of <paramref name="type"/> or a base class, is
    /// <paramref name="other"/> or overrides it in .NET, directly or not.
    /// </summary>
    private static bool Overrides(ClassSymbol type, FunctionSymbol own, FunctionSymbol other)
        => RunTheSame(type, own, other)
            || own.OverriddenLeftOut is { } leftOut && Overrides(type, leftOut, other)
            || own is { IsReachedByBridge: false, Overridden: { } overridden } && Overrides(type, overridden, other);

    private static bool RunTheSame(ClassSymbol type, FunctionSymbol? first, FunctionSymbol? second)
        => first == second || first is MetadataMethod one && second is MetadataMethod other
            // An explicit implementation in an interface has a method apart with its body.
            && (one.DeclaringType == other.DeclaringType && one.Handle == other.Handle
                || !one.DeclaringType.IsInterface && !other.DeclaringType.IsInterface && type.DotNetBaseClass!.RunTheSame(one, other));

    /// <summary>A method or accessor of an interface that a class has but cannot use.</summary>
    /// <param name="Member">The method, or the property that has the accessor.</param>
    /// <param name="Method">The method or accessor.</param>
    /// <param name="Run">
    /// What .NET runs for it: the method that it finds, and if this is a bridge, the one that it calls, and so on. There is none
    /// if no class has any.
    /// </param>
    private sealed record HiddenSlot(ValueSymbol Member, MetadataMethod Method, ImmutableArray<FunctionSymbol> Run)
    {
        /// <summary>Gets the method that has the body, or <see langword="null"/> if it is the one of an interface.</summary>
        public FunctionSymbol? Running => Run is [.., var last] ? last : null;
    }
}
