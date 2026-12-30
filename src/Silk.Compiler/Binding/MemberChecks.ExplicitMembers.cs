using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The checks of the members that implement one of an interface explicitly, and of those that a type declares beside them.
/// </summary>
internal sealed partial class MemberChecks
{
    // The explicit implementations that each type declares, in source order, with the interface before their names. What they
    // implement is known only once every interface has its members.
    private readonly Dictionary<DeclaredTypeSymbol, List<(ValueSymbol Member, NamedTypeSymbol Interface)>> _explicitMembersToAdd = [];
    // The members that are like one which a base class or an interface implements explicitly, which their type can implement
    // again and which they do not implement, with that type. The types of both tell whether that is right.
    private readonly List<(ValueSymbol Member, DeclaredTypeSymbol Type)> _membersBesideExplicit = [];

    public void AddExplicitMember(DeclaredTypeSymbol type, ValueSymbol member, ExplicitTarget target)
    {
        if (target.Interface is not { } @interface)
            return;

        if (!_explicitMembersToAdd.TryGetValue(type, out var members))
            _explicitMembersToAdd.Add(type, members = []);
        members.Add((member, @interface));
    }

    /// <summary>
    /// Finds the interface members that the explicit implementations of <paramref name="type"/> implement, and adds them to it,
    /// or reports what is wrong with them. The interfaces that it has must have theirs.
    /// </summary>
    private void BindExplicitMembers(DeclaredTypeSymbol type)
    {
        List<string> failed = [];
        foreach (var (member, @interface) in _explicitMembersToAdd.GetValueOrDefault(type, []))
        {
            if (!CheckAgainstInherited(type, member, () => BindExplicitMember(member, @interface, type)))
                failed.Add(member.SimpleName);
        }

        foreach (var name in failed)
            unknown.Add(type, name);
    }

    /// <summary>
    /// Links <paramref name="member"/>, an explicit implementation in <paramref name="type"/>, to the member of
    /// <paramref name="interface"/> that it is for, or reports what is wrong with it.
    /// </summary>
    /// <returns>Whether nothing is reported.</returns>
    private bool BindExplicitMember(ValueSymbol member, NamedTypeSymbol @interface, DeclaredTypeSymbol type)
    {
        var name = member.ExplicitName!;
        var span = DeclaredAtOf(member)!.Value;
        ValueSymbol[] named = [.. PublicMembersOf(@interface).Where(other => other.Name == name.Member)];
        if (Array.Find(named, other => MemberSignatures.AreSameMember(other, member)) is not { } target)
        {
            if (@interface is MetadataTypeSymbol dotNet && FindUndeclarableLike(dotNet, name.Member, member) is { } reason)
            {
                ReportUndeclarableMember(type, dotNet, name.Member, reason, span);
            }
            else
            {
                ValueSymbol[] similar = named.Length > 0 ? named : [.. @interface.AllInterfaces.SelectMany(PublicMembersOf).Where(other => other.Name == name.Member)];
                // Of several overloads, one with as many parameters is meant, if there is only one.
                var meant = similar.Length > 1 && member is FunctionSymbol { Parameters.Count: var count }
                    ? Array.FindAll(similar, other => other is FunctionSymbol method && method.Parameters.Count == count)
                    : similar;
                var declared = meant is [var only] ? $"; '{OwnerNameOf(only, type)}' declares '{TokenSpelling.InCode(only.Name)}{ParametersOrTypeInCode(types, only, type)}'" : "";
                Diagnostics.Report(
                    DiagnosticDescriptors.Binder.ExplicitMemberImplementsNothing, span, [.. similar.SelectMany(other => NotesAt(other, type))], name.Interface, name.Name, declared);
            }

            return false;
        }

        if (type.ExplicitMembers.FirstOrDefault(other => ImplementedBy(other).Contains(target)) is { } earlier)
        {
            Diagnostics.Report(
                DiagnosticDescriptors.Binder.ImplementedExplicitlyTwice, span, NotesAt(earlier, type), type.Name, earlier.Name);
            return false;
        }

        if (ReportUndeclarableDefault(target, [target], span, type))
            return false;

        // One without 'override', which is an error, is linked too, so that nothing more is reported about the two.
        var isValid = IsMarkedOverride(member);
        if (!isValid)
            Diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitMemberMissingOverride, span, NotesAt(target, type), name.Name);

        var implemented = FindSharedMembers(target, type);
        if (member is PropertySymbol property)
        {
            property.Implement([.. implemented.Cast<ValueMemberSymbol>()]);
            property.TakeTypeOf((ValueMemberSymbol)target);
            if (property is { TypeSyntax: null, DeclaringType: StructSymbol } && ((ValueMemberSymbol)target).Type is ArrayTypeSymbol)
            {
                // Two of them would be compared by reference.
                Diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, span, "An array property in a struct body");
                isValid = false;
            }

            if (property.HasSetter && property.Implemented.All(static other => !other.HasSetter))
            {
                var setter = property.Declaration?.Accessors?.Setter?.Keyword.Span ?? span;
                Diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitPropertyWithSetter, setter, NotesAt(target, type), name.Name);
                isValid = false;
            }
        }
        else
        {
            var method = (MethodSymbol)member;
            Implement(method, type, implemented, compared: null);
            method.TakeReturnTypeOf((FunctionSymbol)target);
            isValid &= !ReportDefaultValues(DeclarationOf(method), target, type);
        }

        type.AddExplicitMember(member);
        return isValid & CheckTypeAgainst(implemented, member);
    }

    /// <summary>
    /// Finds why no program can implement the member <paramref name="name"/> of <paramref name="interface"/> that
    /// <paramref name="member"/> is meant for although it has no such parameters.
    /// </summary>
    /// <returns>The reason (see <see cref="UndeclarableMember"/>), or <see langword="null"/> if there is no such member.</returns>
    private static string? FindUndeclarableLike(MetadataTypeSymbol @interface, string name, ValueSymbol member)
        => member is FunctionSymbol { Parameters.Count: var count }
            && @interface.Methods
                .Where(method => method.Name == name && method.Parameters.Count == count && (method.IsVirtual || !method.IsStatic))
                .Select(static method => method.DeclarationObstacle)
                .FirstOrDefault(static reason => reason is not null) is { } ofMethod ? ofMethod
            : @interface.FindOtherMember(name) is { Kind: MetadataMemberKind.Event } ? UndeclarableMember.Event
            : null;

    /// <summary>
    /// Gets what a message advises to do about <paramref name="member"/>, one of an interface that <paramref name="type"/> has
    /// and that the message calls <paramref name="name"/>: implement it explicitly. The parameters are shown if
    /// <paramref name="parameters"/> has them.
    /// </summary>
    /// <returns>The advice, or <see langword="null"/> if the type cannot use the interface.</returns>
    private string? AdviceToImplementExplicitly(DeclaredTypeSymbol type, ValueSymbol member, string name, string parameters = "")
        => FindExplicitDeclaration(type, member, parameters) is var (list, code) ? $"{list}implement {name} explicitly, as '{code}'" : null;

    /// <summary>
    /// Finds how <paramref name="type"/> declares an explicit implementation of <paramref name="member"/>, and the advice to list its
    /// interface before that, if it must. The other parameter and the result are those of <see cref="AdviceToImplementExplicitly"/>.
    /// </summary>
    private (string List, string Code)? FindExplicitDeclaration(DeclaredTypeSymbol type, ValueSymbol member, string parameters)
    {
        if (FindNameIn(types, member.ContainingType!, types.BodyOf(type)) is not { } @interface)
            return null;

        var list = "";
        // Only a type that lists the interface can implement a member of it explicitly.
        if (!type.Interfaces.Any(listed => core.IsSubtype(listed, OwnerOf(member))))
        {
            if (FindNameIn(types, member.ContainingType!, types.BodyScopeOf(type.DeclaringType)) is not { } nameInHeader)
                return null;
            list = $"list '{TokenSpelling.InCode(nameInHeader)}' and ";
        }

        // One that implements the property for several members has a setter if any of them has. One with a body in an interface is computed.
        var keyword = member is FunctionSymbol ? "func" : type is InterfaceSymbol || FindSharedMembersWithBase(member, type).Any(HasSetter) ? "var" : "let";
        return (list, $"override {keyword} {TokenSpelling.InCode($"{@interface}.{member.Name}")}{parameters}");
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class, must implement <paramref name="member"/>, a member of an interface which
    /// only the class has, because of what its base classes implement: one explicit implementation whose type or accessors do
    /// not fit, or several for the member and others that .NET cannot implement apart from it, at least one of them explicit. It
    /// must also do so if a base class that is not from Silk implements what the member overrides, and that does not fit.
    /// </summary>
    private bool InheritsWrongImplementation(DeclaredTypeSymbol type, ValueSymbol member)
        => HasExplicitMember(type, member.Name)
            && inheritedMembers.FindClassImplementations(type, FindSharedMembers(member, type), includesInherited: true) switch
            {
                [] => false,
                [var only] => IsExplicit(only) && only.ContainingType != type && !inheritedMembers.FitsAsDeclared(only, member),
                _ => true,
            }
            || inheritedMembers.IsImplementedApartByDotNet(type, member)
            || KeepsWrongImplementationOfDotNet(type, member);

    /// <summary>
    /// Gets whether <paramref name="type"/> keeps members of its .NET base class for what <paramref name="member"/>, one of an
    /// interface, overrides, and these do not implement <paramref name="member"/>, although another public one may fit:
    /// the closest base class that is not from Silk runs one that does not fit for an interface of its own, or classes
    /// of Silk implement members apart that <paramref name="member"/> joins.
    /// </summary>
    private bool KeepsWrongImplementationOfDotNet(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (type is not ClassSymbol { DotNetBaseClass.ClosestOutsideSilk: { } dotNet })
            return false;

        // What runs always fits an override that has the type of the member itself, unless the two differ in null.
        ImmutableArray<(MetadataMethod Method, bool DiffersInNull)> slots =
        [
            .. MethodsOf(member)
                .SelectMany(method => method.CalledThrough.OfType<MetadataMethod>()
                    .Where(slot => dotNet.HasSupertype(slot.DeclaringType) && dotNet.Implements(slot))
                    .Select(slot => (Slot: slot, HasOtherType: memberTypes.TypeOf(slot).DotNetType != memberTypes.TypeOf(method).DotNetType, DiffersInNull: inheritedMembers.DiffersInNull(type, slot, member.ContainingType!, method.IsNeverNull))))
                .Where(static slot => slot.HasOtherType || slot.DiffersInNull)
                .Select(static slot => (slot.Slot, slot.DiffersInNull)),
        ];
        var isApart = inheritedMembers.FindKeptImplementations(type, member).Length > 1;
        var isNull = MayBeNullBesideExplicitOverride(type, dotNet, member);
        if (slots.IsEmpty && !isApart && !isNull)
            return false;

        // One with an error is reported itself, and what implements it is not known.
        var shared = FindSharedMembers(member, type);
        if (shared.Any(other => memberTypes.TypeOf(other) == TypeSymbol.Error)
            || inheritedMembers.FindClassImplementations(type, shared, includesInherited: true).Any(own => IsBelowDotNet(type, own)))
        {
            return false;
        }

        if (isApart || isNull)
            return true;

        ImmutableArray<ValueSymbol> fitting =
        [
            .. inheritedMembers.MembersLike(type, member).Where(own => !IsBelowDotNet(type, own) && IsPublicInstanceMember(own) && inheritedMembers.CanImplement(own, member)),
        ];
        // One that differs in null fits only as a 'T' of a generic class, which is reported as such unless another member hides it.
        return slots.Any(slot => !(slot.DiffersInNull ? fitting.Take(1) : fitting).Any(own => IsRunFor(slot.Method, own)));

        bool IsRunFor(MetadataMethod slot, ValueSymbol own)
            => MethodsToMatch(member, own)
                .Where(pair => pair.Member.CalledThrough.Contains(slot))
                .Any(pair => dotNet.Runs(pair.Implementation, slot));
    }

    /// <summary>
    /// Gets the interface members that <paramref name="member"/>, a method or property of <paramref name="type"/>, implements
    /// or overrides. If it is marked <c>override</c>, those that the type does not inherit, because they are implemented
    /// explicitly, are among them if the type can implement them again (see <see cref="InheritedMembers.FindMembersToImplementAgain"/>), unless the
    /// member is there for something else and does not fit them. Where a type is inferred, it may fit, and is checked once it
    /// is known.
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="type">Its type.</param>
    /// <param name="overridden">The member of a base class that it overrides, if there is one.</param>
    /// <param name="canBeAssigned">Whether it can implement a member with a setter.</param>
    private ImmutableArray<ValueSymbol> FindMembersToImplement(
        ValueSymbol member, DeclaredTypeSymbol type, ValueSymbol? overridden = null, bool canBeAssigned = true)
    {
        ImmutableArray<ValueSymbol> inherited = [.. inheritedMembers.InterfaceMembersLike(member, type).Where(other => canBeAssigned || !HasSetter(other))];
        var again = inheritedMembers.FindMembersToImplementAgain(member, type);
        if (again.IsEmpty)
            return inherited;

        if (!IsMarkedOverride(member))
        {
            _membersBesideExplicit.Add((member, type));
            return inherited;
        }

        var others = overridden is null ? inherited : inherited.Add(overridden);
        var fitting = again.RemoveAll(shared => !shared.All(MayImplement));
        if (others.IsEmpty && fitting.IsEmpty)
            return [.. inherited.Union(again.SelectMany(static shared => shared))];

        if (fitting.Length < again.Length)
            _membersBesideExplicit.Add((member, type));
        // Diagnostics name them in the order of the interfaces, whichever types were known.
        return
        [
            .. inherited.Union(fitting.SelectMany(static shared => shared))
                .OrderBy(other => type.AllInterfaces.TakeWhile(declaring => declaring != other.ContainingType).Count()),
        ];

        bool MayImplement(ValueSymbol hidden)
            => hidden.DeclarationObstacle is null
                && (canBeAssigned || !HasSetter(hidden))
                && (!IsTypeKnown(hidden)
                    || (IsTypeKnown(member) ? inheritedMembers.FitsAsDeclared(member, hidden) : others.All(other => !IsTypeKnown(other) || inheritedMembers.CanHaveOneImplementation(other, hidden))));
    }

    /// <summary>
    /// Reports the members that have the parameters and the type of one that is implemented explicitly, and that their type
    /// would implement again if they were marked <c>override</c>, once the types of all can be inferred. Where a
    /// type has an error, the member may be meant to be apart. Those that the runtime would take for another one are reported
    /// too (see <see cref="ReportTakenForSettled"/>).
    /// </summary>
    public void CheckMembersBesideExplicit()
    {
        foreach (var (member, type) in _membersBesideExplicit.Where(beside => memberTypes.TypeOf(beside.Member) != TypeSymbol.Error && !unknown.IsUnchecked(beside.Type, beside.Member.Name)))
        {
            var again = inheritedMembers.FindMembersToImplementAgain(member, type);
            if (!IsMarkedOverride(member) && again.FirstOrDefault(shared => inheritedMembers.FitsAllOf(member, shared)) is { IsDefault: false } fitting)
                ReportMissingOverride(member, fitting[0], type);
            else
                ReportTakenForSettled(member, type, again);
        }
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, an <c>override</c> of <paramref name="type"/> named at <paramref name="span"/>,
    /// overrides nothing because the interface member of the name is implemented explicitly.
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportOverrideOfExplicit(ValueSymbol member, DeclaredTypeSymbol type, TextSpan span)
    {
        var found = type.AllInterfaces
            .SelectMany(PublicMembersOf)
            .Where(other => other.Name == member.Name)
            .Select(other => inheritedMembers.FindExplicitImplementation(type, other))
            .FirstOrDefault(static other => other is not null);
        if (found is null)
            return false;

        HeldErrorsOf(member).Report(
            DiagnosticDescriptors.Binder.OverridesExplicitImplementation, span, NotesAt(found, type), member.Name, OwnerNameOf(found, type), found.Name);
        return true;
    }

    /// <summary>
    /// Finds the member that <paramref name="type"/> declares and that would implement <paramref name="missing"/>, one of an
    /// interface which the type has only from its base class and leaves out, if it listed the interface. It also
    /// has to fit the members that .NET cannot implement apart from that one. One that lacks <c>override</c> counts, because the
    /// error for that says what is left to do once the interface is listed.
    /// </summary>
    /// <returns>The member, or <see langword="null"/> if there is none or if listing an interface would not be enough.</returns>
    private ValueSymbol? FindImplementationIfListed(DeclaredTypeSymbol type, ValueSymbol missing)
    {
        if (missing.ContainingType is not { IsInterface: true })
            return null;

        var shared = FindSharedMembersWithBase(missing, type);
        return !shared.Any(other => type.Interfaces.Any(listed => core.IsSubtype(listed, OwnerOf(other))))
            && FindInterfaceToList(type, missing, []) is not null
            && inheritedMembers.MembersLike(type, missing).FirstOrDefault() is { } own
            && own.ContainingType == type
            // An override of nothing has failed only because of the interface.
            && (_overridesOfNothing.ContainsKey(own) || !unknown.MayMeanFailed(type, own.Name))
            && VisibilityOf(own) == Visibility.Public
            && shared.All(other => inheritedMembers.CanImplement(own, other))
                ? own
                : null;
    }

    /// <summary>
    /// Finds the interface that <paramref name="type"/> can list to implement <paramref name="member"/>, one that it leaves out,
    /// by its name in the header. It is the same for all members that .NET cannot implement apart from that one, and if possible
    /// it declares one of <paramref name="missing"/>, all that the type leaves out.
    /// </summary>
    private string? FindInterfaceToList(DeclaredTypeSymbol type, ValueSymbol member, List<ValueSymbol> missing)
    {
        var shared = FindSharedMembersWithBase(member, type);
        var header = types.BodyScopeOf(type.DeclaringType);
        return missing.Where(shared.Contains).Concat(shared).Select(other => FindNameIn(types, other.ContainingType!, header)).FirstOrDefault(static name => name is not null);
    }

    /// <summary>
    /// Reports the members that <paramref name="type"/> inherits from its interfaces with several implementations, one of them
    /// explicit, of which none comes before the others, so that the type must implement them itself.
    /// </summary>
    private void CheckInheritedExplicitMembers(DeclaredTypeSymbol type)
    {
        if (!type.AllInterfaces.SelectMany(MembersOf).Any(IsExplicit))
            return;

        foreach (var member in type.AllInterfaces.SelectMany(PublicMembersOf).Where(static member => !ImplementedBy(member).Any()))
        {
            if (FindClosestOverrides(type.AllInterfaces, member) is not [var first, .., var second] overrides
                || !overrides.Exists(IsExplicit)
                || inheritedMembers.FindExplicitImplementation(type, member) is not { } running
                || running.ContainingType is not { IsInterface: true } declaring
                || declaring == type
                || unknown.IsInConflict(type, member)
                || inheritedMembers.IsKeptByDotNet(type, member)
                || OnlyLacksOverride(type, member))
            {
                continue;
            }

            unknown.AddConflict(type, member);
            if (!inheritedMembers.IsReportedInBaseClass(type, member))
                ReportSeveralImplementations(type, member, first, second);
        }
    }

    /// <summary>
    /// Gets a note at <paramref name="span"/> that says how <paramref name="type"/> can have <paramref name="members"/>, of interfaces, beside
    /// what they are in conflict with, <paramref name="count"/> members in all, or none if the type cannot implement them explicitly.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnExplicitMembers(DeclaredTypeSymbol type, IReadOnlyList<ValueSymbol> members, int count, TextSpan span)
    {
        // In an interface, an explicit implementation would be a default for a member that has none.
        if (members.Any(member => member.DeclarationObstacle is not null || type is InterfaceSymbol && IsAbstract(member)))
            return [];

        List<string> declarations = [];
        foreach (var member in members)
        {
            if (FindExplicitDeclaration(type, member, ParametersOrTypeInCode(types, member, type)) is not var (list, code))
                return [];
            if (members.Count == 1)
                return [new(span, $"To have both, {list}implement '{OwnerNameOf(member, type)}.{member.Name}' explicitly, as '{code}'")];
            // An example for each of several interfaces to list would be hard to read.
            if (list is not "")
                return [];
            declarations.Add($"'{code}'");
        }

        return [new(span, $"To have {(count == 2 ? "both" : "all")}, implement them explicitly, as {string.Join(" and ", declarations)}")];
    }

    /// <summary>
    /// The name of a member that implements one of an interface explicitly, and the interface, or <see langword="null"/> after
    /// an error.
    /// </summary>
    public readonly record struct ExplicitTarget(ExplicitName Name, NamedTypeSymbol? Interface);
}
