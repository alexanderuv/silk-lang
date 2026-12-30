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
/// take although they are one: accessors and methods of the same name, members that a class leaves out, and members that say something
/// else about null.
/// </summary>
internal sealed partial class MemberChecks
{
    // What 'CheckOverridesUnlikeInterfaces' reports at each class that it has looked at.
    private readonly Dictionary<ClassSymbol, List<(MemberSymbol Member, TextSpan Reported, string Note)>> _overridesUnlikeInterfaces = [];

    /// <summary>
    /// Reports the interface members that <paramref name="type"/>, a class or struct, does not implement, but that .NET could
    /// match with a member of the other kind which the type declares or inherits. Those of its base class have
    /// been reported there.
    /// </summary>
    public void CheckMembersOfOtherKind(DeclaredTypeSymbol type)
    {
        if (type.HasUnknownSupertypes)
            return;

        var baseClass = type.BaseClass;
        HashSet<MemberSymbol> reported = [];
        foreach (var inherited in type.AllInterfaces)
        {
            foreach (var member in PublicMembersOf(inherited))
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
        var baseClass = type.BaseClass;
        var dotNetBase = (type as ClassSymbol)?.DotNetBaseClass;
        foreach (var slot in @interface.InterfaceSlots)
        {
            // Where a .NET base class has one, it is reported with the others that would need a bridge (see 'CheckUnmatchedByDotNet').
            if (FindNamedMember(@interface, slot) is null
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
                var member = inherited.IsPublicType ? FindNamedMember(inherited, slot) : null;
                if (member is null || reported.Add(member) && !(type.BaseClass is { } baseClass && inheritedMembers.IsTakenOfOtherKind(baseClass, member)))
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
            isDeclaredHere && DeclaredAtOf(own) is { } declaredAt ? declaredAt : SpanOfListed(type, ofInterface.Owner),
            [.. isDeclaredHere ? [] : NotesAt(DeclaredAtOf(own), owner, own.Name), .. NotesAt(DeclaredAtOf(ofInterface), @interface, ofInterface.Name)],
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

        HashSet<FunctionSymbol> known = [.. type.BaseClass is { } baseClass ? WithoutBridge(baseClass) : []];
        HashSet<(NamedTypeSymbol Interface, string Name)> reported = [];
        foreach (var slot in WithoutBridge(@class).Where(slot => !known.Contains(slot)))
        {
            var @interface = slot.DeclaringType;
            var member = FindNamedMember(@interface, slot);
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
                    && (own.IsSpecialName != slot.IsSpecialName || slot is MetadataMethod method && FindNamedMember(method.DeclaringType, method) is null)))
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

        var checkedBase = type.CreatableBaseClass;
        return type.AllInterfaces.SelectMany(PublicMembersOf)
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
                && !(FindNamedMember(slots.Key, method) is { } named && inheritedMembers.FindRunning(type, named) is null)) is not { } leftOut)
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

            string NameOf(MetadataMethod slot) => (FindNamedMember(slots.Key, slot) ?? slot).Name;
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

        var span = DeclaredAtOf(member)!.Value;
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
    /// Gets whether <paramref name="own"/> may return null where <paramref name="implemented"/>, a method or accessor of an interface,
    /// never does.
    /// </summary>
    private bool MayReturnNullUnlike(FunctionSymbol own, MetadataMethod implemented)
        => memberTypes.TypeOf(own).MayBeNullReference && implemented.IsNeverNull;

    /// <summary>
    /// Gets what a message says about <paramref name="own"/>, which says something else about null than <paramref name="implemented"/>.
    /// </summary>
    private static string DescribeUnlike(FunctionSymbol own, MetadataMethod implemented, TypeNames names)
    {
        var name = own.IsSpecialName ? $"{names.Of(own.ContainingType!)}.{own.Name[4..]}" : SignatureWithNames(own, names);
        string[] refused = [.. own.Parameters.Zip(implemented.Parameters)
            .Where(static pair => MemberSignatures.TakesMoreNulls(pair.Second, pair.First))
            .Select(static pair => $"'{pair.First.Name}'")];
        return refused is [] ? $"'{name}' may {(own.IsSpecialName ? "be" : "return")} null"
            : $"'{name}' takes no null{(own.IsSpecialName ? "" : $" for {string.Join(" and ", refused)}")}";
    }

    /// <summary>
    /// Reports each member of <paramref name="type"/> that is the first of Silk to override one with which a class of another
    /// language implements a member of its own interface, and that takes no null where that member does, or may return null where it
    /// never does: null would come through the interface. An explicit implementation prevents that. So does an override
    /// of the member in an interface of Silk that the type has, which is either its default or missing.
    /// </summary>
    public void CheckOverridesUnlikeInterfaces(DeclaredTypeSymbol type)
    {
        foreach (var (member, reported, note) in type is ClassSymbol @class ? OverridesUnlikeInterfacesOf(@class) : [])
            ReportNotImplemented(type, [member], reported, [new DiagnosticNote(reported, note)], toList: null, implementing: []);
    }

    /// <summary>
    /// Gets whether <see cref="CheckOverridesUnlikeInterfaces"/> reports <paramref name="member"/>, one of an interface, at a base class
    /// of <paramref name="type"/>, so that the type is not reported for it again.
    /// </summary>
    private bool IsReportedForNullInBaseClass(DeclaredTypeSymbol type, MemberSymbol member)
        => type.BaseClass is { } baseClass
            && (OverridesUnlikeInterfacesOf(baseClass).Exists(found => found.Member == member) || IsReportedForNullInBaseClass(baseClass, member));

    private List<(MemberSymbol Member, TextSpan Reported, string Note)> OverridesUnlikeInterfacesOf(ClassSymbol type)
    {
        if (!_overridesUnlikeInterfaces.TryGetValue(type, out var found))
            _overridesUnlikeInterfaces.Add(type, found = [.. FindOverridesUnlikeInterfaces(type)]);
        return found;
    }

    private IEnumerable<(MemberSymbol Member, TextSpan Reported, string Note)> FindOverridesUnlikeInterfaces(ClassSymbol type)
    {
        if (type is not { DotNetBaseClass: { ClosestOutsideSilk: { } settling } baseClass })
            yield break;

        HashSet<MemberSymbol> reported = [];
        foreach (var own in type.Methods.Concat<MemberSymbol>(type.Properties).Where(static own => own is MethodSymbol { IsVirtual: true } or PropertySymbol { Overridden: not null }).SelectMany(WithTypeInferred))
        {
            // No program could override the method if it cannot name the interface, and the other language broke its own promise.
            foreach (var slot in settling.Supertypes.Types.Where(supertype => supertype.IsInterface && type.CanUse(supertype)).SelectMany(static supertype => supertype.InterfaceSlots))
            {
                var implements = own.Overridden is { } overridden && overridden.IsOfOtherLanguage && settling.Runs(overridden, slot);
                if (slot.Parameters.Count == own.Parameters.Count
                    && (MemberSignatures.RefusesNull(own, slot) || MayReturnNullUnlike(own, slot))
                    && (implements || IsMatchedAgain(own, slot))
                    // The default of an interface of Silk comes before a public method of the C# class, but not before an explicit one.
                    && !IsReplacedInSilk(type, settling, slot)
                    && FindNamedMember(slot.DeclaringType, slot) is { } member
                    && !unknown.MayMeanFailed(type, member.Name)
                    && !IsImplementedExplicitly(slot)
                    && !IsReportedForNullInBaseClass(type, member)
                    && AdviceToImplementExplicitly(type, member, "the member", ParametersOrTypeInCode(types, member, type)) is { } advice
                    && reported.Add(member))
                {
                    var names = new TypeNames([type, settling, slot.DeclaringType, .. TypesIn(own), .. TypesIn(slot)]);
                    var implementing = implements ? $"'{names.Of(settling)}' implements '{names.Of(slot.DeclaringType)}' with '{member.Name}', but " : "";
                    var span = DeclaredAtOf(own is AccessorSymbol { Property: var property } ? property : own)!.Value;
                    yield return (member, span, $"{implementing}{DescribeUnlike(own, slot, names)}; {advice}");
                }
            }
        }

        // .NET takes the method of a class that lists the interface again, also if a base class implements the member explicitly.
        bool IsMatchedAgain(FunctionSymbol own, MetadataMethod slot)
            => settling.Implements(slot)
                && type.ReimplementedInterfaces.Contains(slot.DeclaringType)
                && MemberSignatures.HaveSameSlot(own, slot);

        IEnumerable<FunctionSymbol> WithTypeInferred(MemberSymbol own)
        {
            _ = memberTypes.TypeOf(own);
            return own.Methods;
        }

        bool IsImplementedExplicitly(MetadataMethod slot)
        {
            for (var current = type; current is not null; current = current.BaseClass)
            {
                if (current.ExplicitMembers.SelectMany(static other => other.Methods).Any(own => own.ExplicitlyImplemented.Contains(slot)))
                    return true;
            }

            return baseClass.LookupLevels.Types.SelectMany(static level => level).Any(declaring => declaring.Assembly.IsSilk && declaring.FindBodyOf(slot) is not null);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="dotNet"/>, a class of another language that <paramref name="type"/> extends, implements
    /// <paramref name="member"/>, one of its own interface, with one that may be null although <paramref name="member"/> never is, and an
    /// interface of Silk overrides that, so that the type must implement it. A method that takes no null is left to the
    /// default instead, and an override of Silk that may be null is reported itself.
    /// </summary>
    private bool MayBeNullBesideExplicitOverride(DeclaredTypeSymbol type, MetadataTypeSymbol dotNet, MemberSymbol member)
        => member.IsOfOtherLanguage
            && MetadataMethod.SlotsOf(member).Any(slot => dotNet.Implements(slot)
                && FindOverridingInSilk(type, slot) is { } overriding
                && inheritedMembers.DiffersInNull(type, slot, overriding, slot.IsNeverNull)
                && !IsReplacedInSilk(type, dotNet, slot))
            && inheritedMembers.MembersLike(type, member).FirstOrDefault()?.ContainingType != type
            && !IsReportedForNullInBaseClass(type, member);

    /// <summary>
    /// Reports the defaults that <see cref="Binder.BridgesPastMethodsLikeDefaults"/> would keep in <paramref name="type"/>, if no bridge
    /// can call their bodies.
    /// </summary>
    public void CheckMethodsLikeDefaults(DeclaredTypeSymbol type)
    {
        foreach (var (slot, method, body) in inheritedMembers.DefaultsLikeMethods(type))
        {
            if (body is not null)
                continue;

            var names = new TypeNames([type, slot.ContainingType!, method.ContainingType!]);
            var name = $"{names.Of(slot.ContainingType!)}.{slot.Name}";
            var advice = AdviceToImplementExplicitly(type, slot, "it") is { } way ? $"; {way}" : "";
            ReportUndeclarableMember(
                type,
                slot.ContainingType!,
                slot.Name,
                $".NET would then run '{names.Of(method.ContainingType!)}.{method.Name}' for '{name}', which differs in what is nullable{advice}",
                SpanOfListed(type, slot.ContainingType!));
        }
    }
}
