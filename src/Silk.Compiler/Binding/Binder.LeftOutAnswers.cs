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
/// The interface members that an abstract class of .NET leaves to its subclasses, and what runs for them.
/// </summary>
internal sealed partial class Binder
{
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

    /// <summary>
    /// Gets whether <paramref name="type"/> or one of its base classes before <paramref name="until"/> declares a virtual method
    /// that .NET takes for <paramref name="function"/>.
    /// </summary>
    private bool HasVirtualMethodLike(DeclaredTypeSymbol type, FunctionSymbol function, TypeSymbol? until)
    {
        for (var current = type; current is not null && current != until; current = current.BaseClass)
        {
            if (FunctionsNamed(current, function.Name).Any(own => own.IsVirtual && MemberSignatures.HaveSameSlot(own, function)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether a base class of <paramref name="type"/> in another assembly, one before <paramref name="implementing"/>,
    /// declares a virtual method that .NET takes for <paramref name="slot"/>, and that is unrelated to it as in one program. If
    /// the class with an abstract one that stands for members which it leaves out lists the interface again, it has the bridge.
    /// </summary>
    private bool HasVirtualMethodInDotNet(DeclaredTypeSymbol type, FunctionSymbol slot, NamedTypeSymbol? implementing)
    {
        return type is ClassSymbol { DotNetBaseClass: { } dotNetBase }
            && implementing is not DeclaredTypeSymbol { IsInterface: false }
            && dotNetBase.LookupLevels.Types
                .SelectMany(static level => level)
                .TakeWhile(declaring => declaring != implementing && !HasBridgeToSame(declaring))
                .SelectMany(static declaring => declaring.Methods)
                .Any(own => own.IsVirtual && MemberSignatures.HaveSameSlot(own, slot, dotNetBase?.LookupLevels)
                    && !(own.IsLeftOut && own.DeclaringType.ListedInterfaces.Contains(slot.ContainingType)));

        // .NET prefers the bridge of a class of Silk to its public method, also for a subclass that lists the interface again. It
        // leads to an interface that the class has, not to one that only the subclass has.
        bool HasBridgeToSame(MetadataTypeSymbol declaring)
            => declaring.Assembly.IsSilk && declaring.FindBodyOf(slot) is not null && type.HasDotNetInterface(implementing);
    }
}
