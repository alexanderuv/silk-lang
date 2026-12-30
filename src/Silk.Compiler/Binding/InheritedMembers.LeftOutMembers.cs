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
internal sealed partial class InheritedMembers
{
    /// <summary>
    /// Finds the methods and accessors of interfaces that <paramref name="isIncluded"/> is true for and that run a default in the
    /// objects of <paramref name="type"/>.
    /// </summary>
    public IEnumerable<(FunctionSymbol Slot, InterfaceDefault Default)> DefaultsWhere(ClassSymbol type, Func<FunctionSymbol, bool> isIncluded)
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
    public bool IsMatched(ClassSymbol type, FunctionSymbol own, FunctionSymbol slot) => MemberSignatures.HaveSameSlot(own, slot, type.DotNetBaseClass?.LookupLevels);

    /// <summary>
    /// Gets what <see cref="IsMatched"/> does, if only one of the two is an accessor.
    /// </summary>
    public bool IsMatchedOfOtherKind(ClassSymbol type, FunctionSymbol own, FunctionSymbol slot) => own.IsSpecialName != slot.IsSpecialName && IsMatched(type, own, slot);

    /// <summary>
    /// Finds the default that runs for <paramref name="slot"/>, a method or accessor of an interface, in the objects of
    /// <paramref name="type"/>, or returns <see langword="null"/> if a class implements it or nothing does.
    /// </summary>
    public InterfaceDefault? FindDefault(ClassSymbol type, FunctionSymbol slot)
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
    public bool HasVirtualMethodLike(DeclaredTypeSymbol type, FunctionSymbol function, TypeSymbol? until)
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
    public bool HasVirtualMethodInDotNet(DeclaredTypeSymbol type, FunctionSymbol slot, NamedTypeSymbol? implementing)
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

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class of the program or the .NET class that it extends, can override
    /// <paramref name="member"/>, a .NET method or property, where a Silk compiler added that for an interface member (see
    /// <see cref="MetadataMethod.IsLeftOut"/>). Any other can be overridden as far as this is concerned. The member is one of the
    /// class only while it is abstract. A class that has the interfaces implements the members of these instead.
    /// </summary>
    public bool IsInheritedIfLeftOut(NamedType type, ValueSymbol member)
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
    private IEnumerable<ValueSymbol> LeftOutMembersOf(NamedType type, string name, Func<ValueSymbol, bool>? isOverridden)
    {
        if (type.Definition is not { } dotNet)
            return [];

        // The types of those that are overridden may be being inferred from this use, so they go before any types are compared.
        var leftOut = AllLeftOutMembersOf(type, name).Where(member => isOverridden?.Invoke(member) is not true);
        return (type.InheritedBy ?? type.PlainSuperOf) is { } inheriting
            // The class can list another interface with a member that says more. If it has those of the member, only one that says
            // more than all that it can use is needed, unless it implements them explicitly.
            ? leftOut.Where(member => HasInterfacesOf(inheriting, member)
                ? !inheriting.AllInterfaces.Where(inheriting.CanUse).SelectMany(PublicMembersOf).Where(other => MemberSignatures.AreLike(other, member))
                    // Another type may be being inferred from this use. It is not needed if one that is known says enough.
                    .OrderByDescending(IsTypeKnown)
                    .Any(other => SaysAtLeast(other, member) || SlotsOf(other).Intersect(SlotsFor(member)).Any() && IsOnlyInInterface(inheriting, other))
                : !inheriting.AllInterfaces.SelectMany(PublicMembersOf).Any(other => MemberSignatures.AreLike(other, member)
                    && SaysAtLeast(other, member)
                    && !SaysTheSame(other, member)
                    && !IsOnlyInInterface(inheriting, other)))
            : leftOut.Select(member => dotNet.LeftOutInterfaces.SelectMany(PublicMembersOf)
                .FirstOrDefault(other => MemberSignatures.AreLike(other, member) && SaysTheSame(other, member) && IsLeftToSubclasses(dotNet, other) && !IsOnlyInInterface(dotNet, other)) ?? member);
    }

    /// <summary>
    /// Gets the members <paramref name="name"/> that <paramref name="type"/>, a .NET class, leaves out, also those that are not
    /// used through it because an interface has one that says more (see <see cref="LeftOutMembersOf(NamedType, string, Func{ValueSymbol, bool}?)"/>).
    /// </summary>
    private static IEnumerable<ValueSymbol> AllLeftOutMembersOf(NamedType type, string name)
        => type.Definition is { } dotNet ? dotNet.LeftOutMembers.Where(member => member.Name == name && dotNet.StillLeavesOut(member)) : [];

    /// <summary>
    /// Gets whether <paramref name="type"/> has the interface of <paramref name="member"/> only because its .NET base class
    /// leaves out others of its members (see <see cref="MetadataTypeSymbol.LeftOutInterfaces"/>), and implements this one. As
    /// long as the program does not list the interface again, that implementation stays, and the type may have another member
    /// like it. That is only so below a class that is not from Silk, because a type inherits all interfaces of one that is.
    /// </summary>
    public static bool IsKeptFromLibrary(NamedTypeSymbol type, ValueSymbol member)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { LeftOutInterfaces.IsEmpty: false } baseClass }
            || baseClass.AllInterfaces.Contains(member.ContainingType)
            || !SlotsOf(member).All(baseClass.Implements))
        {
            return false;
        }

        HashSet<NamedTypeSymbol> own = [.. SlotsOf(member).Select(static slot => slot.ContainingType).OfType<NamedTypeSymbol>(), member.ContainingType!];
        for (var current = type as DeclaredTypeSymbol; current is not null; current = current.BaseClass)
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
    public IEnumerable<MetadataMethod> KeptWithMethodLike(ClassSymbol type)
        => type.DotNetBaseClass is not { LeftOutInterfaces.IsEmpty: false } ? [] : type.AllInterfaces
            .SelectMany(PublicMembersOf)
            .Where(member => IsKeptFromLibrary(type, member))
            .SelectMany(SlotsInLibraryOf)
            .Where(slot => FindMethodLike(type, slot) is not null)
            .Distinct();

    /// <summary>
    /// Finds the method or accessor that <paramref name="type"/> or a base class in the program declares and that .NET would
    /// match with <paramref name="slot"/>, one of an interface.
    /// </summary>
    public FunctionSymbol? FindMethodLike(ClassSymbol type, MetadataMethod slot)
        => FunctionsLike(type, slot).FirstOrDefault(static own => own is { IsVirtual: true, EnclosingType: not null });

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class of the program, knows every interface member that its .NET base class leaves
    /// to <paramref name="leftOut"/> (see <see cref="IsKnownTo"/>), so that it implements these like a class in the assembly of the
    /// base class. A class of C# can implement them all explicitly and still leave the abstract member, which a subclass must then
    /// override itself.
    /// </summary>
    public bool HasInterfacesOf(DeclaredTypeSymbol type, ValueSymbol leftOut)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } baseClass })
            return false;

        HashSet<FunctionSymbol> known = [.. type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => MemberSignatures.AreLike(member, leftOut) && IsKnownTo(type, member)).SelectMany(SlotsOf)];
        List<MetadataMethod> slots = [.. SlotsFor(leftOut)];
        return slots.Where(baseClass.LeavesToSubclasses).All(known.Contains)
            && !(slots.TrueForAll(baseClass.Implements) && baseClass.StillLeavesOut(leftOut));
    }

    /// <summary>
    /// Gets the methods and accessors of interfaces that <paramref name="leftOut"/> stands for, a member that a Silk compiler
    /// added to a class of another assembly: those that this class leaves out.
    /// </summary>
    public IEnumerable<MetadataMethod> SlotsFor(ValueSymbol leftOut)
    {
        var declaring = MethodsOf(leftOut).OfType<MetadataMethod>().First().DeclaringType;
        return declaring.Supertypes.Types
            .Where(static supertype => supertype.IsInterface)
            .SelectMany(PublicMembersOf)
            .Where(member => MemberSignatures.AreLike(member, leftOut))
            .SelectMany(SlotsInLibraryOf)
            .Where(declaring.LeavesToSubclasses)
            .Distinct();
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class that can be created, must be reported for not overriding
    /// <paramref name="member"/>, an abstract one of its .NET base class. That is so for every member that a Silk compiler did not
    /// add for one of an interface. For the others it depends on whether the type has the interfaces:
    /// <list type="bullet">
    /// <item>If it does, it is reported for the members of these instead (see also <see cref="Binder.FindMissingLikeLeftOut"/>).</item>
    /// <item>If it does not, it is, unless it has been for a member of the other kind that .NET would match.</item>
    /// </list>
    /// </summary>
    public bool LacksDotNetMember(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (!IsLeftOut(member))
            return true;

        return !HasInterfacesOf(type, member)
            && !type.InterfacesOfDotNetBase.SelectMany(PublicMembersOf).Any(other => MemberSignatures.AreLike(other, member) && IsTakenOfOtherKind(type, other));
    }

    /// <summary>
    /// Gets whether <paramref name="member"/>, an abstract one of an interface that <paramref name="type"/> has, runs a body in
    /// an interface of C# that no program can name.
    /// </summary>
    public bool HasOnlyUnnamedBody(DeclaredTypeSymbol type, ValueSymbol member)
        => IsAbstract(member) && !IsAbstractIn(type, member) && FindRunning(type, member) is null;

    /// <summary>
    /// Gets whether .NET runs <paramref name="leftOut"/>, a member that a Silk compiler added to a class of another assembly, for
    /// <paramref name="member"/>, one of an interface, unless a class overrides it: it was added for that, or it has the same
    /// signature.
    /// </summary>
    public bool StandsInDotNetFor(ValueSymbol leftOut, ValueSymbol member)
        => HasRuntimeMatch(leftOut, member) || MethodsOf(member).Intersect(SlotsFor(leftOut)).Any();

    /// <summary>
    /// Finds what runs for <paramref name="member"/>, one of an interface that <paramref name="type"/> has, on the objects of
    /// that class: a member of it or a base class, or else a default.
    /// </summary>
    /// <returns>The member, which can be abstract if it is one of a class, or <see langword="null"/> if the class leaves it out.</returns>
    public ValueSymbol? FindRunning(DeclaredTypeSymbol type, ValueSymbol member)
        => FindExplicitImplementation(type, member)
            ?? FindImplementation(type, member)
            ?? FindDefaultAmong([.. type.AllInterfaces], member);

    /// <summary>
    /// Gets whether a class can implement both <paramref name="member"/> and <paramref name="other"/> with a member that has the
    /// type and the accessors of the first.
    /// </summary>
    public bool SaysAtLeast(ValueSymbol member, ValueSymbol other)
        => HasAccessorsOf(member, other) && (memberTypes.TypeOf(member) == memberTypes.TypeOf(other) || !HasSetter(member) && !HasSetter(other) && IsSubtypeForOverride(memberTypes.TypeOf(member), memberTypes.TypeOf(other)));

    public bool SaysTheSame(ValueSymbol member, ValueSymbol other) => memberTypes.TypeOf(member) == memberTypes.TypeOf(other) && HasAccessorsOf(member, other) && HasAccessorsOf(other, member);

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method or accessor of <paramref name="type"/> or a base class, is
    /// <paramref name="other"/> or overrides it in .NET, directly or not.
    /// </summary>
    public static bool Overrides(ClassSymbol type, FunctionSymbol own, FunctionSymbol other)
        => RunTheSame(type, own, other)
            || own.OverriddenLeftOut is { } leftOut && Overrides(type, leftOut, other)
            || own is { IsReachedByBridge: false, Overridden: { } overridden } && Overrides(type, overridden, other);

    public static bool RunTheSame(ClassSymbol type, FunctionSymbol? first, FunctionSymbol? second)
        => first == second || first is MetadataMethod one && second is MetadataMethod other
            // An explicit implementation in an interface has a method apart with its body.
            && (one.DeclaringType == other.DeclaringType && one.Handle == other.Handle
                || !one.DeclaringType.IsInterface && !other.DeclaringType.IsInterface && type.DotNetBaseClass!.RunTheSame(one, other));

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

    /// <summary>The body in an interface that runs for a method or accessor of an interface.</summary>
    /// <param name="Declaring">The interface that has the body.</param>
    /// <param name="Body">What a bridge calls to run it, or <see langword="null"/> if no program can name that.</param>
    public sealed record InterfaceDefault(NamedTypeSymbol Declaring, FunctionSymbol? Body);
}
