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
/// The checks that the members of a class or struct implement those of its interfaces, and that an interface can have its members
/// together with those that it extends.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Reports the .NET interfaces and abstract .NET classes that <paramref name="type"/> lists and that require a member which
    /// Silk cannot declare, or an interface that requires one which is not <c>public</c>, and leaves them out of
    /// its supertypes. A .NET base class or another interface may implement the member.
    /// </summary>
    private void CheckRequiredDotNetMembers(DeclaredTypeSymbol type)
    {
        if (type is ClassSymbol { BaseType: MetadataTypeSymbol baseClass, BaseSpecifier: { } specifier }
            && baseClass.AbstractMembers.FirstOrDefault(static member => member.Obstacle is not null) is { } required)
        {
            ReportUndeclarableMember(type, required.DeclaringType, required.Name, required.Obstacle!, specifier.Type.Span);
            _types.RejectSupertype(type, baseClass);
        }

        foreach (var listed in type.Interfaces.OfType<MetadataTypeSymbol>())
        {
            var undeclarable = listed.ExtendedInterfaces.Prepend(listed)
                .SelectMany(static @interface => @interface.AbstractMembers.Concat(MembersWithoutBodyFrom(@interface)))
                .FirstOrDefault(member => member is { IsAccessible: false } or { Obstacle: not null }
                    && !member.Methods.All(method => !IsAbstractIn(type, method) || IsImplementedByDotNet(type, member, method)));
            if (undeclarable is null)
                continue;

            var span = _types.WhereListed(type, listed).Span;
            if (undeclarable.IsAccessible)
                ReportUndeclarableMember(type, undeclarable.DeclaringType, undeclarable.Name, undeclarable.Obstacle!, span);
            else
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, span, listed.SilkName, DescribeInaccessible(undeclarable.Name));
            _types.RejectSupertype(type, listed);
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
        if (_unknownMembers.IsUnchecked(type, name))
            return;

        var (implementing, owner) = TypeNames.Of(type, declaring);
        _diagnostics.Report(DiagnosticDescriptors.Binder.CannotImplement, span, implementing, $"{owner}.{name}", reason);
    }

    /// <summary>
    /// Reports at <paramref name="span"/> the first of <paramref name="implemented"/>, interface members that
    /// <paramref name="member"/> is like or that it is, that no member of the program can implement. Only one
    /// with a body is left here, since the type cannot have any other (see <see cref="CheckRequiredDotNetMembers"/>).
    /// </summary>
    /// <returns>Whether there is one.</returns>
    private bool ReportUndeclarableDefault(ValueSymbol member, IEnumerable<ValueSymbol> implemented, TextSpan span, DeclaredTypeSymbol type)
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
    private void CheckInterfaces()
    {
        ImmutableArray<InterfaceSymbol> interfaces = [.. _types.InOrder.OfType<InterfaceSymbol>()];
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
        ValueSymbol[] failed = [.. type.Methods.Concat<ValueSymbol>(type.Properties).Where(member => !CheckAgainstInherited(type, member, () => CheckInterfaceMember(member, type)))];
        foreach (var member in failed)
            _unknownMembers.Add(type, member.Name);
    }

    /// <returns>Whether nothing is reported. An inferred type is checked when it is inferred.</returns>
    private bool CheckInterfaceMember(ValueSymbol member, InterfaceSymbol type)
    {
        var span = DeclaredAtOf(member)!.Value;
        var isOverride = IsMarkedOverride(member);
        var overridden = FindMembersToImplement(member, type);
        if (!overridden.IsEmpty)
        {
            // An override of a member that another one hides would hide that one in turn.
            var hidesOther = overridden.Any(hidden => IsHiddenInDotNet(type, hidden)) && ReportHidingMember(type, member, span);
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
        HashSet<ValueSymbol> known = [.. InterfaceMembersOf(type).Where(member => !IsApartInDotNet(type, member, includesOwn: false))];
        List<ValueSymbol> inherited = [.. type.InterfacesOfBaseClass.SelectMany(PublicMembersOf).Where(known.Contains)];
        List<(ValueSymbol First, ValueSymbol Second, NamedTypeSymbol Listed)> conflicts = [];
        foreach (var listed in type.Interfaces)
        {
            ValueSymbol[] members = [.. listed.AllInterfaces.Prepend(listed).SelectMany(PublicMembersOf).Where(known.Contains).Except(inherited)];
            foreach (var member in members)
            {
                if (!IsNotComparable(member))
                {
                    conflicts.AddRange(inherited
                        .Where(other => !IsNotComparable(other) && MemberSignatures.AreLike(other, member) && !CanHaveOneImplementation(other, member) && !AreOfDotNetBase(type, other, member))
                        .Select(other => (other, member, listed)));
                }

                inherited.Add(member);
            }
        }

        var ordered = conflicts
            .OrderBy(conflict => DifferByBoxing(conflict.First, conflict.Second) || DifferByBoxing(conflict.Second, conflict.First));
        foreach (var (first, second, listed) in ordered)
        {
            if (_unknownMembers.IsInConflict(type, second))
                continue;

            _unknownMembers.AddConflict(type, second);
            ReportConflict(type, first, second, _types.WhereListed(type, listed).Span);
        }
    }

    /// <summary>
    /// Reports that no member can implement both <paramref name="first"/> and <paramref name="second"/>, one of an interface,
    /// which <paramref name="type"/> inherits, the second from what it lists at <paramref name="span"/>, unless their name
    /// <see cref="UnknownMembers.IsUnchecked"/>.
    /// </summary>
    private void ReportConflict(DeclaredTypeSymbol type, ValueSymbol first, ValueSymbol second, TextSpan span)
    {
        if (_unknownMembers.IsUnchecked(type, first.Name))
            return;

        var names = new TypeNames([type, OwnerOf(first), OwnerOf(second), TypeOf(first)]);
        ImmutableArray<DiagnosticNote> notes = [.. NoteAt(first), .. NoteAt(second)];
        var (specific, general) = DifferByBoxing(first, second) ? (first, second) : (second, first);
        if (OwnerOf(first) is StructSymbol)
        {
            // Every method that the struct declares has been compared itself, so this one is generated.
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.CannotImplement,
                span,
                notes,
                names.Of(type),
                QualifiedName(second),
                $"its generated method '{first.Name}' returns '{names.Of(TypeOf(first))}'");
        }
        else if (DifferByBoxing(specific, general))
        {
            _diagnostics.Report(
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
            var own = _types.MembersOf(type).LookupLocalValueCandidates(first.Name).FirstOrDefault(member => MemberSignatures.AreSameMember(member, first));
            ValueSymbol[] toImplement = type.InterfacesOfBaseClass.Contains(first.ContainingType) ? [second]
                : own is null ? [first, second]
                : IsTypeInferred(own) ? []
                : CanImplement(own, first) ? [second]
                : CanImplement(own, second) ? [first]
                : [];
            if (first.ContainingType is { IsInterface: true } && toImplement is not [])
                notes = [.. notes, .. NotesOnExplicitMembers(type, toImplement, count: 2, span)];
            _diagnostics.Report(DiagnosticDescriptors.Binder.NoCommonReturnType, span, notes, names.Of(type), QualifiedName(first), QualifiedName(second));
        }

        string QualifiedName(ValueSymbol member) => $"{names.Of(OwnerOf(member))}.{member.Name}";

        ImmutableArray<DiagnosticNote> NoteAt(ValueSymbol member) => NotesAt(DeclaredAtOf(member), names.Of(OwnerOf(member)), member.Name);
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
    private List<ValueSymbol> FindMissingInterfaceMembers(DeclaredTypeSymbol type)
    {
        // The closest base class that can be created was checked itself. It has every member of its interfaces, or was
        // reported for those that it lacks, so its subclasses are not reported for them again.
        var checkedBase = type.CreatableBaseClass;

        // What a member of a class with an error was meant to implement is not missing.
        HashSet<ValueSymbol> implemented =
        [
            .. _types.SelfAndSupertypesOf(type)
                .Where(static declaring => declaring is not InterfaceSymbol)
                .SelectMany(static declaring => declaring.Methods.Concat<ValueSymbol>(declaring.Properties))
                .SelectMany(ImplementedBy),
        ];
        List<ValueSymbol> missing = [];
        List<ValueSymbol> reported = [];
        HashSet<ValueSymbol> overridden = [.. type.AllInterfaces.SelectMany(PublicMembersOf).SelectMany(ImplementedBy)];
        // The members that no type of the program can have are reported with the interface.
        var dotNetBase = (type as ClassSymbol)?.DotNetBaseClass;
        var checkedClass = checkedBase ?? (NamedTypeSymbol?)type.CreatableLibraryClass;
        var checkedInterfaces = checkedClass?.AllInterfaces ?? [];
        // One member is for an interface member and its overrides, and the type of the most specific override mostly says enough.
        // But a property with a setter needs the type of each.
        Dictionary<ValueSymbol, ValueSymbol> unfitting = [];
        foreach (var member in overridden)
        {
            if (FindFittingOnlyOverridesOf(member) is { } own)
                unfitting.Add(member, own);
        }

        // An abstract member of the .NET base class is reported itself.
        List<ValueSymbol> dotNetMembers = checkedBase is null ? [.. dotNetBase?.LeftOutMembers.Where(dotNetBase.StillLeavesOut) ?? []] : [];
        var members = type.AllInterfaces
            .SelectMany(static inherited => PublicMembersOf(inherited).OrderBy(static member => DeclaredAtOf(member)?.Start))
            .Where(member => (unfitting.ContainsKey(member)
                    || (!checkedInterfaces.Contains(member.ContainingType) || LosesBody(member) || LosesImplementation(member) || IsOverriddenOnlyHere(member)) && !overridden.Contains(member) && !ImplementedBy(member).Any(unfitting.ContainsKey))
                && member.DeclarationObstacle is null
                && (checkedBase is null || !IsLeftOutByDotNet(checkedBase, member))
                && (IsKnownTo(type, member) || !IsOfDotNetClass(member))
                && (!_unknownMembers.MayMeanFailed(type, member.Name) || FindImplementationIfListed(type, member) is not null));
        foreach (var member in members)
        {
            // Nothing in the program is meant to implement one that only an interface which the type cannot use declares.
            if (!IsKnownTo(type, member))
            {
                // Only a class of the library can list the interface.
                if ((KeepsUnfitting(member) ? IsLeftBesideKept(member) : IsLeftToSubclasses(dotNetBase!, member))
                    && FindMatchOfOtherKind(type, member) is null)
                {
                    missing.Add(member);
                }

                continue;
            }

            if (LosesImplementation(member))
            {
                if (!_unknownMembers.IsInConflict(type, member))
                    missing.Add(member);
                continue;
            }

            if (InheritsWrongImplementation(type, member) && !_unknownMembers.IsInConflict(type, member))
            {
                // One of the other kind may be meant to implement it. One that the .NET class leaves out is reported itself.
                if (!HasMatchOfOtherKind(member)
                    && !IsReportedOfDotNetClass(member)
                    && (FindMemberLike(type, member) is not { } own || !LacksOverride(own, member)))
                {
                    missing.Add(member);
                }

                continue;
            }

            if (!IsAbstractIn(type, member) && !InheritsMemberLike(type, member) && !RunsInDotNetBase(member) || IsOnlyInInterface(type, member))
                continue;

            if (!unfitting.ContainsKey(member)
                    && (implemented.Contains(member)
                        || IsImplementedByDotNet(type, member) && !IsLeftBesideKept(member) && !DiffersInNothing(member)
                        || FindImplementation(type, member) is not null)
                || _unknownMembers.IsInConflict(type, member)
                || HasMatchOfOtherKind(member)
                || IsReportedForNullInBaseClass(type, member)
                // Once the base class implements what the member overrides, that may be all that is left to do.
                || ImplementedBy(member).Any(overridden => IsReportedInBaseClass(type, overridden))
                || reported.Exists(other => MemberSignatures.AreLike(other, member)))
            {
                continue;
            }

            var inherited = unfitting.GetValueOrDefault(member) ?? FindMemberLike(type, member);
            if (FindFittingMember(type, member) is { } fitting && FindMethodThatNeedsGenericTypes(type, member, fitting) is { Obstacle: { } obstacle } method)
            {
                ReportObstacle(SpanOfListed(type, OwnerOf(member)), method.DeclaringType, fitting.Name, obstacle);
                reported.Add(member);
            }
            else if (inherited is not null
                && OwnObstacleOf(inherited) is null
                && (!CanHaveOneImplementation(inherited, member) || DifferByNullWithSetter(inherited, member))
                // One that the checked class has too changes nothing, unless it is the only one.
                && type.Interfaces.Where(listing => _core.IsSubtype(listing, OwnerOf(member))).OrderBy(checkedInterfaces.Contains).FirstOrDefault() is { } listed)
            {
                ReportConflict(type, inherited, member, _types.WhereListed(type, listed).Span);
                reported.Add(member);
            }
            else
            {
                missing.Add(member);
            }
        }

        if (checkedBase is null)
        {
            List<ValueSymbol> leftOut =
            [
                .. type.InterfacesOfDotNetBase.Except(type.AllInterfaces).SelectMany(PublicMembersOf)
                    .Where(member => IsLeftOutByDotNet(type, member) && !IsTakenOfOtherKind(type, member) && !IsOfDotNetClass(member)),
            ];
            missing.AddRange(leftOut.Except(leftOut.SelectMany(ImplementedBy)));
            ReportReplacedInLibrary(type);
        }

        return missing;

        // An interface of C# that the checked class does not have can take away the body that runs there. None does if
        // the class has a member like it, which comes first: the class has been reported if that one does not implement it.
        bool LosesBody(ValueSymbol member)
            => checkedClass is not null
                && !IsAbstractIn(checkedClass, member)
                && IsAbstractIn(type, member)
                && (!HasMemberLike(checkedClass, member) || IsOnlyInInterface(checkedClass, member));

        // What a class of C# implements a member with may be null, which only an interface of Silk that the checked class lacks rules out.
        bool IsOverriddenOnlyHere(ValueSymbol member)
            => checkedClass is not null
                && dotNetBase?.ClosestOutsideSilk is { } dotNet
                && MayBeNullBesideExplicitOverride(type, dotNet, member)
                && SlotsOf(member).Any(slot => FindOverridingInSilk(checkedClass, slot) is null);

        // A base class can implement a member with a method of .NET that the type, or an abstract class between them, overrides with one
        // that takes no null. The type can still implement the member explicitly, or list the interface again and have the default.
        bool LosesImplementation(ValueSymbol member)
            => dotNetBase is not null
                && SlotsInLibraryOf(member).Any(slot => dotNetBase.FindMatchFor(slot) is { } match
                    && FindUnlikeFor(type, match, slot) is { } unlike
                    && !IsOfOtherLanguage(unlike)
                    && !IsImplementedByDotNet(type, slot)
                    && IsImplementedInBase(slot)
                    && !DefaultsLikeMethods(type).Any(found => found.Slot == slot))
                && FindExplicitImplementation(type, member) is null;

        bool IsImplementedInBase(MetadataMethod slot)
        {
            for (var current = type.BaseClass; current is not null; current = current.BaseClass)
            {
                if (current.AllInterfaces.Contains(slot.DeclaringType) && IsImplementedByDotNet(current, slot))
                    return true;
                if (current == checkedBase || DefaultsLikeMethods(current).Any(found => found.Slot == slot))
                    return false;
            }

            // A bridge or an explicit implementation of a class of Silk runs whatever its base classes have.
            return dotNetBase!.LookupLevels.Types.SelectMany(static level => level)
                .TakeWhile(declaring => !declaring.Assembly.IsSilk || declaring.FindBodyOf(slot) is null)
                .Any(declaring => declaring.Implements(slot));
        }

        bool HasMatchOfOtherKind(ValueSymbol member) => FindSharedMembers(member, type).Any(shared => FindMatchOfOtherKind(type, shared) is not null);

        // Finds the property that is there for a member and its overrides if it fits only these. One that does not fit an override
        // either is reported for that. A .NET class that has the interface has settled what runs for the member, and so has an
        // explicit implementation, beside which the property is unrelated. So has a base class of Silk, but what it
        // implements must fit the overrides that only the type has.
        ValueSymbol? FindFittingOnlyOverridesOf(ValueSymbol member)
        {
            if (FindMemberLike(type, member, kept: []) is not { } own
                || !HasSetter(own)
                || CanImplement(own, member)
                || IsOnlyInInterface(type, member)
                || IsImplementedApartByDotNet(type, member)
                || FindExplicitImplementation(type, member) is not null
                || dotNetBase?.ClosestOutsideSilk?.Supertypes.Types is { } ofDotNet && SlotsOf(member).Any(slot => ofDotNet.Contains(slot.ContainingType)))
            {
                return null;
            }

            ImmutableArray<ValueSymbol> overrides = [.. type.AllInterfaces.SelectMany(PublicMembersOf).Where(other => ImplementedBy(other).Contains(member))];
            if (!overrides.All(other => CanImplement(own, other)))
                return null;

            // The members that only the type has, and not the base class that was checked.
            ImmutableArray<ValueSymbol> added = [.. overrides.Append(member).Where(other => !checkedInterfaces.Contains(other.ContainingType))];
            var kept = FindKeptImplementations(type, member);
            var fits = kept.IsEmpty ? !added.Contains(member) : added.All(other => kept.All(implementing => CanImplement(implementing, other)));
            return fits ? null : own;
        }

        // .NET takes any 'void' method for the member, but one that returns 'Nothing' counts only as itself.
        bool DiffersInNothing(ValueSymbol member)
            => member is MetadataMethod { DeclaringType: var @interface }
                && dotNetBase?.HasSupertype(@interface) is not true
                && FindMemberLike(type, member) is MetadataMethod own
                && (_inference.TypeOf(own) == TypeSymbol.Nothing) != (_inference.TypeOf(member) == TypeSymbol.Nothing);

        bool IsOfDotNetClass(ValueSymbol member) => dotNetMembers.Exists(leftOut => StandsFor(leftOut, member));

        bool IsReportedOfDotNetClass(ValueSymbol member) => dotNetMembers.Exists(leftOut => StandsFor(leftOut, member) && LacksDotNetMember(type, leftOut));

        bool StandsFor(ValueSymbol leftOut, ValueSymbol member) => MemberSignatures.AreLike(member, leftOut) && SaysAtLeast(leftOut, member);

        // An abstract class of a library can leave a member out because what its own base class implements does not fit. .NET runs
        // that, unless a class of the program has a member of its own.
        bool IsLeftBesideKept(ValueSymbol member)
            => dotNetBase is { IsAbstract: true }
                && KeepsUnfitting(member)
                && FindImplementation(type, member) is null
                && !IsReportedOfDotNetClass(member);

        bool KeepsUnfitting(ValueSymbol member) => FindKeptImplementations(type, member).Any(own => !CanImplement(own, member));

        // The .NET base class implements what the member overrides, possibly with a method that no program can name. That one
        // runs instead of a default.
        bool RunsInDotNetBase(ValueSymbol member) => MethodsOf(member).Any(method => method.CalledThrough.Any(overridden
            => overridden is MetadataMethod dotNet && type.HasDotNetInterface(dotNet.DeclaringType) && IsImplementedByDotNet(type, dotNet)));
    }
}
