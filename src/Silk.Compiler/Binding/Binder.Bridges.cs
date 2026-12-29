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
/// The methods that a class or struct needs for .NET to run the member that implements one of an interface in Silk, because .NET would
/// match none or another one with it.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds the interface members that .NET would not match with the members of each class or struct that implement them,
    /// once the type of every member is known: .NET finds only a virtual method with exactly the same signature, in the
    /// closest class that has one, and none in a base class for an interface that the .NET base class has too.
    /// In an interface, it has a method apart for everything that is overridden. Others keep .NET from
    /// matching a member that implements nothing (see <see cref="BridgesToDefaultsOfDotNetBase"/> and
    /// <see cref="BridgesPastMethodsLikeDefaults"/>).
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
            foreach (var own in type.ExplicitMembers.SelectMany(MethodsOf).Where(static own => !own.ExplicitlyImplemented.IsEmpty))
                _ = ForwarderTo(own, forwarders);
        }

        // What a member with an error is meant for may not be known.
        var hasErrors = HasErrors;
        foreach (var type in _types.InOrder.Where(static type => type is not InterfaceSymbol))
        {
            if (type is ClassSymbol @class)
                @class.InterfacesLeftToLibrary = FindInterfacesLeftToLibrary(@class);
            ImmutableArray<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges =
            [
                .. type.ReimplementedInterfaces
                    .Union(InterfacesMatchedAgain(type))
                    .SelectMany(PublicMembersOf)
                    // An abstract class leaves out what another of its interfaces overrides with a type that is too specific.
                    .Where(member => type is not ClassSymbol { IsAbstract: true }
                        || (FindExplicitImplementation(type, member) ?? FindImplementation(type, member)) is not { } running
                        || FindSharedMembers(member, type).All(shared => Fits(running, shared, MisfitsOfBridge(running)) || CanImplement(running, shared)))
                    .SelectMany(member => FindExplicitImplementation(type, member) is { } known
                        // An abstract class can leave a member to its subclasses because the implementation does not fit.
                        ? Fits(known, member, MisfitsOfBridge(known)) ? BridgesToExplicit(type, member, known, forwarders) : []
                        : !IsLeftToDotNet(type, member) && FindImplementation(type, member) is { } implementation ? BridgesTo(type, member, implementation)
                        : BridgesToKept(type, member)),
                .. BridgesToDefaultsOfDotNetBase(type),
            ];
            // An explicit implementation in an interface has its bridge already.
            bridges = [.. bridges, .. BridgesPastMethodsLikeDefaults(type, forwarders).ExceptBy(bridges.Select(static bridge => bridge.Member), static bridge => bridge.Member)];
            // No other assembly can call a method of an interface that it cannot use, but .NET lets it implement one.
            type.Bridges = [.. bridges.Where(bridge => CanUseOwnerOf(type, bridge.Implementation))];
            if (!hasErrors && bridges.Except(type.Bridges).Select(static bridge => bridge.Member).FirstOrDefault(member => CanUseOwnerOf(type, member)) is { } needed)
                ReportNeedForHidden(type, needed);
        }

        DefineLeftOutMembers(forwarders);
        DefineHiddenBridges(forwarders);

        // What may be null keeps its bridge for the subclasses in C#, unless the abstract member can override it. An explicit
        // implementation has been compared with what it is written for, and runs for the others whatever they say about null.
        Misfits MisfitsOfBridge(ValueSymbol running)
            => IsExplicit(running) ? Misfits.Visibility | Misfits.Null | Misfits.SetterNull
                : IsOverridable(running) ? Misfits.Visibility
                : Misfits.Visibility | Misfits.Null;

        bool IsOverridable(ValueSymbol running)
            => FindReasonNotToOverride(running) is null;
    }

    private void ReportNeedForHidden(DeclaredTypeSymbol type, FunctionSymbol needed)
        => ReportUnsupported(type.Declaration.Name.Span, $"Having '{(needed.IsSpecialName ? needed.Name[4..] : needed.Name)}' in '{type.Name}' beside the one of an interface that it cannot use");

    /// <summary>
    /// Finds what .NET would not match with <paramref name="implementation"/>, the public member of the class or struct
    /// <paramref name="type"/> that implements <paramref name="member"/>, one of an interface. Where a base class runs an
    /// implementation for that interface only, .NET would keep that one unless the type declares the public member itself.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesTo(DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol implementation)
        => MethodsToMatch(member, implementation)
            .Where(pair => NeedsBridge(type, pair.Member, pair.Implementation)
                || pair.Member.CalledThrough.IsEmpty
                && implementation.ContainingType != type
                && type.BaseClass is { } baseClass
                && baseClass.IsOrImplements(member.ContainingType!)
                && IsOnlyInInterface(baseClass, member))
            .Select(pair => (pair.Member, FindCalledByBridge(type, pair.Member, pair.Implementation)
                ?? throw new UnreachableException($"A bridge can call '{pair.Implementation.Name}'.")));

    /// <summary>
    /// Finds what .NET would match with a member of <paramref name="type"/> that does not fit <paramref name="member"/>, one of
    /// an interface, although a base class of Silk implements that with another, which the type keeps: the two
    /// return arrays that differ in null, so for .NET they have the same type.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesToKept(DeclaredTypeSymbol type, ValueSymbol member)
        => FindMemberLike(type, member) is { } own
            && _inference.TypeOf(own).DotNetType is ArrayTypeSymbol actual
            && _inference.TypeOf(member).DotNetType is ArrayTypeSymbol expected
            && !expected.Accepts(actual)
            && FindKeptImplementations(type, member) is [var kept]
            ? MethodsToMatch(member, kept)
                .Where(pair => pair.Member.CalledThrough.IsEmpty && HasVirtualMethodLike(type, pair.Member, until: null))
                .Select(pair => (pair.Member, Implementation: FindCalledByBridge(type, pair.Member, pair.Implementation)))
                .Where(static pair => pair.Implementation is not null)
                .Select(static pair => (pair.Member, pair.Implementation!))
            : [];

    /// <summary>
    /// Gets whether .NET would run a method or accessor for <paramref name="member"/>, one of an interface, that hides
    /// <paramref name="implementation"/> in a .NET base class of <paramref name="type"/>, although it says something else about
    /// null in the elements of its array. For .NET, the arrays have the same type.
    /// </summary>
    private bool IsHiddenByOtherArray(DeclaredTypeSymbol type, FunctionSymbol member, FunctionSymbol implementation)
    {
        return TypeOfValue(member) is ArrayTypeSymbol expected
            && implementation is MetadataMethod hidden
            && type is ClassSymbol { DotNetBaseClass: { } baseClass }
            && baseClass.LookupLevels.Types
                .SelectMany(static level => level)
                .TakeWhile(declaring => declaring != hidden.DeclaringType)
                .SelectMany(static declaring => declaring.Methods)
                .FirstOrDefault(own => own is { IsVirtual: true, IsLeftOut: false } && MemberSignatures.HaveSameSlot(own, member, baseClass.LookupLevels)) is { } hiding
            && TypeOfValue(hiding) is ArrayTypeSymbol actual
            && !expected.Accepts(actual);

        // That of a setter is its parameter.
        static TypeSymbol TypeOfValue(FunctionSymbol method)
            => (method.ReturnType == TypeSymbol.Unit && method.Parameters is [.., var value] ? value.Type : method.ReturnType).DotNetType;
    }

    /// <summary>
    /// Finds what .NET would not match with <paramref name="implementation"/>, the explicit implementation of
    /// <paramref name="member"/> that the objects of the class or struct <paramref name="type"/> run.
    /// An override in an interface is called through what it overrides, which is matched itself.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="member">The interface member.</param>
    /// <param name="implementation">Its implementation, in the type, a base class or an interface.</param>
    /// <param name="forwarders">The methods that call the <c>private</c> implementations from other types, to which one can be added.</param>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesToExplicit(
        DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol implementation, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        // What a class of C# runs for an interface of its own comes before a default, whatever members classes of Silk below it have.
        var outside = implementation.ContainingType is { IsInterface: true } ? (type as ClassSymbol)?.DotNetBaseClass?.ClosestOutsideSilk : null;
        foreach (var (slot, running) in MethodsToMatch(member, implementation).Where(static pair => pair.Member.CalledThrough.IsEmpty))
        {
            if (outside?.Implements(slot) is true)
                continue;

            if (running.EnclosingType == type)
            {
                // It has a 'MethodImpl' for the first one itself.
                if (running.ExplicitlyImplemented[0] != slot)
                    yield return (slot, running);
            }
            else if (!running.ExplicitlyImplemented.Contains(slot) || HasVirtualMethodLike(type, slot, implementation.ContainingType as DeclaredTypeSymbol)
                || HasVirtualMethodInDotNet(type, slot, implementation.ContainingType)
                || IsBridgedInBase(slot))
            {
                // .NET would find nothing in a base class that lacks the interface which joins the two members, would take the
                // public method of the class for the interface member, or would keep the bridge of an abstract base class to a
                // member that fits only this one of the members.
                yield return (slot, ForwarderTo(running, forwarders));
            }
        }

        bool IsBridgedInBase(FunctionSymbol slot) => implementation.ContainingType is { IsInterface: true } && type.ExtendedClass switch
        {
            DeclaredTypeSymbol baseClass => baseClass.IsOrImplements(slot.ContainingType!)
                && FindExplicitImplementation(baseClass, member) is null
                && FindImplementation(baseClass, member) is not null,
            MetadataTypeSymbol library => library.Implements(slot),
            _ => false,
        };
    }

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

    /// <summary>
    /// Gets the interfaces whose members .NET matches with those of the class <paramref name="type"/> although neither lists
    /// nor implements them again. If the base class is <c>abstract</c>, .NET looks again for each member that no class
    /// implements, also for one that an interface implements explicitly, and would take a public method of the class for it.
    /// </summary>
    private IEnumerable<NamedTypeSymbol> InterfacesMatchedAgain(DeclaredTypeSymbol type)
        => type is not ClassSymbol { HasAbstractBaseClass: true, DotNetBaseClass: var dotNetBase }
            ? []
            : type.AllInterfaces.Where(inherited => PublicMembersOf(inherited).Any(member => !ImplementedBy(member).Any()
                && FindExplicitImplementation(type, member) is { } implementation
                && implementation.ContainingType is { IsInterface: true }
                && MethodsToMatch(member, implementation).Any(pair => HasVirtualMethodLike(type, pair.Member, until: null)
                    && dotNetBase?.HasBodyFor(pair.Member) is not true)));

    /// <summary>
    /// Gets the bridges that <paramref name="type"/>, a class, needs because .NET would take its public methods for members of
    /// interfaces that only its .NET base class has. They do not implement them, but if the base class is
    /// <c>abstract</c>, .NET looks again for each member that no class implements. The bridge runs the default of the interfaces.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesToDefaultsOfDotNetBase(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase, HasAbstractBaseClass: true })
            return [];

        ImmutableArray<NamedTypeSymbol> interfaces = [.. type.InterfacesOfDotNetBase];
        return interfaces.Except(type.AllInterfaces)
            .SelectMany(PublicMembersOf)
            .Where(member => !ImplementedBy(member).Any() && member.DeclarationObstacle is null)
            .SelectMany(member => FindDefaultApart(interfaces, member) is { } running ? MethodsToMatch(member, running) : [])
            .Where(pair => pair.Implementation is { IsAbstract: false }
                && pair.Member is MetadataMethod slot
                && HasVirtualMethodLike(type, slot, until: null)
                && !dotNetBase.HasBodyFor(slot)
                // No program can name the other body that an interface of C# gives it.
                && !interfaces.Any(other => UnnamedOverridesOf(type, other).Any(own => own.Overridden == slot) && !other.IsFromSilk));
    }

    /// <summary>
    /// Finds the defaults that <paramref name="type"/> has beside a method of a class that .NET would take for an implementation of
    /// them, although a reference type is nullable in only one of the two. A bridge keeps the default.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesPastMethodsLikeDefaults(
        DeclaredTypeSymbol type, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
        => DefaultsLikeMethods(type).Where(static found => found.Body is not null).Select(found => (found.Slot, CalledIn((ClassSymbol)type, found.Body!, forwarders)));
}
