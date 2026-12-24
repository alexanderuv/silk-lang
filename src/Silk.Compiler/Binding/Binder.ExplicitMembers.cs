using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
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
        var named = BindType(syntax.Type, _bodyScopes[type]);
        if (named is InterfaceSymbol @interface && type.Interfaces.Any(listed => listed.IsOrImplements(@interface)))
            return new ExplicitTarget(new ExplicitName(TypeNames.Of(type, named).Second, @interface.FullName, member), @interface);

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
        {
            var written = _source.GetText(span);
            return new ExplicitTarget(new ExplicitName(written, written, member), Interface: null);
        }

        var (typeName, interfaceName) = TypeNames.Of(type, named);
        var explicitName = new ExplicitName(interfaceName, interfaceName, member);
        if (!named.IsInterface)
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitInterfaceExpected, span, interfaceName);
        else if (!type.HasUnknownSupertypes)
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitInterfaceNotListed, span, typeName, interfaceName, explicitName.Name);
        return new ExplicitTarget(explicitName, Interface: null);
    }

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
            DiagnosticDescriptors.Binder.ExplicitPropertyInConstructor, parameter.Name.Span, $"{_source.GetText(explicitInterface.Type.Span)}.{name}", type.Name);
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
        var isValid = member is PropertySymbol { IsOverride: true } or MethodSymbol { IsOverride: true };
        if (!isValid)
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitMemberMissingOverride, span, NotesAt(target, type), name.Name);

        var implemented = FindSharedMembers(target, type);
        if (member is PropertySymbol property)
        {
            property.Implement([.. implemented.Cast<PropertySymbol>()]);
            if (property is { HasSetter: true, IsSetterUnknown: false }
                && property.Implemented.All(static other => other is { HasSetter: false, IsSetterUnknown: false } && !other.HasUnknownAccessors))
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

        // The class that has the interface first. Its members implement those of the interface also where it inherits them.
        var first = type;
        for (var current = type; current is not null && current.IsOrImplements((InterfaceSymbol)OwnerOf(member)); current = BaseClassOf(current))
        {
            first = current;
            if ((includesOwn || current != type) && MembersOf(current).FirstOrDefault(own => ImplementedBy(own).Contains(member)) is { } found)
                return IsExplicit(found) ? found : null;
        }

        // One that it declares itself is linked to the member if it implements it.
        return first is not InterfaceSymbol && InheritsMemberLike(first, member) ? null : FindClosestOverrides(type, member).Find(IsExplicit);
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
    /// their interface again, unless the member does not fit and is there for something else.
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="type">Its type.</param>
    /// <param name="hasOverridden">Whether it overrides a member of a base class.</param>
    private ImmutableArray<ValueSymbol> FindMembersToImplement(ValueSymbol member, DeclaredTypeSymbol type, bool hasOverridden)
    {
        ImmutableArray<ValueSymbol> inherited = [.. InterfaceMembersLike(member, type)];
        if (_explicitMembersToAdd.Count == 0)
            return inherited;

        ImmutableArray<ValueSymbol> listedAgain =
        [
            .. type.Interfaces
                .SelectMany(static listed => listed.AllInterfaces.Prepend(listed))
                .Distinct()
                .SelectMany(PublicMembersOf)
                .Where(other => other.Name == member.Name && AreSameMember(other, member) && !inherited.Contains(other))
                .Where(other => FindExplicitImplementation(type, other) is { } known && DeclaringTypeOfMember(known) != type),
        ];
        var fitting = listedAgain.RemoveAll(other => !IsTypeInferred(member) && !IsTypeInferred(other) && !Fits(member, TypeOf(member), other));
        var isForOther = hasOverridden || !inherited.IsEmpty || !fitting.IsEmpty || member is not (PropertySymbol { IsOverride: true } or MethodSymbol { IsOverride: true });
        return [.. inherited, .. isForOther ? fitting : listedAgain];
    }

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
    /// Gets whether <paramref name="member"/>, whose type <paramref name="type"/> has just been inferred or is compared with an
    /// inferred one, leaves <paramref name="implemented"/> to an explicit implementation that its type inherits, as
    /// <see cref="FindMembersToImplement"/> decides for a type that is written. The two are then no longer linked.
    /// </summary>
    private bool IsLeftToExplicitImplementation(ValueSymbol member, TypeSymbol type, ValueSymbol implemented)
    {
        if (_explicitMembersToAdd.Count == 0
            || IsExplicit(member)
            || DeclaringTypeOfMember(member) is not { } declaring
            || !IsImplementedExplicitlyAbove(implemented)
            || Fits(member, type, implemented)
            || OverriddenBy(member) is null && !ImplementedBy(member).Any(other => other != implemented && (IsTypeInferred(other) || Fits(member, type, other) || !IsImplementedExplicitlyAbove(other))))
        {
            return false;
        }

        if (member is PropertySymbol property)
            property.Implement(property.Implemented.Remove((PropertySymbol)implemented));
        else if (member is MethodSymbol method)
            method.Implement(method.Implemented.Remove((MethodSymbol)implemented));
        return true;

        bool IsImplementedExplicitlyAbove(ValueSymbol other) => FindExplicitImplementation(declaring, other, includesOwn: false) is not null;
    }

    /// <summary>
    /// Reports the use at <paramref name="span"/> of a member <paramref name="name"/> on a <paramref name="type"/> that has it
    /// only through an interface, because it is implemented explicitly.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="isSuper">Whether it is used on <c>super</c>.</param>
    /// <param name="span">Where the program names it.</param>
    /// <param name="site">The use.</param>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportExplicitMember(DeclaredTypeSymbol type, string name, bool isSuper, TextSpan span, UseSite site)
    {
        if (_explicitMembersToAdd.Count == 0)
            return false;

        var includesOwn = !(isSuper && IsIn(type, site.Scope));
        foreach (var member in type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => member.Name == name && IsVisible(member, site)))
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
            else if (HasMethodLike(slot))
            {
                // .NET would take the public method of the class for the interface member, because the class lists the interface.
                if (!forwarders.TryGetValue(running, out var forwarder))
                {
                    forwarder = MethodSymbol.CreateForwarder(running);
                    forwarders.Add(running, forwarder);
                    running.EnclosingType!.Forwarders = running.EnclosingType.Forwarders.Add((forwarder, running));
                }

                yield return (slot, forwarder);
            }
        }

        bool HasMethodLike(FunctionSymbol slot)
        {
            for (var current = type as ClassSymbol; current is not null; current = current.BaseType as ClassSymbol)
            {
                if (current == DeclaringTypeOfMember(implementation))
                    return false;
                if (current.DeclaresVirtualMethodLike(slot))
                    return true;
            }

            return false;
        }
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
}
