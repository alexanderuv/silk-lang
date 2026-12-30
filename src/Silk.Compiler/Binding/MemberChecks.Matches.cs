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
    /// Reports the interface members that <paramref name="type"/>, a class or struct, does not implement, but that .NET could
    /// match with a member of the other kind which the type declares or inherits. Those of its base class have
    /// been reported there.
    /// </summary>
    public void CheckMembersOfOtherKind(DeclaredTypeSymbol type)
    {
        if (type.HasUnknownSupertypes)
            return;

        var baseClass = type.BaseClass as ClassSymbol;
        HashSet<MemberSymbol> reported = [];
        foreach (var inherited in type.AllInterfaces)
        {
            foreach (var member in inherited.PublicMembers)
            {
                if (inheritedMembers.FindMatchOfOtherKind(type, member) is not { } match)
                    continue;

                // One explicit implementation is for all that .NET cannot implement apart.
                var shared = FindSharedMembers(member, type);
                if (!shared.Any(reported.Contains) && !shared.Any(IsReportedInBaseClass))
                    ReportOtherKind(type, match.Slot, match.Found, member);
                reported.UnionWith(shared);
            }

            if (inherited is MetadataTypeSymbol dotNet)
                CheckUnnamedOfOtherKind(type, dotNet);
        }

        CheckInterfacesOfDotNetBase(type);

        bool IsReportedInBaseClass(MemberSymbol member)
            => baseClass is not null
                && (baseClass.IsOrImplements(member.ContainingType!) ? inheritedMembers.FindMatchOfOtherKind(baseClass, member) is not null : inheritedMembers.IsTakenOfOtherKind(baseClass, member));
    }

    /// <summary>
    /// Reports the methods and properties of <paramref name="type"/> that .NET would take for members of
    /// <paramref name="interface"/> which no program can name, such as an indexer.
    /// </summary>
    private void CheckUnnamedOfOtherKind(DeclaredTypeSymbol type, MetadataTypeSymbol @interface)
    {
        var baseClass = type.BaseClass as ClassSymbol;
        var dotNetBase = (type as ClassSymbol)?.DotNetBaseClass;
        foreach (var slot in @interface.InterfaceSlots)
        {
            // Where a .NET base class has one, it is reported with the others that would need a bridge (see 'CheckUnmatchedByDotNet').
            if (@interface.FindNamedMember(slot) is null
                && dotNetBase?.HasUnmatchedMethodFor(slot) is not true
                && inheritedMembers.FindRunningOfOtherKind(type, slot) is { EnclosingType: not null } found
                && (baseClass is null
                    || (baseClass.IsOrImplements(@interface) ? inheritedMembers.FindRunningOfOtherKind(baseClass, slot) : inheritedMembers.FindTakenOfOtherKind(baseClass, slot)) is not { EnclosingType: not null }))
            {
                ReportOtherKind(type, slot, found, member: null);
            }
        }
    }

    /// <summary>
    /// Reports the members that <paramref name="type"/> declares and that .NET would take for those of the interfaces which only
    /// its .NET base class has. If the direct base class is <c>abstract</c>, the runtime looks again for each member that no
    /// class implements.
    /// </summary>
    private void CheckInterfacesOfDotNetBase(DeclaredTypeSymbol type)
    {
        HashSet<MemberSymbol> reported = [];
        foreach (var inherited in type.InterfacesOfDotNetBase.Except(type.AllInterfaces).Cast<MetadataTypeSymbol>())
        {
            foreach (var slot in inherited.InterfaceSlots)
            {
                // The runtime does not look again for one that it has found in a base class, which has been reported there.
                if (inheritedMembers.FindTakenOfOtherKind(type, slot) is not { } found || found.EnclosingType != type)
                    continue;

                // The class cannot list a hidden interface to implement the member explicitly. Otherwise, that is for all accessors.
                var member = inherited.IsPublicType ? inherited.FindNamedMember(slot) : null;
                if (member is null || reported.Add(member) && !(type.BaseClass is ClassSymbol baseClass && inheritedMembers.IsTakenOfOtherKind(baseClass, member)))
                    ReportOtherKind(type, slot, found, member);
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
    /// Reports the members of interfaces whose body no bridge can call, if .NET would run a member instead that the .NET base
    /// class of <paramref name="type"/> has for one which it leaves out: those of the other kind, and those that
    /// no program can name. Those of the base class have been reported there, and see <see cref="FindMissingLikeLeftOut"/> for
    /// the rest.
    /// </summary>
    public void CheckDefaultsLikeLeftOut(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase } @class)
            return;

        FunctionSymbol[] leftOut = [.. dotNetBase.LeftOutMethods];
        if (leftOut.Length == 0)
            return;

        HashSet<FunctionSymbol> known = [.. type.BaseClass is ClassSymbol baseClass ? WithoutBridge(baseClass) : []];
        HashSet<(NamedTypeSymbol Interface, string Name)> reported = [];
        foreach (var slot in WithoutBridge(@class).Where(slot => !known.Contains(slot)))
        {
            var @interface = slot.DeclaringType;
            var member = @interface.FindNamedMember(slot);
            var described = @interface.DescribeMemberOf(slot);
            // .NET takes a member of the class itself first. One of the other kind has been reported.
            if ((member is not null ? unknown.IsInConflict(type, member) || inheritedMembers.FindMatchOfOtherKind(type, member) is not null : inheritedMembers.FunctionsLike(type, slot).Any(static own => own.IsVirtual))
                || !reported.Add((@interface, described.Name)))
            {
                continue;
            }

            if (member is not null)
                ReportOtherKind(type, slot, FindOverrideOf(Array.Find(leftOut, own => inheritedMembers.IsMatchedOfOtherKind(@class, own, slot))!), member);
            else
                ReportUndeclarableMember(type, @interface, described.Name, described.Obstacle ?? "it is not accessible", SpanOfListed(type, @interface));
        }

        // What overrides the abstract method runs, and is what the program can see. An explicit implementation is no override of it.
        FunctionSymbol FindOverrideOf(FunctionSymbol abstractMethod)
        {
            var leftOutMember = abstractMethod.AccessedMember;
            var overriding = leftOutMember is FunctionSymbol method
                ? type.Methods.Where(own => own.Name == method.Name)
                    .Concat(inheritedMembers.InheritedMethodsOf(type, method.Name))
                    .FirstOrDefault(own => !own.IsLeftOut && MemberSignatures.AreSame(own, method, LookupLevels.Of(type)))
                : (MemberSymbol?)type.FindProperty(leftOutMember.Name) ?? inheritedMembers.PropertiesToInheritOf(type, leftOutMember.Name).FirstOrDefault();
            return overriding is null ? abstractMethod
                : MethodsToMatch(leftOutMember, overriding).FirstOrDefault(pair => pair.Member == abstractMethod).Implementation ?? abstractMethod;
        }

        IEnumerable<MetadataMethod> WithoutBridge(ClassSymbol current)
            => inheritedMembers.DefaultsWhere(current, slot => Array.Exists(leftOut, own => inheritedMembers.IsMatched(current, own, slot)
                    && (own.IsSpecialName != slot.IsSpecialName || slot is MetadataMethod method && method.DeclaringType.FindNamedMember(method) is null)))
                .Where(other => other.Default.Body is null && !current.HasDotNetInterface(other.Default.Declaring))
                .Select(static other => (MetadataMethod)other.Slot);
    }

    /// <summary>
    /// Finds the members of interfaces that <paramref name="type"/>, a class that can be created, must implement itself although
    /// an interface of C# gives them a body: .NET would run a member of the same kind instead that the .NET base class has for one
    /// which it leaves out, and no bridge can call the body. A base class that can be created has been checked itself.
    /// </summary>
    private IEnumerable<MemberSymbol> FindMissingLikeLeftOut(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { LeftOutMembers.IsEmpty: false } dotNetBase } @class)
            return [];

        var checkedBase = type.CreatableBaseClass as ClassSymbol;
        return type.MembersOfInterfaces
            .Where(member => dotNetBase.LeftOutMembers.Any(leftOut => leftOut is FunctionSymbol == member is FunctionSymbol && inheritedMembers.StandsInDotNetFor(leftOut, member))
                // One that no class can implement is reported itself.
                && member.DeclarationObstacle is null
                && !unknown.IsInConflict(type, member)
                && HasUnnamedBody(@class, member)
                && !(checkedBase is not null && HasUnnamedBody(checkedBase, member)));

        // A library has a bridge to a default in one of its interfaces, also if the program cannot use that. The bridge can be for
        // the abstract member. An abstract class need not have one for a body in an interface of C#.
        bool HasUnnamedBody(ClassSymbol current, MemberSymbol member)
            => member.Methods.Any(slot => inheritedMembers.FindDefault(current, slot) is { Body: null } body
                && !(current.HasDotNetInterface(body.Declaring)
                    && (body.Declaring.IsFromSilk || dotNetBase.HasBodyFor(slot))));
    }

    /// <summary>
    /// Reports each member that <paramref name="type"/> implements but cannot, because it would have to list the interface in
    /// .NET, which would then take a method of the program for another member that the .NET base class implements. The base
    /// class has no abstract member that could be overridden instead.
    /// </summary>
    private void ReportReplacedInLibrary(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } baseClass } @class)
            return;

        var kept = inheritedMembers.KeptWithMethodLike(@class).ToLookup(static slot => slot.DeclaringType);
        if (kept.Count == 0)
            return;

        HashSet<MetadataMethod> represented = [.. baseClass.LeftOutMembers.SelectMany(inheritedMembers.SlotsFor)];
        foreach (var slots in kept)
        {
            // One that the class does not implement either is reported for that.
            if (slots.Key.Methods.FirstOrDefault(method => method is { IsVirtual: true, IsStatic: false }
                && baseClass.LeavesToSubclasses(method)
                && !represented.Contains(method)
                && !(slots.Key.FindNamedMember(method) is { } named && inheritedMembers.FindRunning(type, named) is null)) is not { } leftOut)
            {
                continue;
            }

            var replaced = slots.First();
            var own = inheritedMembers.FindMethodLike(@class, replaced)!;
            var (implementing, owner) = TypeNames.Of(type, slots.Key);
            Diagnostics.Report(
                DiagnosticDescriptors.Binder.CannotImplement,
                type.Declaration.Name.Span,
                implementing,
                $"{owner}.{NameOf(leftOut)}",
                $".NET would then run '{own.EnclosingType!.Name}.{(own is AccessorSymbol accessor ? accessor.Property.Name : own.Name)}' for '{owner}.{NameOf(replaced)}'");

            string NameOf(MetadataMethod slot) => (slots.Key.FindNamedMember(slot) ?? slot).Name;
        }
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
            => dotNet.Runs(inherited, called)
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
}
