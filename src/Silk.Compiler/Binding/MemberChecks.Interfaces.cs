using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.UnusableMembers;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The checks that the members of a class or struct implement those of its interfaces, and that an interface can have its members
/// together with those that it extends.
/// </summary>
internal sealed partial class MemberChecks
{
    // The methods and properties whose types are inferred and must then fit the interface members that they implement.
    private readonly HashSet<MemberSymbol> _inferredImplementations = [];

    /// <summary>
    /// Reports the .NET interfaces and abstract .NET classes that <paramref name="type"/> lists and that require a member which
    /// Silk cannot declare, or an interface that requires one which is not <c>public</c>, and leaves them out of
    /// its supertypes. A .NET base class or another interface may implement the member.
    /// </summary>
    public void CheckRequiredDotNetMembers(DeclaredTypeSymbol type)
    {
        if (type is ClassSymbol { BaseType: MetadataTypeSymbol baseClass, BaseSpecifier: { } specifier }
            && baseClass.AbstractMembers.FirstOrDefault(static member => member.Obstacle is not null) is { } required)
        {
            ReportUndeclarableMember(type, required.DeclaringType, required.Name, required.Obstacle!, specifier.Type.Span);
            types.RejectSupertype(type, baseClass);
        }

        foreach (var listed in type.Interfaces.OfType<MetadataTypeSymbol>())
        {
            var undeclarable = listed.ExtendedInterfaces.Prepend(listed)
                .SelectMany(static @interface => @interface.AbstractMembers.Concat(MembersWithoutBodyFrom(@interface)))
                .FirstOrDefault(member => member is { IsAccessible: false } or { Obstacle: not null }
                    && !member.Methods.All(method => !IsAbstractIn(type, method) || inheritedMembers.IsImplementedByDotNet(type, member, method)));
            if (undeclarable is null)
                continue;

            var span = types.WhereListed(type, listed).Span;
            if (undeclarable.IsAccessible)
                ReportUndeclarableMember(type, undeclarable.DeclaringType, undeclarable.Name, undeclarable.Obstacle!, span);
            else
                Diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, span, listed.SilkName, DescribeInaccessible(undeclarable.Name));
            types.RejectSupertype(type, listed);
        }

        // The members of other interfaces that an interface leaves without a body, which it may have taken away. The type is only
        // reported later for one that the program can implement.
        static IEnumerable<AbstractMember> MembersWithoutBodyFrom(MetadataTypeSymbol @interface)
            => @interface.ExplicitImplementations
                .Where(static own => own.IsAbstract && FindNamedMember(own.Overridden.DeclaringType, own.Overridden) is null)
                .Select(static own => own.Overridden.DeclaringType.DescribeMemberOf(own.Overridden));
    }

    /// <summary>
    /// Reports at <paramref name="span"/> that no member of <paramref name="type"/> can implement the member
    /// <paramref name="name"/> of <paramref name="declaring"/>, a .NET type, because of <paramref name="reason"/> (see
    /// <see cref="UndeclarableMember"/>), unless the name <see cref="UnknownMembers.IsUnchecked"/>.
    /// </summary>
    private void ReportUndeclarableMember(DeclaredTypeSymbol type, TypeSymbol declaring, string name, string reason, TextSpan span)
    {
        if (unknown.IsUnchecked(type, name))
            return;

        var (implementing, owner) = TypeNames.Of(type, declaring);
        Diagnostics.Report(DiagnosticDescriptors.Binder.CannotImplement, span, implementing, $"{owner}.{name}", reason);
    }

    /// <summary>
    /// Reports at <paramref name="span"/> the first of <paramref name="implemented"/>, interface members that
    /// <paramref name="member"/> is like or that it is, that no member of the program can implement. Only one
    /// with a body is left here, since the type cannot have any other (see <see cref="CheckRequiredDotNetMembers"/>).
    /// </summary>
    /// <returns>Whether there is one.</returns>
    private bool ReportUndeclarableDefault(MemberSymbol member, IEnumerable<MemberSymbol> implemented, TextSpan span, DeclaredTypeSymbol type)
    {
        if (implemented.FirstOrDefault(static other => other.DeclarationObstacle is not null) is not { } undeclarable)
            return false;

        ReportUndeclarableMember(type, OwnerOf(undeclarable), member.Name, undeclarable.DeclarationObstacle!, span);
        return true;
    }

    /// <summary>
    /// Checks the members of every interface against those that it inherits, once all of them are declared. An interface
    /// comes after those that it extends, whose members with an error are not compared with its own.
    /// </summary>
    public void CheckInterfaces()
    {
        ImmutableArray<InterfaceSymbol> interfaces = [.. types.InOrder.OfType<InterfaceSymbol>()];
        var order = StronglyConnectedComponents<InterfaceSymbol>.Find(interfaces, static type => type.Interfaces.OfType<InterfaceSymbol>());
        foreach (var type in interfaces.OrderBy(type => order[type]))
            CheckInterfaceMembers(type);
    }

    /// <summary>
    /// Checks the members of <paramref name="type"/> against those that it inherits from the interfaces that it extends, or
    /// reports what is wrong: one that needs <c>override</c> or does not fit what it overrides, one that overrides nothing,
    /// or one that has the name of a member of another kind.
    /// </summary>
    private void CheckInterfaceMembers(InterfaceSymbol type)
    {
        BindExplicitMembers(type);

        // Another overload is still checked, so the names fail only at the end.
        MemberSymbol[] failed = [.. type.Methods.Concat<MemberSymbol>(type.Properties).Where(member => !CheckAgainstInherited(type, member, () => CheckInterfaceMember(member, type)))];
        foreach (var member in failed)
            unknown.Add(type, member.Name);
    }

    /// <returns>Whether nothing is reported. An inferred type is checked when it is inferred.</returns>
    private bool CheckInterfaceMember(MemberSymbol member, InterfaceSymbol type)
    {
        var span = DeclaredAtOf(member)!.Value;
        var isOverride = IsMarkedOverride(member);
        var overridden = FindMembersToImplement(member, type);
        if (!overridden.IsEmpty)
        {
            // An override of a member that another one hides would hide that one in turn.
            var hidesOther = overridden.Any(hidden => inheritedMembers.IsHiddenInDotNet(type, hidden)) && ReportHidingMember(type, member, span);
            return !hidesOther && BindOverrideInInterface(member, overridden, type);
        }

        if (!isOverride)
            return !ReportHidingMember(type, member, span);

        if (member is MethodSymbol method)
            ReportOverrideOfNothing(method, span);
        else
            ReportNothingToOverride(member, type, span);
        return false;
    }

    /// <summary>
    /// Reports the interface members that <paramref name="type"/> inherits from the interfaces that it lists and from its
    /// base class, and that no one member can implement because of their types. Those that the
    /// base class, or a .NET one, inherits together have been checked there. An interface may extend the interfaces of all of
    /// them. Of several conflicts of one member, the first is reported that boxing would not solve, or else the first.
    /// </summary>
    private void CheckInheritedInterfaceMembers(DeclaredTypeSymbol type)
    {
        // Those that are implemented explicitly need no other member.
        HashSet<MemberSymbol> known = [.. inheritedMembers.InterfaceMembersOf(type).Where(member => !inheritedMembers.IsApartInDotNet(type, member, includesOwn: false))];
        List<MemberSymbol> inherited = [.. type.InterfacesOfBaseClass.SelectMany(PublicMembersOf).Where(known.Contains)];
        List<(MemberSymbol First, MemberSymbol Second, NamedTypeSymbol Listed)> conflicts = [];
        foreach (var listed in type.Interfaces)
        {
            MemberSymbol[] members = [.. listed.AllInterfaces.Prepend(listed).SelectMany(PublicMembersOf).Where(known.Contains).Except(inherited)];
            foreach (var member in members)
            {
                if (!IsNotComparable(member))
                {
                    conflicts.AddRange(inherited
                        .Where(other => !IsNotComparable(other) && MemberSignatures.AreLike(other, member) && !comparison.CanHaveOneImplementation(other, member) && !AreOfDotNetBase(type, other, member))
                        .Select(other => (other, member, listed)));
                }

                inherited.Add(member);
            }
        }

        var ordered = conflicts
            .OrderBy(conflict => comparison.DifferByBoxing(conflict.First, conflict.Second) || comparison.DifferByBoxing(conflict.Second, conflict.First));
        foreach (var (first, second, listed) in ordered)
        {
            if (unknown.IsInConflict(type, second))
                continue;

            unknown.AddConflict(type, second);
            ReportConflict(type, first, second, types.WhereListed(type, listed).Span);
        }
    }

    /// <summary>
    /// Reports that no member can implement both <paramref name="first"/> and <paramref name="second"/>, one of an interface,
    /// which <paramref name="type"/> inherits, the second from what it lists at <paramref name="span"/>, unless their name
    /// <see cref="UnknownMembers.IsUnchecked"/>.
    /// </summary>
    private void ReportConflict(DeclaredTypeSymbol type, MemberSymbol first, MemberSymbol second, TextSpan span)
    {
        if (unknown.IsUnchecked(type, first.Name))
            return;

        var names = new TypeNames([type, OwnerOf(first), OwnerOf(second), memberTypes.TypeOf(first)]);
        ImmutableArray<DiagnosticNote> notes = [.. NoteAt(first), .. NoteAt(second)];
        var (specific, general) = comparison.DifferByBoxing(first, second) ? (first, second) : (second, first);
        if (OwnerOf(first) is StructSymbol)
        {
            // Every method that the struct declares has been compared itself, so this one is generated.
            Diagnostics.Report(
                DiagnosticDescriptors.Binder.CannotImplement,
                span,
                notes,
                names.Of(type),
                QualifiedName(second),
                $"its generated method '{first.Name}' returns '{names.Of(memberTypes.TypeOf(first))}'");
        }
        else if (comparison.DifferByBoxing(specific, general))
        {
            Diagnostics.Report(
                DiagnosticDescriptors.Binder.CannotImplement,
                span,
                notes,
                names.Of(type),
                QualifiedName(general),
                $"its type and the type of '{QualifiedName(specific)}' differ by boxing, which is not yet supported");
        }
        else
        {
            // The first may have an implementation in a base class, and the type itself one of either, which it keeps. One that fits neither,
            // or whose type is not known yet, is meant for something else.
            var own = types.MembersOf(type).LookupLocalValueCandidates(first.Name).OfType<MemberSymbol>().FirstOrDefault(member => MemberSignatures.AreSameMember(member, first));
            MemberSymbol[] toImplement = type.InterfacesOfBaseClass.Contains(first.ContainingType) ? [second]
                : own is null ? [first, second]
                : IsTypeInferred(own) ? []
                : inheritedMembers.CanImplement(own, first) ? [second]
                : inheritedMembers.CanImplement(own, second) ? [first]
                : [];
            if (first.ContainingType is { IsInterface: true } && toImplement is not [])
                notes = [.. notes, .. NotesOnExplicitMembers(type, toImplement, count: 2, span)];
            Diagnostics.Report(DiagnosticDescriptors.Binder.NoCommonReturnType, span, notes, names.Of(type), QualifiedName(first), QualifiedName(second));
        }

        string QualifiedName(MemberSymbol member) => $"{names.Of(OwnerOf(member))}.{member.Name}";

        ImmutableArray<DiagnosticNote> NoteAt(MemberSymbol member) => NotesAt(DeclaredAtOf(member), names.Of(OwnerOf(member)), member.Name);
    }

    /// <summary>
    /// Finds the abstract members of the interfaces that <paramref name="type"/>, a struct or a class that can be created,
    /// has and leaves out, and those with a body where an inherited member of the class, which wins over them,
    /// does not fit. One that an inherited member could implement but for its type is reported here, if no
    /// member could, and so is one whose implementation needs generic types. One whose name has failed in the type or a supertype
    /// is not there, unless the type only has to list an interface (see <see cref="FindImplementationIfListed"/>).
    /// </summary>
    /// <remarks>
    /// Those of an interface that an abstract class of a Silk library has, but that the program cannot use, are there if that
    /// class leaves them out.
    /// </remarks>
    private List<MemberSymbol> FindMissingInterfaceMembers(DeclaredTypeSymbol type)
    {
        // The closest base class that can be created was checked itself. It has every member of its interfaces, or was
        // reported for those that it lacks, so its subclasses are not reported for them again.
        var checkedBase = type.CreatableBaseClass;

        // What a member of a class with an error was meant to implement is not missing.
        HashSet<MemberSymbol> implemented =
        [
            .. types.SelfAndSupertypesOf(type)
                .Where(static declaring => declaring is not InterfaceSymbol)
                .SelectMany(static declaring => declaring.Methods.Concat<MemberSymbol>(declaring.Properties))
                .SelectMany(ImplementedBy),
        ];
        List<MemberSymbol> missing = [];
        List<MemberSymbol> reported = [];
        HashSet<MemberSymbol> overridden = [.. type.AllInterfaces.SelectMany(PublicMembersOf).SelectMany(ImplementedBy)];
        // The members that no type of the program can have are reported with the interface.
        var dotNetBase = (type as ClassSymbol)?.DotNetBaseClass;
        var checkedClass = checkedBase ?? (NamedTypeSymbol?)type.CreatableLibraryClass;
        var checkedInterfaces = checkedClass?.AllInterfaces ?? [];
        // One member is for an interface member and its overrides, and the type of the most specific override mostly says enough.
        // But a property with a setter needs the type of each.
        Dictionary<MemberSymbol, MemberSymbol> unfitting = [];
        foreach (var member in overridden)
        {
            if (FindFittingOnlyOverridesOf(member) is { } own)
                unfitting.Add(member, own);
        }

        // An abstract member of the .NET base class is reported itself.
        List<MemberSymbol> dotNetMembers = checkedBase is null ? [.. dotNetBase?.LeftOutMembers.Where(dotNetBase.StillLeavesOut) ?? []] : [];
        var members = type.AllInterfaces
            .SelectMany(static inherited => PublicMembersOf(inherited).OrderBy(static member => DeclaredAtOf(member)?.Start))
            .Where(member => (unfitting.ContainsKey(member)
                    || (!checkedInterfaces.Contains(member.ContainingType) || LosesBody(member) || LosesImplementation(member) || IsOverriddenOnlyHere(member)) && !overridden.Contains(member) && !ImplementedBy(member).Any(unfitting.ContainsKey))
                && member.DeclarationObstacle is null
                && (checkedBase is null || !inheritedMembers.IsLeftOutByDotNet(checkedBase, member))
                && (IsKnownTo(type, member) || !IsOfDotNetClass(member))
                && (!unknown.MayMeanFailed(type, member.Name) || FindImplementationIfListed(type, member) is not null));
        foreach (var member in members)
        {
            // Nothing in the program is meant to implement one that only an interface which the type cannot use declares.
            if (!IsKnownTo(type, member))
            {
                // Only a class of the library can list the interface.
                if ((KeepsUnfitting(member) ? IsLeftBesideKept(member) : IsLeftToSubclasses(dotNetBase!, member))
                    && inheritedMembers.FindMatchOfOtherKind(type, member) is null)
                {
                    missing.Add(member);
                }

                continue;
            }

            if (LosesImplementation(member))
            {
                if (!unknown.IsInConflict(type, member))
                    missing.Add(member);
                continue;
            }

            if (InheritsWrongImplementation(type, member) && !unknown.IsInConflict(type, member))
            {
                // One of the other kind may be meant to implement it. One that the .NET class leaves out is reported itself.
                if (!HasMatchOfOtherKind(member)
                    && !IsReportedOfDotNetClass(member)
                    && (inheritedMembers.FindMemberLike(type, member) is not { } own || !inheritedMembers.LacksOverride(own, member)))
                {
                    missing.Add(member);
                }

                continue;
            }

            if (!IsAbstractIn(type, member) && !inheritedMembers.InheritsMemberLike(type, member) && !RunsInDotNetBase(member) || inheritedMembers.IsOnlyInInterface(type, member))
                continue;

            if (!unfitting.ContainsKey(member)
                    && (implemented.Contains(member)
                        || inheritedMembers.IsImplementedByDotNet(type, member) && !IsLeftBesideKept(member) && !DiffersInNothing(member)
                        || inheritedMembers.FindImplementation(type, member) is not null)
                || unknown.IsInConflict(type, member)
                || HasMatchOfOtherKind(member)
                || IsReportedForNullInBaseClass(type, member)
                // Once the base class implements what the member overrides, that may be all that is left to do.
                || ImplementedBy(member).Any(overridden => inheritedMembers.IsReportedInBaseClass(type, overridden))
                || reported.Exists(other => MemberSignatures.AreLike(other, member)))
            {
                continue;
            }

            var inherited = unfitting.GetValueOrDefault(member) ?? inheritedMembers.FindMemberLike(type, member);
            if (inheritedMembers.FindFittingMember(type, member) is { } fitting && inheritedMembers.FindMethodThatNeedsGenericTypes(type, member, fitting) is { Obstacle: { } obstacle } method)
            {
                Diagnostics.Add(ObstacleError(SpanOfListed(type, OwnerOf(member)), method.DeclaringType, fitting.Name, obstacle));
                reported.Add(member);
            }
            else if (inherited is not null
                && OwnObstacleOf(inherited) is null
                && (!comparison.CanHaveOneImplementation(inherited, member) || comparison.DifferByNullWithSetter(inherited, member))
                // One that the checked class has too changes nothing, unless it is the only one.
                && type.Interfaces.Where(listing => core.IsSubtype(listing, OwnerOf(member))).OrderBy(checkedInterfaces.Contains).FirstOrDefault() is { } listed)
            {
                ReportConflict(type, inherited, member, types.WhereListed(type, listed).Span);
                reported.Add(member);
            }
            else
            {
                missing.Add(member);
            }
        }

        if (checkedBase is null)
        {
            List<MemberSymbol> leftOut =
            [
                .. type.InterfacesOfDotNetBase.Except(type.AllInterfaces).SelectMany(PublicMembersOf)
                    .Where(member => inheritedMembers.IsLeftOutByDotNet(type, member) && !inheritedMembers.IsTakenOfOtherKind(type, member) && !IsOfDotNetClass(member)),
            ];
            missing.AddRange(leftOut.Except(leftOut.SelectMany(ImplementedBy)));
            ReportReplacedInLibrary(type);
        }

        return missing;

        // An interface of C# that the checked class does not have can take away the body that runs there. None does if
        // the class has a member like it, which comes first: the class has been reported if that one does not implement it.
        bool LosesBody(MemberSymbol member)
            => checkedClass is not null
                && !IsAbstractIn(checkedClass, member)
                && IsAbstractIn(type, member)
                && (!inheritedMembers.HasMemberLike(checkedClass, member) || inheritedMembers.IsOnlyInInterface(checkedClass, member));

        // What a class of C# implements a member with may be null, which only an interface of Silk that the checked class lacks rules out.
        bool IsOverriddenOnlyHere(MemberSymbol member)
            => checkedClass is not null
                && dotNetBase?.ClosestOutsideSilk is { } dotNet
                && MayBeNullBesideExplicitOverride(type, dotNet, member)
                && SlotsOf(member).Any(slot => FindOverridingInSilk(checkedClass, slot) is null);

        // A base class can implement a member with a method of .NET that the type, or an abstract class between them, overrides with one
        // that takes no null. The type can still implement the member explicitly, or list the interface again and have the default.
        bool LosesImplementation(MemberSymbol member)
            => dotNetBase is not null
                && SlotsInLibraryOf(member).Any(slot => dotNetBase.FindMatchFor(slot) is { } match
                    && inheritedMembers.FindUnlikeFor(type, match, slot) is { } unlike
                    && !IsOfOtherLanguage(unlike)
                    && !inheritedMembers.IsImplementedByDotNet(type, slot)
                    && IsImplementedInBase(slot)
                    && !inheritedMembers.DefaultsLikeMethods(type).Any(found => found.Slot == slot))
                && inheritedMembers.FindExplicitImplementation(type, member) is null;

        bool IsImplementedInBase(MetadataMethod slot)
        {
            for (var current = type.BaseClass; current is not null; current = current.BaseClass)
            {
                if (current.AllInterfaces.Contains(slot.DeclaringType) && inheritedMembers.IsImplementedByDotNet(current, slot))
                    return true;
                if (current == checkedBase || inheritedMembers.DefaultsLikeMethods(current).Any(found => found.Slot == slot))
                    return false;
            }

            // A bridge or an explicit implementation of a class of Silk runs whatever its base classes have.
            return dotNetBase!.LookupLevels.Types.SelectMany(static level => level)
                .TakeWhile(declaring => !declaring.Assembly.IsSilk || declaring.FindBodyOf(slot) is null)
                .Any(declaring => declaring.Implements(slot));
        }

        bool HasMatchOfOtherKind(MemberSymbol member) => FindSharedMembers(member, type).Any(shared => inheritedMembers.FindMatchOfOtherKind(type, shared) is not null);

        // Finds the property that is there for a member and its overrides if it fits only these. One that does not fit an override
        // either is reported for that. A .NET class that has the interface has settled what runs for the member, and so has an
        // explicit implementation, beside which the property is unrelated. So has a base class of Silk, but what it
        // implements must fit the overrides that only the type has.
        MemberSymbol? FindFittingOnlyOverridesOf(MemberSymbol member)
        {
            if (inheritedMembers.FindMemberLike(type, member, kept: []) is not { } own
                || !HasSetter(own)
                || inheritedMembers.CanImplement(own, member)
                || inheritedMembers.IsOnlyInInterface(type, member)
                || inheritedMembers.IsImplementedApartByDotNet(type, member)
                || inheritedMembers.FindExplicitImplementation(type, member) is not null
                || dotNetBase?.ClosestOutsideSilk?.Supertypes.Types is { } ofDotNet && SlotsOf(member).Any(slot => ofDotNet.Contains(slot.ContainingType)))
            {
                return null;
            }

            ImmutableArray<MemberSymbol> overrides = [.. type.AllInterfaces.SelectMany(PublicMembersOf).Where(other => ImplementedBy(other).Contains(member))];
            if (!overrides.All(other => inheritedMembers.CanImplement(own, other)))
                return null;

            // The members that only the type has, and not the base class that was checked.
            ImmutableArray<MemberSymbol> added = [.. overrides.Append(member).Where(other => !checkedInterfaces.Contains(other.ContainingType))];
            var kept = inheritedMembers.FindKeptImplementations(type, member);
            var fits = kept.IsEmpty ? !added.Contains(member) : added.All(other => kept.All(implementing => inheritedMembers.CanImplement(implementing, other)));
            return fits ? null : own;
        }

        // .NET takes any 'void' method for the member, but one that returns 'Nothing' counts only as itself.
        bool DiffersInNothing(MemberSymbol member)
            => member is MetadataMethod { DeclaringType: var @interface }
                && dotNetBase?.HasSupertype(@interface) is not true
                && inheritedMembers.FindMemberLike(type, member) is MetadataMethod own
                && (memberTypes.TypeOf(own) == TypeSymbol.Nothing) != (memberTypes.TypeOf(member) == TypeSymbol.Nothing);

        bool IsOfDotNetClass(MemberSymbol member) => dotNetMembers.Exists(leftOut => StandsFor(leftOut, member));

        bool IsReportedOfDotNetClass(MemberSymbol member) => dotNetMembers.Exists(leftOut => StandsFor(leftOut, member) && inheritedMembers.LacksDotNetMember(type, leftOut));

        bool StandsFor(MemberSymbol leftOut, MemberSymbol member) => MemberSignatures.AreLike(member, leftOut) && comparison.SaysAtLeast(leftOut, member);

        // An abstract class of a library can leave a member out because what its own base class implements does not fit. .NET runs
        // that, unless a class of the program has a member of its own.
        bool IsLeftBesideKept(MemberSymbol member)
            => dotNetBase is { IsAbstract: true }
                && KeepsUnfitting(member)
                && inheritedMembers.FindImplementation(type, member) is null
                && !IsReportedOfDotNetClass(member);

        bool KeepsUnfitting(MemberSymbol member) => inheritedMembers.FindKeptImplementations(type, member).Any(own => !inheritedMembers.CanImplement(own, member));

        // The .NET base class implements what the member overrides, possibly with a method that no program can name. That one
        // runs instead of a default.
        bool RunsInDotNetBase(MemberSymbol member) => MethodsOf(member).Any(method => method.CalledThrough.Any(overridden
            => overridden is MetadataMethod dotNet && type.HasDotNetInterface(dotNet.DeclaringType) && inheritedMembers.IsImplementedByDotNet(type, dotNet)));
    }

    /// <summary>
    /// Gets whether the type of <paramref name="member"/>, one of an interface, says nothing about the others: its type is
    /// inferred, which only happens later (see <see cref="CheckInheritedDefaults()"/>), or no member of the program can
    /// implement it.
    /// </summary>
    private static bool IsNotComparable(MemberSymbol member) => IsTypeInferred(member) || member.DeclarationObstacle is not null;

    /// <summary>
    /// Reports each of <paramref name="missing"/>, the interface members that <paramref name="type"/> does not implement, for
    /// which it has a member that is not <c>public</c>. Of those that one explicit implementation is for, only
    /// the one with the most specific type is reported, because that is the type which the implementation needs.
    /// </summary>
    /// <returns>The members that nothing is reported about.</returns>
    private List<MemberSymbol> ReportNotPublic(DeclaredTypeSymbol type, ImmutableArray<MemberSymbol> missing)
    {
        List<MemberSymbol> others = [];
        HashSet<MemberSymbol> reported = [];
        foreach (var member in missing.Where(member => !reported.Contains(member)))
        {
            ImmutableArray<MemberSymbol> shared = [.. missing.Intersect(FindSharedMembersWithBase(member, type))];
            var named = shared.Aggregate(member, (closest, other) => comparison.HasMoreSpecificType(other, closest) ? other : closest);
            // The type may be unable to use an interface that its base class lists. Then it can implement none of them.
            if (InheritsWrongImplementation(type, member)
                || inheritedMembers.FindMemberLikeThatIsNotPublic(type, member) is not { } own
                || shared.Any(other => FindNameIn(types, other.ContainingType!, types.BodyOf(type)) is null)
                || AdviceToImplementExplicitly(type, named, "it") is not { } advice)
            {
                others.Add(member);
                continue;
            }

            ReportNotPublic(type, own, named, advice);
            reported.UnionWith(shared);
        }

        return others;
    }

    private void ReportNotPublic(DeclaredTypeSymbol type, MemberSymbol own, MemberSymbol member, string advice)
    {
        // An override marked 'public' has been reported, and the member that it overrides is the reason.
        while (HasOtherVisibilityThanWritten(own) && OverriddenBy(own) is { } overridden)
            own = overridden;

        var owner = TypeNames.Of(OwnerOf(own), OwnerOf(member)).First;
        var @interface = NameIn(types, member.ContainingType!, types.BodyOf(type));
        // The name alone is not enough where the type has several methods of the name.
        var parameters = member is FunctionSymbol method
            && type.AllInterfaces.SelectMany(PublicMembersOf)
                .Concat(type.Methods)
                .Concat(inheritedMembers.InheritedMethodsOf(type, method.Name))
                .OfType<FunctionSymbol>()
                .Any(other => other.Name == method.Name && !MemberSignatures.AreSame(other, method, LookupLevels.Of(type)))
            ? ParameterTypes(method, new TypeNames(TypesIn(method)))
            : "";
        // The generated 'Copy' of a struct is declared nowhere.
        var declaredHere = OwnerOf(own) == type ? DeclaredAtOf(own) : null;
        Diagnostics.Report(
            DiagnosticDescriptors.Binder.ImplementationNotPublic,
            declaredHere ?? SpanOfListed(type, OwnerOf(member)),
            declaredHere is null ? NotesAt(DeclaredAtOf(own), owner, own.Name) : [],
            $"{owner}.{own.Name}{parameters}",
            $"{@interface}.{member.Name}{parameters}",
            VisibilityOf(own).Keyword,
            advice);
    }

    /// <summary>
    /// Gets whether the declaration of <paramref name="member"/> has another visibility modifier than that of the member it
    /// overrides, which is reported (see <see cref="CheckOverrideVisibility"/>).
    /// </summary>
    private static bool HasOtherVisibilityThanWritten(MemberSymbol member)
        => Visibility.FindModifier(ModifiersOf(member), member.ContainingType as DeclaredTypeSymbol) is { Kind.Visibility: var written } && written != VisibilityOf(member);

    /// <summary>
    /// Reports that <paramref name="member"/>, one of <paramref name="type"/>, is not marked <c>override</c> though it
    /// overrides <paramref name="inherited"/>, or implements it. One that cannot override it because of its type is
    /// meant to be another member, unless the type must have an override: what it inherits, or another interface member that it
    /// implements with that, has no body. A member of a base class implements those of its interfaces itself.
    /// </summary>
    private void ReportMissingOverride(MemberSymbol member, MemberSymbol inherited, DeclaredTypeSymbol type)
    {
        var isOfInterface = inherited.ContainingType is { IsInterface: true };
        var isImplementation = isOfInterface && type is not InterfaceSymbol;
        var isOverride = IsAbstract(inherited) || isOfInterface && ImplementedBy(member).Any(IsAbstract) || MayHaveTypeOf(member, inherited);
        Diagnostics.Report(
            isImplementation ? DiagnosticDescriptors.Binder.MissingOverrideOfInterfaceMember : DiagnosticDescriptors.Binder.MissingOverride,
            DeclaredAtOf(member)!.Value,
            NotesAt(inherited, type),
            member.Name,
            isOverride ? $"must be marked 'override'{InsteadOfOverride(member, inherited)} because it {(isImplementation ? "implements" : "overrides")}" : "would hide",
            OwnerNameOf(inherited, type),
            isOverride ? "" : "; give it another name");
    }

    private static string InsteadOfOverride(MemberSymbol member, MemberSymbol inherited)
        => ModifierAdvice.InsteadOfOverride(ModifiersOf(member), VisibilityOf(inherited));

    /// <summary>
    /// Gets whether <paramref name="member"/> could override <paramref name="inherited"/> as far as their types tell.
    /// One that is not known yet may fit, and so may one that differs only in whether it can be null, or whose setter is missing or
    /// not visible enough: those are mistakes in an override, and no reason to give the member another name.
    /// </summary>
    private bool MayHaveTypeOf(MemberSymbol member, MemberSymbol inherited)
        => !IsTypeKnown(member) || !IsTypeKnown(inherited) || (comparison.MisfitsOf(member, inherited) & (Misfits.Type | Misfits.SetterType)) == Misfits.None;

    /// <summary>
    /// Checks that <paramref name="member"/>, a method or property of the class or struct <paramref name="type"/> that
    /// overrides none of a base class, fits every interface member that it implements, or reports why not.
    /// </summary>
    /// <returns>Whether nothing is reported. An inferred type is checked when it is inferred.</returns>
    private bool CheckImplementation(MemberSymbol member, IReadOnlyList<Modifier> modifiers, DeclaredTypeSymbol type)
    {
        var implemented = ImplementedBy(member);
        var hasRightVisibility = CheckOverrideVisibility(modifiers, implemented.First(), Visibility.Public, type);
        return CheckTypeAgainst(implemented, member) && hasRightVisibility;
    }

    /// <summary>
    /// Checks that <paramref name="member"/> has the setter and, if it is written, the type that each of
    /// <paramref name="implemented"/> needs, or reports the first that it does not fit. An inferred type is checked when it is
    /// inferred, and that of an override of a member with an inferred type after that (see <see cref="TryCheckOverridesUpTo"/>).
    /// </summary>
    private bool CheckTypeAgainst(IEnumerable<MemberSymbol> implemented, MemberSymbol member)
    {
        if (member is PropertySymbol { HasSetter: false, DeclaringType: { } type } property
            && property.Overridden is not { HasSetter: true }
            && implemented.OfType<ValueMemberSymbol>().FirstOrDefault(other => other.HasSetter && !IsCheckedInBaseClass(property, other)) is { } withSetter)
        {
            ReportMissingSetter(property, withSetter, type);
            return false;
        }

        if (ImplementedBy(member).Any(IsCheckedOnceInferred))
            _overridesOfInferred.TryAdd(member, null);
        if (IsTypeKnown(member))
            return _overridesOfInferred.ContainsKey(member) || FitsImplemented(member, memberTypes.TypeOf(member), Diagnostics);

        _inferredImplementations.Add(member);
        return true;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of <paramref name="member"/>, fits every interface member that it implements,
    /// or reports the first that it does not fit to <paramref name="diagnostics"/>. Those whose own types are not known yet are
    /// compared later. Those that are known are compared with what they override first (see <see cref="TryCheckOverridesUpTo"/>).
    /// </summary>
    private bool FitsImplemented(MemberSymbol member, TypeSymbol type, DiagnosticBag diagnostics)
        => ImplementedBy(member)
            .Where(implemented => TryCheckOverridesUpTo(implemented) && MustFit(member, implemented))
            .All(implemented => CheckOverrideType(member, type, implemented, diagnostics));

    /// <summary>
    /// Gets whether <paramref name="member"/> is reported if its type does not fit <paramref name="implemented"/>, unless that has
    /// been, as one of several that no one member fits, or in a base class.
    /// </summary>
    private bool MustFit(MemberSymbol member, MemberSymbol implemented)
        => !(member.ContainingType is DeclaredTypeSymbol declaring && unknown.IsInConflict(declaring, implemented)) && !IsCheckedInBaseClass(member, implemented);

    /// <summary>
    /// Gets whether <paramref name="member"/> overrides one of a base class that implements <paramref name="implemented"/> or has
    /// been reported because it does not fit: a class that can be created has a member for each one of its interfaces. The
    /// class of <paramref name="member"/> is checked all the same for an interface that it lists again.
    /// </summary>
    private bool IsCheckedInBaseClass(MemberSymbol member, MemberSymbol implemented)
    {
        if (member is not (MethodSymbol { Overridden: not null } or PropertySymbol { Overridden: not null }))
            return false;

        var (type, owner) = ((DeclaredTypeSymbol)member.ContainingType!, implemented.ContainingType!);
        return !type.Interfaces.Any(listed => core.IsSubtype(listed, owner))
            && (types.SelfAndSupertypesOf(type).OfType<ClassSymbol>().Skip(1).Any(inherited => !inherited.IsAbstract && inherited.IsOrImplements(owner))
                || (type as ClassSymbol)?.DotNetBaseClass?.SilkClasses.Any(inherited => !inherited.IsAbstract && inherited.AllInterfaces.Contains(owner)) is true);
    }
}
