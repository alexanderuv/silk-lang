using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The bridges: methods that a class or struct has only so that .NET runs the right member for one of an interface.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Adds a bridge to each class and struct for every member of an interface for which .NET might run another member than the one
    /// that is meant. The type of every member must be known.
    /// </summary>
    private void DefineBridges()
    {
        Dictionary<FunctionSymbol, MethodSymbol> forwarders = [];
        foreach (var type in _types.InOrder.OfType<InterfaceSymbol>())
        {
            var accessors = type.AllProperties.SelectMany(static property => new[] { property.Getter, property.Setter }).OfType<AccessorSymbol>();
            type.Bridges =
            [
                .. type.Methods.Concat(type.ExplicitMethods).Concat<FunctionSymbol>(accessors)
                    .SelectMany(static own => own.CalledThrough.Concat(own.ExplicitlyImplemented.Skip(1)).Select(overridden => (overridden, own))),
            ];
        }

        // Another assembly may need one, and finds the explicit implementations of an interface by them.
        foreach (var type in _types.InOrder.Where(static type => type is InterfaceSymbol or ClassSymbol { CanBeExtended: true }))
        {
            foreach (var own in type.ExplicitMembers.SelectMany(static other => other.Methods).Where(static own => !own.ExplicitlyImplemented.IsEmpty))
                _ = ForwarderTo(own, forwarders);
        }

        // What a member with an error is meant for may not be known.
        var hasErrors = HasErrors;
        foreach (var type in _types.InOrder.Where(static type => type is not InterfaceSymbol))
        {
            if (type is ClassSymbol @class)
                @class.InterfacesLeftToLibrary = FindInterfacesLeftToLibrary(@class);
            if (hasErrors)
                continue;

            // Below an abstract class, .NET looks again for every member that no class implements.
            var interfaces = type is ClassSymbol { HasAbstractBaseClass: true } ? type.AllInterfaces.Union(type.InterfacesOfDotNetBase) : type.ReimplementedInterfaces;
            ImmutableArray<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges =
            [
                .. interfaces.SelectMany(static inherited => inherited.PublicMembers)
                    .Where(type.Knows)
                    .SelectMany(member => BridgesFor(type, member, forwarders))
                    .DistinctBy(static bridge => bridge.Member),
            ];
            // No other assembly can call a method of an interface that it cannot use, but .NET lets it implement one.
            type.Bridges = [.. bridges.Where(bridge => type.CanUseOwnerOf(bridge.Implementation))];
            if (bridges.Except(type.Bridges).Select(static bridge => bridge.Member).FirstOrDefault(member => type.CanUseOwnerOf(member)) is { } needed)
                ReportNeedForHidden(type, needed);
        }

        DefineHiddenBridges(forwarders);
    }

    /// <summary>Finds the methods of <paramref name="member"/>, one of an interface, for which .NET might run something else than Silk means.</summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesFor(
        DeclaredTypeSymbol type, MemberSymbol member, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        var found = _running.Find(type, member);
        if (found is RunningMember.FromDotNet || found.Symbol is not { } running)
            yield break;

        // An abstract class leaves out what does not fit, also for another of its interfaces.
        if (type is ClassSymbol { IsAbstract: true }
            && !FindSharedMembers(member, type).All(shared => _comparison.Fits(running, shared, MisfitsOfBridge(running)) || _inherited.CanImplement(running, shared)))
        {
            yield break;
        }

        foreach (var bridge in BridgesTo(type, member, running, forwarders))
            yield return bridge;

        // An abstract member can override what differs in null, so a member that nothing overrides keeps its bridge.
        static Misfits MisfitsOfBridge(MemberSymbol running)
            => running.IsExplicit ? Misfits.Visibility | Misfits.Null | Misfits.SetterNull
                : running.ReasonNotToOverride is null ? Misfits.Visibility
                : Misfits.Visibility | Misfits.Null;
    }

    private void ReportNeedForHidden(DeclaredTypeSymbol type, FunctionSymbol needed)
        => ReportUnsupported(type.Declaration.Name.Span, $"Having '{(needed.IsSpecialName ? needed.Name[4..] : needed.Name)}' in '{type.Name}' beside the one of an interface that it cannot use");

    /// <summary>Finds the bridges that <paramref name="type"/> needs to run <paramref name="running"/> for <paramref name="member"/>.</summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesTo(
        DeclaredTypeSymbol type, MemberSymbol member, MemberSymbol running, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        foreach (var (slot, implementation) in MethodsToMatch(member, running).Where(static pair => pair.Member.CalledThrough.IsEmpty))
        {
            if (IsTakenByDotNet(type, member, slot, implementation))
                continue;

            var called = _inherited.FindCalledByBridge(type, slot, implementation) ?? throw new UnreachableException($"A bridge can call '{implementation.Name}'.");
            yield return (slot, CalledIn(type, called, forwarders));
        }
    }

    /// <summary>
    /// Gets whether .NET certainly takes <paramref name="implementation"/> for <paramref name="slot"/> in <paramref name="type"/>.
    /// If in doubt, it doesn't, because a needless bridge only does harm where it can't call a default of an <c>internal</c> interface.
    /// </summary>
    private bool IsTakenByDotNet(DeclaredTypeSymbol type, MemberSymbol member, FunctionSymbol slot, FunctionSymbol implementation)
    {
        if (implementation.ExplicitlyImplemented is [var first, ..] && implementation.EnclosingType == type)
            return first == slot;

        var closest = _inherited.FunctionsLike(type, slot).FirstOrDefault(static own => own.IsVirtual);
        if (implementation.ContainingType is { IsInterface: true } @interface)
        {
            if (!IsBodyOf(slot))
                return false;
            if (!type.HasDotNetInterface(@interface))
                return closest is null && !IsRunByClass(type.BaseClass);

            // What a base class from a library runs stays, unless the type lists the interface again.
            var library = type.ReimplementedInterfaces.Contains(slot.ContainingType) ? null : ((ClassSymbol)type).DotNetBaseClass;
            return closest is null
                // .NET prefers the bridge of a class to its public method, also for a subclass that lists the interface again.
                || (closest.ContainingType as MetadataTypeSymbol)?.FindBodyOf(slot) is not null
                || library is not null && (closest.IsFromLibrary || library.HasBodyFor(slot));
        }

        if (!implementation.ExplicitlyImplemented.IsEmpty)
            return implementation.ExplicitlyImplemented.Contains(slot) && closest is null;

        return implementation == closest
            && implementation.ReturnType.DotNetType == slot.ReturnType.DotNetType
            // .NET looks in the base classes only if none of them has the interface.
            && (implementation.ContainingType == type
                || IsRunIn(type.BaseClass as ClassSymbol)
                || !type.InterfacesOfBaseClass.Contains(slot.ContainingType) && !type.HasDotNetInterface(slot.ContainingType));

        bool IsBodyOf(FunctionSymbol slot)
            => implementation == slot || implementation.ExplicitlyImplemented.Contains(slot) || implementation.CalledThrough.Contains(slot);

        bool IsRunIn(DeclaredTypeSymbol? baseClass)
            => baseClass?.IsOrImplements(slot.ContainingType!) is true
                && _running.Find(baseClass, member).Symbol is { } same
                && MethodsToMatch(member, same).Any(pair => pair.Implementation == implementation);

        bool IsRunByClass(NamedTypeSymbol? baseClass) => baseClass switch
        {
            DeclaredTypeSymbol declared => declared.IsOrImplements(slot.ContainingType!) && _running.Find(declared, member).Symbol is { ContainingType.IsInterface: false },
            MetadataTypeSymbol library => library.Implements(slot),
            _ => false,
        };
    }

    /// <summary>
    /// Finds the <see cref="ClassSymbol.InterfacesLeftToLibrary"/> of <paramref name="type"/>.
    /// </summary>
    private ImmutableArray<NamedTypeSymbol> FindInterfacesLeftToLibrary(ClassSymbol type)
    {
        HashSet<NamedTypeSymbol> declaring = [.. _inherited.KeptWithMethodLike(type).Select(static slot => slot.DeclaringType)];
        return declaring.Count == 0 ? [] : [.. type.AllInterfaces.Where(inherited => declaring.Contains(inherited) || declaring.Overlaps(inherited.AllInterfaces))];
    }

    /// <summary>
    /// Gets the method that a bridge in <paramref name="type"/> calls to run <paramref name="implementation"/>.
    /// </summary>
    private static FunctionSymbol CalledIn(DeclaredTypeSymbol type, FunctionSymbol implementation, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
        => implementation.EnclosingType == type || implementation.ExplicitlyImplemented.IsEmpty ? implementation : ForwarderTo(implementation, forwarders);

    /// <summary>
    /// Gets the method that other types call to run <paramref name="implementation"/>, a method or accessor that implements one
    /// of an interface explicitly, and adds it to the type and to <paramref name="forwarders"/> if there is none yet.
    /// </summary>
    private static FunctionSymbol ForwarderTo(FunctionSymbol implementation, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        if (implementation is MetadataMethod { Body: { } body })
            return body;

        if (!forwarders.TryGetValue(implementation, out var forwarder))
        {
            forwarder = MethodSymbol.CreateForwarder(implementation);
            forwarders.Add(implementation, forwarder);
            implementation.EnclosingType!.Forwarders = implementation.EnclosingType.Forwarders.Add((forwarder, implementation));
        }

        return forwarder;
    }
}
