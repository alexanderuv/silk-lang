using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members that implement one of an interface explicitly, for that interface only (rule 4.10.6), and the interface members
/// that a type does not inherit because of them.
/// </summary>
internal sealed partial class Binder
{
    // The explicit implementations that each type declares, in source order, with the interface before their names. What they
    // implement is known only once every interface has its members.
    private readonly Dictionary<DeclaredTypeSymbol, List<(ValueSymbol Member, InterfaceSymbol Interface)>> _explicitMembersToAdd = [];
    // The members that may implement one that a base class or an interface implements explicitly, which depends on an inferred
    // type.
    private readonly Dictionary<ValueSymbol, UndecidedImplementation> _undecidedImplementations = [];
    // Whether types can be inferred, because everything is declared.
    private bool _canSettleImplementations;

    /// <summary>
    /// Binds <paramref name="syntax"/>, the interface before <paramref name="name"/>, that of a member of
    /// <paramref name="type"/>, or reports why the member cannot implement one of it.
    /// </summary>
    /// <param name="syntax">The interface and the dot after it.</param>
    /// <param name="name">The name of the member.</param>
    /// <param name="modifiers">The modifiers of the member.</param>
    /// <param name="extension">What the member is in a message if it is meant to extend the type before its name.</param>
    /// <param name="type">The type that declares the member.</param>
    /// <returns>
    /// The name of the member with its interface, which is not known after an error, or <see langword="null"/> if it is no
    /// explicit implementation, which has been reported.
    /// </returns>
    private ExplicitTarget? BindExplicitInterface(
        ExplicitInterface syntax, Token name, IReadOnlyList<Modifier> modifiers, string extension, DeclaredTypeSymbol type)
    {
        var member = name.Value as string ?? "";
        var span = syntax.Type.Span;
        var isOverride = modifiers.Any(static modifier => modifier.Kind == ModifierKind.Override);
        var written = WrittenName(syntax.Type);
        var explicitName = new ExplicitName(written, written, member);
        var named = BindType(syntax.Type, _bodyScopes[type]);
        if (named is InterfaceSymbol @interface && type.Interfaces.Any(listed => listed.IsOrImplements(@interface)))
            return new ExplicitTarget(new ExplicitName(written, @interface.FullName, member), @interface);

        // The member may be meant to be one of the type. Its uses report nothing more.
        DeclareFailedMember(type, member);
        if (!isOverride)
        {
            if (named != TypeSymbol.Error)
                ReportUnsupported(TextSpan.FromBounds(span.Start, name.Span.End), extension);
            BindModifiers(modifiers);
            return null;
        }

        if (named == TypeSymbol.Error)
            return new ExplicitTarget(explicitName, Interface: null);

        if (!named.IsInterface)
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitInterfaceExpected, span, written);
        else if (!type.HasUnknownSupertypes)
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitInterfaceNotListed, span, type.Name, written, explicitName.Name);
        return new ExplicitTarget(explicitName, Interface: null);
    }

    private string WrittenName(TypeSyntax type) => type switch
    {
        SimpleTypeSyntax { TypeArguments: null, Name.Value: string name } => name,
        QualifiedTypeSyntax qualified => $"{WrittenName(qualified.Left)}.{WrittenName(qualified.Right)}",
        _ => _source.GetText(type.Span),
    };

    /// <summary>
    /// Declares a method of <paramref name="type"/> that has <paramref name="explicitInterface"/> before its name. Its body is
    /// bound later, also after an error.
    /// </summary>
    private void BindExplicitMethod(FunctionDeclaration declaration, ExplicitInterface explicitInterface, DeclaredTypeSymbol type)
    {
        if (BindExplicitInterface(explicitInterface, declaration.Name, declaration.Modifiers, "An extension function", type) is not { } target)
            return;

        CheckModifiers(declaration.Modifiers, ModifierTarget.Method, type, declaration.Name, target.Name);
        foreach (var constraint in declaration.Constraints)
            ReportUnsupported(constraint.Span, "A constraint on a method");

        var method = (MethodSymbol)BindSignature(declaration, type, target.Name);
        _declaredFunctions.Add(method);
        AddExplicitMember(type, method, target);
    }

    private void AddExplicitMember(DeclaredTypeSymbol type, ValueSymbol member, ExplicitTarget target)
    {
        if (target.Interface is not { } @interface)
        {
            _failedOverrides.Add(member);
            return;
        }

        if (!_explicitMembersToAdd.TryGetValue(type, out var members))
            _explicitMembersToAdd.Add(type, members = []);
        members.Add((member, @interface));
    }

    /// <summary>
    /// Reports that <paramref name="parameter"/>, a property of the primary constructor of <paramref name="type"/>, has
    /// <paramref name="explicitInterface"/> before its name. The constructor has no name for such a parameter that a call
    /// could use.
    /// </summary>
    private void ReportExplicitPropertyInConstructor(PrimaryConstructorParameter parameter, ExplicitInterface explicitInterface, DeclaredTypeSymbol type)
    {
        var name = parameter.Name.Value as string ?? "";
        BindModifiers(parameter.Modifiers);
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.ExplicitPropertyInConstructor, parameter.Name.Span, $"{WrittenName(explicitInterface.Type)}.{name}", type.Name);
        DeclareFailedMember(type, name);
    }

    /// <summary>
    /// Finds the interface members that the explicit implementations of <paramref name="type"/> implement, and adds them to it,
    /// or reports what is wrong with them. The interfaces that it has must have theirs.
    /// </summary>
    private void BindExplicitMembers(DeclaredTypeSymbol type)
    {
        foreach (var (member, @interface) in _explicitMembersToAdd.GetValueOrDefault(type, []))
        {
            if (!BindExplicitMember(member, @interface, type))
                _failedOverrides.Add(member);
        }
    }

    /// <summary>
    /// Links <paramref name="member"/>, an explicit implementation in <paramref name="type"/>, to the member of
    /// <paramref name="interface"/> that it is for, or reports what is wrong with it.
    /// </summary>
    /// <returns>Whether nothing is reported. An inferred type is checked when it is inferred.</returns>
    private bool BindExplicitMember(ValueSymbol member, InterfaceSymbol @interface, DeclaredTypeSymbol type)
    {
        var name = ExplicitNameOf(member)!;
        var span = DeclaredAtOf(member)!.Value;
        ValueSymbol[] named = [.. PublicMembersOf(@interface).Where(other => other.Name == name.Member)];
        if (Array.Find(named, other => AreSameMember(other, member)) is not { } target)
        {
            // One that has been reported may be the one that is meant.
            if (!HasFailedMember(@interface, name.Member) && !HasFailedParameterType(member) && !named.Any(HasFailedParameterType))
            {
                IEnumerable<ValueSymbol> similar = named.Length > 0 ? named : InterfaceMembersOf(@interface, name.Member);
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.ExplicitMemberImplementsNothing, span, [.. similar.SelectMany(other => NotesAt(other, type))], name.Interface, name.Name);
            }

            DeclareFailedMember(type, name.Member);
            return false;
        }

        if (type.ExplicitMembers.FirstOrDefault(other => ImplementedBy(other).Contains(target)) is { } earlier)
        {
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.ImplementedExplicitlyTwice, span, NotesAt(earlier, type), type.Name, earlier.Name);
            return false;
        }

        // One without 'override', which is an error, is linked too, so that nothing more is reported about the two.
        var isValid = IsMarkedOverride(member);
        if (!isValid)
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitMemberMissingOverride, span, NotesAt(target, type), name.Name);

        var implemented = FindSharedMembers(target, type);
        if (member is PropertySymbol property)
        {
            property.Implement([.. implemented.Cast<PropertySymbol>()]);
            if (property is { HasSetter: true, IsSetterUnknown: false }
                && property.Implemented.All(static other => other is { HasSetter: false, IsSetterUnknown: false }))
            {
                var setter = property.Declaration?.Accessors?.Setter?.Keyword.Span ?? span;
                _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitPropertyWithSetter, setter, NotesAt(target, type), name.Name);
                isValid = false;
            }
        }
        else
        {
            var method = (MethodSymbol)member;
            method.Implement([.. implemented.Cast<MethodSymbol>()]);
            isValid &= !ReportDefaultValues(DeclarationOf(method), target, type);
        }

        type.AddExplicitMember(member);
        return isValid & CheckTypeAgainst(implemented, member);
    }

    /// <summary>
    /// Gets <paramref name="member"/>, one of an interface that <paramref name="type"/> has, and all those of its interfaces
    /// that .NET cannot implement apart from it, because one overrides the other or both override the same one. They have the
    /// same name and parameters.
    /// </summary>
    private static ImmutableArray<ValueSymbol> FindSharedMembers(ValueSymbol member, DeclaredTypeSymbol type)
    {
        List<ValueSymbol> others = [.. type.AllInterfaces.SelectMany(PublicMembersOf).Where(other => other != member && other.Name == member.Name)];
        var shared = ImmutableArray.CreateBuilder<ValueSymbol>();
        shared.Add(member);
        for (var i = 0; i < shared.Count; i++)
        {
            var current = shared[i];
            shared.AddRange(others.FindAll(AreShared));
            others.RemoveAll(AreShared);

            bool AreShared(ValueSymbol other) => ImplementedBy(current).Contains(other) || ImplementedBy(other).Contains(current);
        }

        return shared.DrainToImmutable();
    }

    /// <summary>
    /// Finds the explicit implementation that runs for <paramref name="member"/>, one of an interface, in the objects of
    /// <paramref name="type"/>, which then does not have <paramref name="member"/> among its own members: the one that the type
    /// declares, or the one of the closest base class, unless a member of a class in between implements it again, and
    /// otherwise the most specific one of an interface, unless the type has a member of its own that comes before every
    /// default (rule 4.11).
    /// </summary>
    /// <param name="type">The type, which has the interface.</param>
    /// <param name="member">The method or property.</param>
    /// <param name="includesOwn">Whether one that <paramref name="type"/> declares itself counts, which <c>super</c> passes over.</param>
    /// <returns>The implementation, or <see langword="null"/> if none is explicit.</returns>
    private ValueSymbol? FindExplicitImplementation(DeclaredTypeSymbol type, ValueSymbol member, bool includesOwn = true)
    {
        if (_explicitMembersToAdd.Count == 0)
            return null;

        // The class that has one of the interfaces first. Its members implement those of the interface also where it inherits them.
        var shared = FindSharedMembers(member, type);
        var first = type;
        for (var current = type; current is not null && shared.Any(other => current.IsOrImplements((InterfaceSymbol)OwnerOf(other))); current = BaseClassOf(current))
        {
            first = current;
            if (!includesOwn && current == type)
                continue;

            // The one for the member itself comes first. The class may lack the interface that joins two others.
            ValueSymbol[] implementing = [.. MembersOf(current).Where(own => ImplementedBy(own).Any(shared.Contains))];
            if ((Array.Find(implementing, own => ImplementedBy(own).Contains(member)) ?? implementing.FirstOrDefault()) is { } found)
                return IsExplicit(found) ? found : null;
        }

        // One that it declares itself is linked to the member if it implements it.
        return first is not InterfaceSymbol && InheritsMemberLike(first, member) ? null : FindClosestOverrides(type, member).Find(IsExplicit);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class, inherits an explicit implementation from a base class that is not one for
    /// <paramref name="member"/>, a member of an interface which only the class has: its type or its accessors do not fit, or
    /// other members that .NET cannot implement apart from it have another implementation.
    /// </summary>
    private bool InheritsWrongImplementation(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (_explicitMembersToAdd.Count == 0)
            return false;

        ValueSymbol?[] running = [.. FindSharedMembers(member, type).Select(other => FindExplicitImplementation(type, other)).Distinct()];
        return running.OfType<ValueSymbol>().Any(implementation => DeclaringTypeOfMember(implementation) is ClassSymbol declaring && declaring != type)
            && (running.Length > 1 || !Fits(running[0]!, TypeOf(running[0]!), member));
    }

    /// <summary>
    /// Gets the overrides of <paramref name="member"/>, one of an interface, that the other interfaces of <paramref name="type"/>
    /// declare, explicit ones included, without those that another one of them overrides. .NET can run only one.
    /// </summary>
    private static List<ValueSymbol> FindClosestOverrides(DeclaredTypeSymbol type, ValueSymbol member)
    {
        List<ValueSymbol> overrides = [.. type.AllInterfaces.SelectMany(MembersOf).Where(other => ImplementedBy(other).Contains(member))];
        InterfaceSymbol[] declaring = [.. overrides.Select(OwnerOf).Cast<InterfaceSymbol>()];
        overrides.RemoveAll(overridden => declaring.Any(other => other.AllInterfaces.Contains(OwnerOf(overridden))));
        return overrides;
    }

    private static IEnumerable<ValueSymbol> MembersOf(DeclaredTypeSymbol type) => type.Methods.Concat<ValueSymbol>(type.Properties).Concat(type.ExplicitMembers);

    private static bool IsExplicit(ValueSymbol member) => ExplicitNameOf(member) is not null;

    private static ExplicitName? ExplicitNameOf(ValueSymbol member) => member switch
    {
        MethodSymbol method => method.ExplicitName,
        PropertySymbol property => property.ExplicitName,
        _ => null,
    };

    /// <summary>
    /// Gets the interface members that <paramref name="member"/>, a method or property of <paramref name="type"/>, implements
    /// or overrides. Those that the type does not inherit, because they are implemented explicitly, are among them if it lists
    /// their interface again, unless the member does not fit and is there for something else. When that depends on a type
    /// that is inferred, they are found later (see <see cref="SettleImplementations"/>).
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="type">Its type.</param>
    /// <param name="hasOverridden">Whether it overrides a member of a base class.</param>
    /// <param name="canBeAssigned">Whether it can implement a member with a setter.</param>
    private ImmutableArray<ValueSymbol> FindMembersToImplement(ValueSymbol member, DeclaredTypeSymbol type, bool hasOverridden, bool canBeAssigned = true)
    {
        ImmutableArray<ValueSymbol> inherited = [.. InterfaceMembersLike(member, type).Where(other => canBeAssigned || !HasSetter(other))];
        var listedAgain = FindMembersListedAgain(member, type, canBeAssigned);
        if (listedAgain.IsEmpty)
            return inherited;

        var isForOther = hasOverridden || !inherited.IsEmpty || !IsMarkedOverride(member);
        if (!isForOther && listedAgain is [var only])
            return only;
        if (IsTypeKnown(member) && listedAgain.All(static shared => shared.All(IsTypeKnown)))
            return [.. inherited.Union(ChooseMembersListedAgain(member, TypeOf(member), listedAgain, isForOther))];

        _undecidedImplementations.TryAdd(member, new UndecidedImplementation(type, isForOther, canBeAssigned));
        return inherited;
    }

    /// <summary>
    /// Gets the interface members like <paramref name="member"/> that <paramref name="type"/> does not inherit, because a base
    /// class or an interface implements them explicitly, but can implement again, because it lists an interface of them. Those
    /// that .NET cannot implement apart from one another are together.
    /// </summary>
    private ImmutableArray<ImmutableArray<ValueSymbol>> FindMembersListedAgain(ValueSymbol member, DeclaredTypeSymbol type, bool canBeAssigned)
    {
        if (_explicitMembersToAdd.Count == 0)
            return [];

        HashSet<TypeSymbol> listed = [.. type.Interfaces.SelectMany(static listed => listed.AllInterfaces.Prepend(listed))];
        List<ValueSymbol> hidden =
        [
            .. type.AllInterfaces
                .SelectMany(PublicMembersOf)
                .Where(other => other.Name == member.Name
                    && AreSameMember(other, member)
                    && FindExplicitImplementation(type, other) is { } known
                    && DeclaringTypeOfMember(known) != type),
        ];
        var found = ImmutableArray.CreateBuilder<ImmutableArray<ValueSymbol>>();
        while (hidden is [var first, ..])
        {
            var shared = FindSharedMembers(first, type);
            hidden.RemoveAll(shared.Contains);
            if (shared.Any(other => listed.Contains(OwnerOf(other))) && (canBeAssigned || !shared.Any(HasSetter)))
                found.Add([.. shared.OrderByDescending(other => listed.Contains(OwnerOf(other)))]);
        }

        return found.DrainToImmutable();
    }

    /// <summary>
    /// Chooses which of <paramref name="listedAgain"/> the <paramref name="member"/>, whose type is <paramref name="type"/>,
    /// implements: those that it fits, or all if it fits none and is there for nothing else, so that it is reported.
    /// </summary>
    private ImmutableArray<ValueSymbol> ChooseMembersListedAgain(
        ValueSymbol member, TypeSymbol type, ImmutableArray<ImmutableArray<ValueSymbol>> listedAgain, bool isForOther)
    {
        var fitting = listedAgain.RemoveAll(shared => !shared.All(other => ImplementedBy(member).Contains(other) || Fits(member, type, other)));
        return [.. (isForOther || !fitting.IsEmpty ? fitting : listedAgain).SelectMany(static shared => shared)];
    }

    /// <summary>
    /// Finds which interface members the methods and properties implement for which that depends on an inferred type, and
    /// checks what had to wait for it.
    /// </summary>
    private void SettleImplementations()
    {
        _canSettleImplementations = true;
        foreach (var (member, undecided) in _undecidedImplementations.ToArray())
        {
            SettleImplementation(member);
            if (_failedOverrides.Contains(member))
                continue;

            if (undecided.IsWaiting)
            {
                if (undecided.Type is InterfaceSymbol @interface)
                    CheckInterfaceMember(member, @interface);
                else if (member is PropertySymbol property)
                    BindPropertyOverride(property, undecided.Type);
                else if (!CheckOverrideOfInterface((MethodSymbol)member, undecided.Type))
                    _failedOverrides.Add(member);
            }

            if (member is MethodSymbol method)
                CheckDefaultValues(method);
        }
    }

    /// <summary>
    /// Finds the interface members that <paramref name="member"/> implements if that has waited for a type. A call needs them
    /// for their default values.
    /// </summary>
    private void SettleImplementation(ValueSymbol member)
    {
        // One whose type is being inferred is settled at the end of that, and a use of it there is an error.
        if (_canSettleImplementations && _undecidedImplementations.ContainsKey(member) && !_beingInferred.Contains(member))
            SettleImplementation(member, TypeOf(member));
    }

    private void SettleImplementation(ValueSymbol member, TypeSymbol type)
    {
        if (!_undecidedImplementations.Remove(member, out var undecided))
            return;

        var listedAgain = FindMembersListedAgain(member, undecided.Type, undecided.CanBeAssigned);
        foreach (var other in listedAgain.SelectMany(static shared => shared).Where(other => !IsTypeKnown(other) && !_beingInferred.Contains(other)))
            _ = TypeOf(other);

        var chosen = ChooseMembersListedAgain(member, type, listedAgain, undecided.IsForOther);
        if (member is PropertySymbol property)
            property.Implement([.. property.Implemented.Union(chosen.Cast<PropertySymbol>())]);
        else if (member is MethodSymbol method)
            method.Implement([.. method.Implemented.Union(chosen.Cast<MethodSymbol>())]);
    }

    /// <summary>
    /// Gets whether nothing can be checked about <paramref name="member"/>, which overrides no member of a base class, until its
    /// implemented members are settled, because it is not known to implement any.
    /// </summary>
    private bool WaitsForImplementation(ValueSymbol member)
    {
        if (ImplementedBy(member).Any() || !_undecidedImplementations.TryGetValue(member, out var undecided))
            return false;

        undecided.IsWaiting = true;
        return true;
    }

    private static bool IsMarkedOverride(ValueSymbol member) => member is MethodSymbol { IsOverride: true } or PropertySymbol { IsOverride: true };

    /// <summary>
    /// Gets whether <paramref name="member"/>, whose type is <paramref name="type"/>, has the type and the setter that
    /// <paramref name="implemented"/> needs.
    /// </summary>
    private bool Fits(ValueSymbol member, TypeSymbol type, ValueSymbol implemented)
    {
        var expected = TypeOf(implemented);
        return (HasSetter(member) || !HasSetter(implemented))
            && (type == expected
                || type == TypeSymbol.Error
                || expected == TypeSymbol.Error
                || !HasSetter(member) && !HasSetter(implemented) && IsSubtypeForOverride(type, expected));
    }

    /// <summary>
    /// Reports the use at <paramref name="span"/> of a member <paramref name="name"/> on a <paramref name="type"/> that has it
    /// only through an interface, because it is implemented explicitly.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="isSuper">Whether it is used on <c>super</c>.</param>
    /// <param name="isCall">Whether it is called. If two interfaces have a method and a property of the name, that tells which is meant.</param>
    /// <param name="span">Where the program names it.</param>
    /// <param name="site">The use.</param>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportExplicitMember(DeclaredTypeSymbol type, string name, bool isSuper, bool isCall, TextSpan span, UseSite site)
    {
        if (_explicitMembersToAdd.Count == 0)
            return false;

        var includesOwn = !(isSuper && IsIn(type, site.Scope));
        var members = type.AllInterfaces
            .SelectMany(PublicMembersOf)
            .Where(member => member.Name == name && IsVisible(member, site))
            .OrderByDescending(member => member is FunctionSymbol == isCall);
        foreach (var member in members)
        {
            if (FindExplicitImplementation(type, member, includesOwn) is not { } found)
                continue;

            // Which implementation it has may have been reported.
            if (!IsInConflict(type, member))
            {
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.ExplicitMemberUsedOnType, span, NotesAt(found, type), OwnerNameOf(found, type), found.Name, ExplicitNameOf(found)!.Interface);
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, an <c>override</c> of <paramref name="type"/> named at <paramref name="span"/>,
    /// overrides nothing because the interface member of the name is implemented explicitly.
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportOverrideOfExplicit(Symbol member, DeclaredTypeSymbol type, TextSpan span)
    {
        var found = type.AllInterfaces
            .SelectMany(PublicMembersOf)
            .Where(other => other.Name == member.Name)
            .Select(other => FindExplicitImplementation(type, other))
            .FirstOrDefault(static other => other is not null);
        if (found is null)
            return false;

        _diagnostics.Report(DiagnosticDescriptors.Binder.OverridesExplicitImplementation, span, NotesAt(found, type), member.Name, OwnerNameOf(found, type), found.Name);
        return true;
    }

    /// <summary>
    /// Finds what .NET would not match with <paramref name="implementation"/>, the explicit implementation of
    /// <paramref name="member"/> that the objects of the class or struct <paramref name="type"/> run (runtime semantics 10.13).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="member">The interface member.</param>
    /// <param name="implementation">Its implementation, in the type, a base class or an interface.</param>
    /// <param name="forwarders">The methods that call the <c>private</c> implementations from other types, to which one can be added.</param>
    private static IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesToExplicit(
        DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol implementation, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        foreach (var (slot, running) in MethodsToMatch(member, implementation))
        {
            if (running.EnclosingType == type)
            {
                // It has a 'MethodImpl' for the first one itself.
                if (running.ExplicitlyImplemented[0] != slot)
                    yield return (slot, running);
            }
            else if (!running.ExplicitlyImplemented.Contains(slot) || HasVirtualMethodLike(type, slot, DeclaringTypeOfMember(implementation)))
            {
                // .NET would find nothing in a base class that lacks the interface which joins the two members, or would take
                // the public method of the class for the interface member.
                if (!forwarders.TryGetValue(running, out var forwarder))
                {
                    forwarder = MethodSymbol.CreateForwarder(running);
                    forwarders.Add(running, forwarder);
                    running.EnclosingType!.Forwarders = running.EnclosingType.Forwarders.Add((forwarder, running));
                }

                yield return (slot, forwarder);
            }
        }
    }

    /// <summary>
    /// Gets the interfaces whose members .NET matches with those of the class <paramref name="type"/> although neither lists
    /// nor implements them again. If the base class is <c>abstract</c>, .NET looks again for each member that no class
    /// implements, also for one that an interface implements explicitly, and would take a public method of the class for it.
    /// </summary>
    private IEnumerable<InterfaceSymbol> InterfacesMatchedAgain(DeclaredTypeSymbol type)
        => _explicitMembersToAdd.Count == 0 || BaseClassOf(type) is not { IsAbstract: true }
            ? []
            : type.AllInterfaces.Where(inherited => PublicMembersOf(inherited).Any(member => !ImplementedBy(member).Any()
                && FindExplicitImplementation(type, member) is { } implementation
                && OwnerOf(implementation) is InterfaceSymbol
                && MethodsToMatch(member, implementation).Any(pair => HasVirtualMethodLike(type, pair.Member, until: null))));

    /// <summary>
    /// Gets whether <paramref name="type"/> or one of its base classes before <paramref name="until"/> declares a virtual method
    /// that .NET takes for <paramref name="function"/>.
    /// </summary>
    private static bool HasVirtualMethodLike(DeclaredTypeSymbol type, FunctionSymbol function, TypeSymbol? until)
    {
        for (var current = type as ClassSymbol; current is not null && current != until; current = current.BaseType as ClassSymbol)
        {
            if (current.DeclaresVirtualMethodLike(function))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Reports the members that <paramref name="type"/> inherits from its interfaces with several implementations, one of them
    /// explicit, of which none comes before the others, so that the type must implement them itself (rule 4.11).
    /// </summary>
    private void CheckInheritedExplicitMembers(DeclaredTypeSymbol type)
    {
        if (!type.AllInterfaces.Any(static inherited => inherited.ExplicitMembers.Any()))
            return;

        foreach (var member in type.AllInterfaces.SelectMany(PublicMembersOf).Where(static member => !ImplementedBy(member).Any()))
        {
            if (FindClosestOverrides(type, member) is not [var first, .., var second] overrides
                || !overrides.Exists(IsExplicit)
                || FindExplicitImplementation(type, member) is not { } running
                || DeclaringTypeOfMember(running) is not InterfaceSymbol declaring
                || declaring == type
                || IsInConflict(type, member))
            {
                continue;
            }

            DeclareConflict(type, member);
            ReportSeveralImplementations(type, member.Name, first, second);
        }
    }

    /// <summary>
    /// The name of a member that implements one of an interface explicitly, and the interface, or <see langword="null"/> after
    /// an error.
    /// </summary>
    private readonly record struct ExplicitTarget(ExplicitName Name, InterfaceSymbol? Interface);

    /// <summary>
    /// What is known about a member until the interface members that it implements are settled.
    /// </summary>
    /// <param name="type">The type that declares it.</param>
    /// <param name="isForOther">Whether it is there for something else.</param>
    /// <param name="canBeAssigned">Whether it can implement a member with a setter.</param>
    private sealed class UndecidedImplementation(DeclaredTypeSymbol type, bool isForOther, bool canBeAssigned)
    {
        public DeclaredTypeSymbol Type { get; } = type;

        public bool IsForOther { get; } = isForOther;

        public bool CanBeAssigned { get; } = canBeAssigned;

        /// <summary>
        /// Gets or sets whether the checks of the member wait too (see <see cref="WaitsForImplementation"/>).
        /// </summary>
        public bool IsWaiting { get; set; }
    }
}
