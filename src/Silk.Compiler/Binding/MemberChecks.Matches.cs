using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The checks for members that .NET would take for the implementation of an interface member although they are none in Silk, or would not
/// take although they are one.
/// </summary>
internal sealed partial class MemberChecks
{
    /// <summary>
    /// Reports the interface members for which .NET could take a member of the other kind that <paramref name="type"/>, a class or
    /// struct, declares or inherits. Those of its base class have been reported there.
    /// </summary>
    public void CheckMembersOfOtherKind(DeclaredTypeSymbol type)
    {
        if (type.HasUnknownSupertypes)
            return;

        var baseClass = type.BaseClass as ClassSymbol;
        HashSet<MemberSymbol> reported = [];
        foreach (var inherited in type.InterfacesOfObject)
        {
            // A class cannot list a hidden interface to implement its members explicitly.
            var canImplement = type.AllInterfaces.Contains(inherited) || inherited is MetadataTypeSymbol { IsPublicType: true };
            foreach (var member in canImplement ? inherited.PublicMembers : [])
            {
                if (inheritedMembers.FindMatchOfOtherKind(type, member) is not { } match)
                    continue;

                // One explicit implementation is for all that .NET cannot implement apart.
                MemberSymbol[] shared = [member, .. FindSharedMembers(member, type)];
                if (!shared.Any(reported.Contains) && !shared.Any(other => baseClass is not null && inheritedMembers.FindMatchOfOtherKind(baseClass, other) is not null))
                    ReportOtherKind(type, match.Slot, match.Found, member);
                reported.UnionWith(shared);
            }

            foreach (var slot in inherited is MetadataTypeSymbol dotNet ? dotNet.InterfaceSlots.Where(slot => !canImplement || dotNet.FindNamedMember(slot) is null) : [])
            {
                if (inheritedMembers.FindUnnamedOfOtherKind(type, slot) is { } found
                    && (baseClass is null || inheritedMembers.FindUnnamedOfOtherKind(baseClass, slot) is null))
                {
                    ReportOtherKind(type, slot, found, member: null);
                }
            }
        }
    }

    /// <summary>
    /// Reports that <paramref name="found"/>, a method or accessor of <paramref name="type"/>, cannot implement
    /// <paramref name="slot"/>, one of an interface: where the type declares it, or where the type lists the interface. Nothing
    /// is reported if the name of either <see cref="UnknownMembers.IsUnchecked"/>.
    /// </summary>
    /// <param name="type">The class or struct.</param>
    /// <param name="slot">The method or accessor of the interface.</param>
    /// <param name="found">The one of the other kind.</param>
    /// <param name="member">
    /// The interface member that <paramref name="slot"/> is or belongs to, or <see langword="null"/> if no program can implement it.
    /// </param>
    private void ReportOtherKind(DeclaredTypeSymbol type, FunctionSymbol slot, FunctionSymbol found, MemberSymbol? member)
    {
        var (own, ofInterface) = (found.AccessedMember, slot.AccessedMember);
        if (unknown.IsUnchecked(type, own.Name) || unknown.IsUnchecked(type, ofInterface.Name))
            return;

        var owner = TypeNames.Of(own.Owner, ofInterface.Owner).First;
        var @interface = NameIn(types, slot.ContainingType!, types.BodyOf(type));
        var isDeclaredHere = own.Owner == type;
        var advice = (member is null ? null : AdviceToImplementExplicitly(type, member, member is FunctionSymbol ? "it" : "the property"))
            // Under another name, a class that must have the member would only be reported because it has none.
            ?? (member is not null && IsAbstractIn(type, member) && type is not ClassSymbol { IsAbstract: true } ? null : $"give the {(found.IsSpecialName ? "property" : "method")} another name");
        Diagnostics.Report(
            DiagnosticDescriptors.Binder.AccessorForMethod,
            isDeclaredHere && own.DeclaredAt is { } declaredAt ? declaredAt : SpanOfListed(type, ofInterface.Owner),
            [.. isDeclaredHere ? [] : NotesAt(own.DeclaredAt, owner, own.Name), .. NotesAt(ofInterface.DeclaredAt, @interface, ofInterface.Name)],
            Describe(found, own, owner),
            Describe(slot, ofInterface, @interface),
            advice is null ? "" : $"; {advice}");

        static string Describe(FunctionSymbol function, MemberSymbol member, string owner) => member switch
        {
            ValueMemberSymbol property => $"{(function == property.SetMethod ? "setter" : "getter")} of '{owner}.{property.MemberName}'",
            // One of an event.
            _ when function.IsSpecialName => $"accessor '{owner}.{function.Name}'",
            _ => $"method '{owner}.{function.Name}'",
        };
    }

    /// <summary>
    /// Reports <paramref name="member"/>, one of the class or struct <paramref name="type"/>, if it does not implement one of
    /// <paramref name="again"/> (see <see cref="InheritedMembers.FindMembersToImplementAgain"/>), but the runtime would take a method or accessor
    /// of it for one with a body from a .NET interface, which no bridge can call. That one has the same type, but also a setter,
    /// or Silk cannot declare it. In an interface, the runtime takes nothing by its name.
    /// </summary>
    private void ReportTakenForSettled(MemberSymbol member, DeclaredTypeSymbol type, ImmutableArray<ImmutableArray<MemberSymbol>> again)
    {
        if (type is InterfaceSymbol || again.FirstOrDefault(shared => shared.Any(IsTaken)) is not { IsDefault: false } taken)
            return;

        var span = member.DeclaredAt!.Value;
        if (ReportUndeclarableDefault(member, taken, span, type))
            return;

        var other = taken.FirstOrDefault(hidden => !inheritedMembers.FitsAsDeclared(member, hidden)) ?? taken[0];
        if (other.HasSetter)
            ReportMissingSetter(member, other, type);
        else
            CheckOverrideType(member, memberTypes.TypeOf(member), other, Diagnostics);

        // One that is not virtual is no match for the runtime. It is still reported beside a member that Silk cannot declare,
        // because it looks like an implementation.
        bool IsTaken(MemberSymbol hidden)
            => inheritedMembers.FindSettlingInterface(type, hidden) is not null
                && MethodsToMatch(hidden, member).Any(pair => MemberSignatures.HaveSameSlot(pair.Implementation, pair.Member)
                    && (hidden.DeclarationObstacle is not null || pair.Implementation.IsVirtual && IsMatchedIn(hidden.ContainingType!)));

        // The runtime keeps what it found in the base class, unless the class lists the interface or the base class is abstract.
        bool IsMatchedIn(NamedTypeSymbol @interface)
            => type.ReimplementedInterfaces.Any(listed => listed == @interface || listed.AllInterfaces.Contains(@interface))
                || type is ClassSymbol { HasAbstractBaseClass: true };
    }

    /// <summary>
    /// Checks that each member of <paramref name="type"/> that overrides one of another language agrees about null with the interface
    /// members for which that one runs. In C#, a class that disagrees only gets a warning.
    /// </summary>
    public void CheckOverridesOfOtherLanguage(ClassSymbol type)
    {
        if (type is not { DotNetBaseClass: { ClosestOutsideSilk: not null } dotNet })
            return;

        MemberSymbol[] slots =
        [
            .. ((type.BaseClass as ClassSymbol)?.AllInterfaces ?? []).Union(dotNet.Supertypes.Types.Where(supertype => supertype.IsInterface && type.CanUse(supertype)))
                .SelectMany(static inherited => inherited.PublicMembers)
                .Where(static slot => slot.DeclarationObstacle is null),
        ];
        foreach (var own in type.Methods.Concat<MemberSymbol>(type.Properties))
        {
            // The accessors have the type only once it is inferred.
            var actual = memberTypes.TypeOf(own);
            if (own.Overridden is { IsOfOtherLanguage: true } overridden
                && slots.FirstOrDefault(slot => IsRunWithOtherNulls(own, overridden, slot)) is { } slot
                && inheritedMembers.FindExplicitImplementation(type, slot) is not { ContainingType.IsInterface: false })
            {
                CheckOverrideType(own, actual, slot, Diagnostics);
            }
        }

        bool IsRunWithOtherNulls(MemberSymbol own, MemberSymbol overridden, MemberSymbol slot)
            => MemberSignatures.AreSameMember(slot, own)
                && MethodsToMatch(slot, own).Zip(MethodsToMatch(slot, overridden), static (pair, inherited) => (pair.Member, pair.Implementation, Inherited: inherited.Implementation))
                    .Any(match => (MemberSignatures.FindParameterThatRefusesNull(match.Implementation, match.Member) is not null
                            || memberTypes.TypeOf(match.Implementation).MayBeNullReference && match.Member.IsNeverNull)
                        && IsRun(slot, overridden, match.Member, match.Inherited));

        // For a class that lists the interface, .NET takes a public method before an explicit one of its base class.
        bool IsRun(MemberSymbol slot, MemberSymbol overridden, FunctionSymbol called, FunctionSymbol inherited)
            => dotNet.RunsOverrideOf(inherited, called)
                || type.ReimplementedInterfaces.Contains(slot.ContainingType)
                || type.BaseClass is ClassSymbol baseClass && baseClass.AllInterfaces.Contains(slot.ContainingType) && runningMembers.Find(baseClass, slot).Symbol == overridden;
    }

    /// <summary>
    /// Gets whether <paramref name="dotNet"/>, a class of another language that <paramref name="type"/> extends, implements
    /// <paramref name="member"/> with one that may be null, although an override of it in an interface of Silk never is.
    /// </summary>
    private bool MayBeNullBesideExplicitOverride(DeclaredTypeSymbol type, MetadataTypeSymbol dotNet, MemberSymbol member)
        => member.IsOfOtherLanguage
            && MetadataMethod.SlotsOf(member).Any(slot => dotNet.Implements(slot)
                && FindOverridingInSilk(type, slot) is { } overriding
                && inheritedMembers.DiffersInNull(type, slot, overriding, slot.IsNeverNull))
            && inheritedMembers.MembersLike(type, member).FirstOrDefault()?.ContainingType != type;

    /// <summary>Finds the first interface of Silk among those of <paramref name="type"/> that overrides <paramref name="slot"/>, a method or accessor of a .NET one.</summary>
    private static NamedTypeSymbol? FindOverridingInSilk(NamedTypeSymbol type, MetadataMethod slot)
        => type.AllInterfaces.FirstOrDefault(inherited => inherited.IsFromSilk && inherited.FindOverrideOf(slot) is not null);
}
