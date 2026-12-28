using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The interfaces that a type lists, their members, and how the members of a class or struct implement them (rules 4.7.1 and
/// 4.9 to 4.10.5).
/// </summary>
internal sealed partial class Binder
{
    // Where each type lists each of its interfaces.
    private readonly Dictionary<(DeclaredTypeSymbol Type, NamedTypeSymbol Listed), TextSpan> _listedInterfaces = [];
    // The interfaces whose headers are bound or being bound, and whether all of them are bound.
    private readonly HashSet<InterfaceSymbol> _interfacesWithHeader = [];
    private bool _areInterfaceHeadersBound;
    // The methods and properties whose types are inferred and must then fit the interface members that they implement.
    private readonly HashSet<ValueSymbol> _inferredImplementations = [];
    // One of the interface members that cannot be inherited together, by the type that inherits them and has been reported.
    // It stands for all those with its name and parameters.
    private readonly Dictionary<DeclaredTypeSymbol, List<ValueSymbol>> _conflictingMembers = [];
    // The same for the members of .NET interfaces that no program can name, by the interface that declares each and its name.
    private readonly HashSet<(DeclaredTypeSymbol Type, (MetadataTypeSymbol, string) Member)> _conflictingUnnamed = [];

    /// <summary>
    /// Finds the interfaces that every interface of the program extends, and reports what is wrong with them.
    /// </summary>
    private void BindInterfaceHeaders()
    {
        ImmutableArray<InterfaceSymbol> interfaces = [.. _typesInOrder.OfType<InterfaceSymbol>()];
        foreach (var type in interfaces)
            BindHeaderOnce(type);
        _areInterfaceHeadersBound = true;

        var components = StronglyConnectedComponents<InterfaceSymbol>.Find(interfaces, static type => type.Interfaces.OfType<InterfaceSymbol>());
        var cycles = interfaces
            .Select(type => (Type: type, OnCycle: type.Interfaces.RemoveAll(listed => listed is not InterfaceSymbol other || components[other] != components[type])))
            .Where(static cycle => !cycle.OnCycle.IsEmpty)
            .ToList();
        foreach (var (type, onCycle) in cycles)
        {
            ReportBaseTypeCycle(type, _listedInterfaces[(type, onCycle[0])]);
            type.DefineInterfaces(type.Interfaces.RemoveRange(onCycle), listsUnknownTypes: true);
        }

        foreach (var type in interfaces)
        {
            foreach (var extended in type.Interfaces)
                CheckExtendedTypeIsVisible(type, extended, _listedInterfaces[(type, extended)]);
        }
    }

    /// <summary>
    /// Finds the interfaces that <paramref name="type"/> extends, and reports what is wrong with them, unless that has been done
    /// or is being done.
    /// </summary>
    private void BindHeaderOnce(InterfaceSymbol type)
    {
        if (!_interfacesWithHeader.Add(type))
            return;

        // What it inherits is not known before the end.
        type.DefineInterfaces([], listsUnknownTypes: true);
        _headersInProgress.Add(type);
        List<NamedTypeSymbol> listed = [];
        var listsUnknownTypes = false;
        foreach (var specifier in type.Declaration.DelegationSpecifiers)
        {
            if (BindListedType(specifier.Type, type) is { } found)
                ListInterface(found, specifier, type, listed);
            else
                listsUnknownTypes = true;
        }

        type.DefineInterfaces([.. listed], listsUnknownTypes);
        _headersInProgress.RemoveAt(_headersInProgress.Count - 1);
    }

    /// <summary>
    /// Gets the interfaces that <paramref name="type"/> extends, directly or not, and binds the headers that say so first if
    /// that is still to be done. A header can name a type that another interface inherits, so any may be needed first.
    /// </summary>
    private IEnumerable<NamedTypeSymbol> InterfacesExtendedBy(InterfaceSymbol type)
    {
        if (_areInterfaceHeadersBound)
            return type.AllInterfaces;

        if (!_areImportsBound)
        {
            _importNeedsBaseTypes = true;
            return [];
        }

        HashSet<InterfaceSymbol> seen = [type];
        Queue<InterfaceSymbol> pending = new(seen);
        while (pending.TryDequeue(out var next))
        {
            BindHeaderOnce(next);
            foreach (var extended in next.Interfaces.OfType<InterfaceSymbol>().Where(seen.Add))
                pending.Enqueue(extended);
        }

        AskForHeadersOf(seen);
        return type.AllInterfaces;
    }

    /// <summary>
    /// Finds the interfaces that every struct of the program lists, and reports what is wrong with them. A type with a
    /// constructor call cannot be one, and a <c>by</c> is not supported yet.
    /// </summary>
    private void BindStructHeaders()
    {
        foreach (var type in _typesInOrder.OfType<StructSymbol>())
        {
            List<NamedTypeSymbol> listed = [];
            var listsUnknownTypes = false;
            foreach (var specifier in type.Declaration.DelegationSpecifiers)
            {
                var rejected = specifier switch
                {
                    ConstructorDelegation constructor => constructor.OpenParen,
                    InterfaceDelegation @interface => @interface.ByKeyword,
                    _ => null,
                };
                if (rejected is { Span: var span })
                {
                    listsUnknownTypes = true;

                    // A class that it lists is noted as one that it cannot (see 'FindListedType'), but not reported again.
                    var diagnostics = _diagnostics;
                    _diagnostics = new DiagnosticBag();
                    var isInterface = BindListedType(specifier.Type, type) is not null;
                    _diagnostics = diagnostics;
                    if (specifier is ConstructorDelegation)
                        _diagnostics.Report(DiagnosticDescriptors.Binder.StructListsOnlyInterfaces, span, isInterface ? "; remove the parentheses" : "");
                    else
                        ReportUnsupported(span, "Delegation with 'by'");
                }
                else if (BindListedType(specifier.Type, type) is { } found)
                {
                    ListInterface(found, specifier, type, listed);
                }
                else
                {
                    listsUnknownTypes = true;
                }
            }

            type.DefineInterfaces([.. listed], listsUnknownTypes);
        }
    }

    /// <summary>
    /// Adds <paramref name="found"/>, the interface that <paramref name="specifier"/> in the header of
    /// <paramref name="type"/> lists, to <paramref name="listed"/>, or reports what is wrong with listing it there (rule 4.7.1).
    /// </summary>
    private void ListInterface(NamedTypeSymbol found, DelegationSpecifier specifier, DeclaredTypeSymbol type, List<NamedTypeSymbol> listed)
    {
        var span = specifier.Type.Span;
        if (listed.Contains(found))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceListedTwice, span, found.Name);
            return;
        }

        listed.Add(found);
        _listedInterfaces.Add((type, found), span);
        if (specifier is ConstructorDelegation constructor)
            _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceWithParentheses, constructor.OpenParen.Span, found.Name);
        else if (found is MetadataTypeSymbol dotNet)
            ReportUsageNotices(dotNet.UsageNotices, specifier.Type is QualifiedTypeSyntax { Right: var name } ? name.Span : span, found.Name);
    }

    /// <summary>
    /// Reports the .NET interfaces and abstract .NET classes that <paramref name="type"/> lists and that require a member which
    /// Silk cannot declare (rule 10.5.4), or an interface that requires one which is not <c>public</c>, and leaves them out of
    /// its supertypes. A .NET base class or another interface may implement the member.
    /// </summary>
    private void CheckRequiredDotNetMembers(DeclaredTypeSymbol type)
    {
        if (type is ClassSymbol { BaseType: MetadataTypeSymbol baseClass, BaseSpecifier: { } specifier } @class
            && baseClass.AbstractMembers.FirstOrDefault(static member => member.Obstacle is not null) is { } required)
        {
            ReportUndeclarableMember(type, required.DeclaringType, required.Name, required.Obstacle!, specifier.Type.Span);
            AddRejectedSupertype(type, baseClass);
            @class.DefineBaseTypes(TypeSymbol.Error, specifier, type.Interfaces, listsUnknownTypes: true);
        }

        foreach (var listed in type.Interfaces.OfType<MetadataTypeSymbol>())
        {
            var undeclarable = listed.ExtendedInterfaces.Prepend(listed)
                .SelectMany(static @interface => @interface.AbstractMembers.Concat(MembersWithoutBodyFrom(@interface)))
                .FirstOrDefault(member => member is { IsAccessible: false } or { Obstacle: not null }
                    && !member.Methods.All(method => !IsAbstractIn(type, method) || IsImplementedByDotNet(type, member, method)));
            if (undeclarable is null)
                continue;

            var span = _listedInterfaces[(type, listed)];
            if (undeclarable.IsAccessible)
                ReportUndeclarableMember(type, undeclarable.DeclaringType, undeclarable.Name, undeclarable.Obstacle!, span);
            else
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, span, listed.SilkName, ReasonForInaccessible(undeclarable.Name));
            AddRejectedSupertype(type, listed);
            type.DefineInterfaces(type.Interfaces.Remove(listed), listsUnknownTypes: true);
        }

        // The members of other interfaces that an interface leaves without a body, which it may have taken away. The type is only
        // reported later for one that the program can implement.
        static IEnumerable<AbstractMember> MembersWithoutBodyFrom(MetadataTypeSymbol @interface)
            => @interface.ExplicitImplementations
                .Where(static own => own.IsAbstract && FindNamedMember(own.Overridden.DeclaringType, own.Overridden) is null)
                .Select(static own => own.Overridden.DeclaringType.DescribeMemberOf(own.Overridden));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> has <paramref name="other"/>, an interface, from its .NET base class.
    /// </summary>
    private static bool HasDotNetInterface(NamedTypeSymbol type, NamedTypeSymbol? other)
        => other is MetadataTypeSymbol dotNet && type is ClassSymbol { DotNetBaseClass: { } baseClass } && baseClass.Supertypes.Types.Contains(dotNet);

    /// <summary>
    /// Reports at <paramref name="span"/> that no member of <paramref name="type"/> can implement the member
    /// <paramref name="name"/> of <paramref name="declaring"/>, a .NET type, because of <paramref name="reason"/> (see
    /// <see cref="UndeclarableMember"/>), unless the name <see cref="IsUnchecked"/>.
    /// </summary>
    private void ReportUndeclarableMember(DeclaredTypeSymbol type, TypeSymbol declaring, string name, string reason, TextSpan span)
    {
        if (IsUnchecked(type, name))
            return;

        var (implementing, owner) = TypeNames.Of(type, declaring);
        _diagnostics.Report(DiagnosticDescriptors.Binder.CannotImplement, span, implementing, $"{owner}.{name}", reason);
    }

    /// <summary>
    /// Reports at <paramref name="span"/> the first of <paramref name="implemented"/>, interface members that
    /// <paramref name="member"/> is like or that it is, that no member of the program can implement (rule 10.5.4). Only one
    /// with a body is left here, since the type cannot have any other (see <see cref="CheckRequiredDotNetMembers"/>).
    /// </summary>
    /// <returns>Whether there is one.</returns>
    private bool ReportUndeclarableDefault(ValueSymbol member, IEnumerable<ValueSymbol> implemented, TextSpan span, DeclaredTypeSymbol type)
    {
        if (implemented.FirstOrDefault(static other => DeclarationObstacleOf(other) is not null) is not { } undeclarable)
            return false;

        ReportUndeclarableMember(type, OwnerOf(undeclarable), member.Name, DeclarationObstacleOf(undeclarable)!, span);
        return true;
    }

    /// <summary>
    /// Gets why no member of the program can override or implement <paramref name="member"/>, or <see langword="null"/> if one
    /// can as far as the kind and the signature of the member are concerned.
    /// </summary>
    private static string? DeclarationObstacleOf(ValueSymbol member) => member switch
    {
        MetadataMethod method => method.DeclarationObstacle,
        MetadataProperty property => property.DeclarationObstacle,
        _ => null,
    };

    /// <summary>
    /// Gets whether <paramref name="member"/>, one of an interface that <paramref name="type"/> has, has no body in its
    /// interfaces. For a .NET one, another .NET interface that the type has can give it one, or take it away (see
    /// <see cref="UnnamedOverridesOf"/>).
    /// </summary>
    private static bool IsAbstractIn(NamedTypeSymbol type, ValueSymbol member)
    {
        if (member is MetadataProperty { GetMethod: var getter, SetMethod: var setter })
            return getter is not null && IsAbstractIn(type, getter) || setter is not null && IsAbstractIn(type, setter);
        if (member is not MetadataMethod method)
            return IsAbstract(member);

        // Several bodies are reported (see 'CheckBodiesOfDotNet').
        var overrides = OverridesInInterfacesOf(type, method).FindAll(other => HasUnnamedOverrides(type, other.Interface));
        return overrides.Count == 0 ? method.IsAbstract : overrides.TrueForAll(static other => other.IsAbstract);
    }

    /// <summary>
    /// Finds the interfaces of <paramref name="type"/> (see <see cref="InterfacesOf"/>) that override
    /// <paramref name="method"/>, a method or accessor of a .NET interface, with whether each leaves it without a body. One
    /// that another of them extends is not among them.
    /// </summary>
    private static List<(NamedTypeSymbol Interface, bool IsAbstract)> OverridesInInterfacesOf(NamedTypeSymbol type, MetadataMethod method)
    {
        List<(NamedTypeSymbol Interface, bool IsAbstract)> overrides = [];
        foreach (var inherited in InterfacesOf(type))
        {
            if (HasUnnamedOverrides(type, inherited))
            {
                overrides.AddRange(UnnamedOverridesOf(type, inherited).Where(other => other.Overridden == method).Select(other => (inherited, other.IsAbstract)));
            }
            else if (MembersOf(inherited).FirstOrDefault(own => ImplementedBy(own).Any(other => IsOrHasAccessor(other, method))) is { } declared)
            {
                overrides.Add((inherited, IsAbstract(declared)));
            }
        }

        overrides.RemoveAll(own => overrides.Exists(other => other.Interface.AllInterfaces.Contains(own.Interface)));
        return overrides;
    }

    /// <summary>
    /// Gets the interfaces that an object of <paramref name="type"/> has: for a type of the program those of its .NET base class
    /// and then its own, and for one of another assembly those that it has, and itself if it is an interface.
    /// </summary>
    private static IEnumerable<NamedTypeSymbol> InterfacesOf(NamedTypeSymbol type)
        => type is DeclaredTypeSymbol declared ? InterfacesOfDotNetBase(declared).Union(declared.AllInterfaces) : type.IsInterface ? type.AllInterfaces.Prepend(type) : type.AllInterfaces;

    /// <summary>
    /// Gets whether no program can name the overrides of <paramref name="inherited"/>, an interface that
    /// <paramref name="type"/> has. In an interface of a Silk assembly they are members, but a type does not inherit those of an
    /// interface that only its .NET base class has.
    /// </summary>
    private static bool HasUnnamedOverrides(NamedTypeSymbol type, NamedTypeSymbol inherited)
        => inherited is MetadataTypeSymbol dotNet && !(dotNet.IsSilkInterface && (type is not DeclaredTypeSymbol declared || declared.AllInterfaces.Contains(dotNet)));

    /// <summary>
    /// Gets the members of other interfaces to which <paramref name="inherited"/> gives another body, or none, if it
    /// <see cref="HasUnnamedOverrides"/> in <paramref name="type"/>.
    /// </summary>
    private static ImmutableArray<(MetadataMethod Overridden, bool IsAbstract)> UnnamedOverridesOf(NamedTypeSymbol type, NamedTypeSymbol inherited)
        => HasUnnamedOverrides(type, inherited) ? ((MetadataTypeSymbol)inherited).ExplicitImplementations : [];

    /// <summary>
    /// Gets whether <paramref name="member"/> is <paramref name="method"/>, or a .NET property with that accessor.
    /// </summary>
    private static bool IsOrHasAccessor(ValueSymbol member, MetadataMethod method)
        => member == method || member is MetadataProperty { GetMethod: var getter, SetMethod: var setter } && (getter == method || setter == method);

    /// <summary>
    /// Gets the interfaces that the base class of <paramref name="type"/> has, of the program or of another Silk assembly. What
    /// it inherits from them together has been checked there.
    /// </summary>
    private static IEnumerable<NamedTypeSymbol> InterfacesOfBaseClass(DeclaredTypeSymbol type)
        => (BaseClassOf(type) ?? (NamedTypeSymbol?)(type as ClassSymbol)?.DotNetBaseClass)?.AllInterfaces ?? [];

    /// <summary>
    /// Gets the interfaces that <paramref name="type"/> has from its .NET base class.
    /// </summary>
    private static IEnumerable<NamedTypeSymbol> InterfacesOfDotNetBase(NamedTypeSymbol type)
        => type is ClassSymbol { DotNetBaseClass: { } baseClass } ? baseClass.Supertypes.Types.Where(static supertype => supertype.IsInterface) : [];

    /// <summary>
    /// Gets whether the .NET base class of <paramref name="type"/> implements <paramref name="method"/>, a method or accessor
    /// of an interface, whatever types its signature has: as a member of an interface of its own, which can be with a method
    /// that no program can name, or for any other interface with a public virtual method of exactly the same signature that no
    /// closer class hides (see <see cref="MetadataTypeSymbol.FindMatchFor"/>). That one does not implement the method if it says
    /// something else about null than the interface (see <see cref="MetadataTypeSymbol.DiffersInNull(MetadataMethod)"/>), and
    /// neither does one for which .NET runs a method of Silk that does (see <see cref="FindUnlikeFor"/>).
    /// </summary>
    private bool IsImplementedByDotNet(DeclaredTypeSymbol type, MetadataMethod method)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } baseClass })
            return false;

        var hasInterface = baseClass.Supertypes.Types.Contains(method.DeclaringType);
        var match = baseClass.FindMatchFor(method);
        if (hasInterface ? !baseClass.Implements(method) : match is null || baseClass.DiffersInNull(method))
            return false;

        // Nothing overrides an explicit implementation, but an interface of Silk can replace what a public method implements.
        if (match is null || hasInterface && !baseClass.Runs(match, method))
            return !IsReplacedInSilk(type, baseClass, method);

        // An override of what a class of another language has for its own interface is reported itself (see 'CheckOverridesUnlikeInterfaces').
        return FindUnlikeFor(type, match, method) is not { } unlike
            || baseClass.ClosestOutsideSilk?.Supertypes.Types.Contains(method.DeclaringType) is true && !IsOverriddenInSilk(type, method) && !IsOfOtherLanguage(unlike);
    }

    /// <summary>
    /// Gets whether the .NET base class of <paramref name="type"/> implements <paramref name="method"/>, which belongs to
    /// <paramref name="member"/>, one of an interface. If it is not accessible, only a class that has the interface does.
    /// </summary>
    private bool IsImplementedByDotNet(DeclaredTypeSymbol type, AbstractMember member, MetadataMethod method)
        => (member.IsAccessible || HasDotNetInterface(type, member.DeclaringType)) && IsImplementedByDotNet(type, method);

    /// <summary>
    /// Gets whether the .NET base class of <paramref name="type"/> implements <paramref name="member"/>, one of an interface,
    /// and no class of Silk between them has a member like it, which comes first also if it does not fit or is not
    /// <c>public</c> (rule 4.11). One that overrides .NET members in another interface is implemented with them, unless it says
    /// more than they do, also about null, and the .NET base class does not have that interface. A type with an error says no more.
    /// </summary>
    private bool IsImplementedByDotNet(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } baseClass } || MembersLike(type, member).FirstOrDefault() is { } closest && ComesBefore(closest))
            return false;

        var isInterfaceOfBase = HasDotNetInterface(type, member.ContainingType);
        return MethodsOf(member).All(method => method.CalledThrough is { IsEmpty: false } overridden
            ? overridden.All(other => other is MetadataMethod dotNet && (isInterfaceOfBase || method.ReturnType == TypeSymbol.Error || other.ReturnType.DotNetType == method.ReturnType.DotNetType) && IsRunByDotNet(dotNet, method))
            : method is MetadataMethod dotNet && IsRunByDotNet(dotNet, method));

        // One of a class of a library does not if the library has the interface, and so settled what implements it.
        bool ComesBefore(ValueSymbol own)
            => own is MethodSymbol or PropertySymbol
                || IsBelowDotNet(type, own)
                    && SlotsOf(member).Any(slot => !baseClass.AllInterfaces.Contains(slot.ContainingType));

        bool IsRunByDotNet(MetadataMethod called, FunctionSymbol method)
            => IsImplementedByDotNet(type, called)
                && !(method.ReturnType != TypeSymbol.Error && DiffersInNull(type, called, member.ContainingType!, IsNeverNull(method)))
                && !(FindImplementationOf(method) is { } implementation && HidesMatch(type, called, implementation));

        FunctionSymbol? FindImplementationOf(FunctionSymbol method)
            => FindFittingMember(type, member) is { } found ? MethodsToMatch(member, found).FirstOrDefault(pair => pair.Member == method).Implementation : null;
    }

    /// <summary>
    /// Gets whether what .NET runs for <paramref name="called"/>, one of an interface that the .NET base class of
    /// <paramref name="type"/> implements, does not implement a member of <paramref name="promising"/> because of what it says
    /// about null (see <see cref="MetadataTypeSymbol.FindDifferingInNull"/>), and no class of the program overrides it with a method
    /// that is never null. What an override with an error would say is not known.
    /// </summary>
    private bool DiffersInNull(DeclaredTypeSymbol type, MetadataMethod called, NamedTypeSymbol promising, bool isNeverNull)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } baseClass } derived
            || baseClass.FindDifferingInNull(called, promising, isNeverNull) is not { } differing
            || MayMeanFailedMember(type, differing.DeclaringType.FindPropertyWith(differing)?.Name ?? differing.Name))
        {
            return false;
        }

        // An override has the same elements in an array.
        if (differing.AnnotatedValueType.DiffersInElements(called.AnnotatedValueType))
            return true;

        for (var current = derived; current is not null; current = BaseClassOf(current))
        {
            if (current.Methods.Concat(current.Properties.SelectMany(MethodsOf)).FirstOrDefault(own => Overrides(derived, own, differing)) is { } overriding)
                return overriding.ReturnType is NullableTypeSymbol;
        }

        return true;
    }

    /// <summary>
    /// Finds the class that implements <paramref name="member"/>, one of an interface of <paramref name="type"/>, only
    /// explicitly, so that the type does not inherit the member (see <see cref="IsApartInDotNet"/>). It is a class of another
    /// language that the type extends, or one further up.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="member">The method or property.</param>
    /// <param name="includesOwn">Whether a member that <paramref name="type"/> declares itself counts, which <c>super</c> passes over.</param>
    /// <returns>The class, or <see langword="null"/> if there is none.</returns>
    private MetadataTypeSymbol? FindDotNetClassWithExplicit(NamedTypeSymbol type, ValueSymbol member, bool includesOwn = true)
    {
        if (!IsApartInDotNet(type, member, includesOwn))
            return null;

        var slot = SlotsOf(member).First();
        return ClosestOutsideSilk(type)!.LookupLevels.Types.SelectMany(static level => level).FirstOrDefault(IsExplicitIn);

        // A class of Silk also has bridges, to defaults for example, which are no explicit implementations.
        bool IsExplicitIn(MetadataTypeSymbol declaring)
            => declaring.Assembly.IsSilk
                ? declaring.ExplicitMembers.SelectMany(MethodsOf).Any(own => own.ExplicitlyImplemented.Contains(slot))
                : declaring.ExplicitImplementations.Any(own => own.Overridden == slot);
    }

    /// <summary>
    /// Gets whether the closest base class of <paramref name="type"/> that is not from Silk, or the type itself, implements
    /// <paramref name="member"/>, one of an interface, with something that is no member of the type (rule 4.10.3): an explicit
    /// implementation, or a public member that another hides. The type then has no member for it, and a public one like it is
    /// unrelated. An override with a more specific type than that of the implemented member is a member of the type, which must
    /// implement it again.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="member">The method or property.</param>
    /// <param name="includesOwn">Whether a member that <paramref name="type"/> declares itself counts.</param>
    private bool IsApartInDotNet(NamedTypeSymbol type, ValueSymbol member, bool includesOwn = true)
    {
        if (ClosestOutsideSilk(type) is not { IsInterface: false } dotNet
            || !SlotsOf(member).All(slot => slot is MetadataMethod method && dotNet.Implements(method))
            || !dotNet.Supertypes.Types.Contains(member.ContainingType) && HasMoreSpecificTypeThanOverridden())
        {
            return false;
        }

        if (type is not DeclaredTypeSymbol declared)
            return FindMemberLike(type, member) is not { } found || IsUnrelated(found);

        ImmutableArray<ValueSymbol> alike = [.. MembersLike(declared, member, includesOwn)];
        // One of Silk that is not public comes first too, which is reported unless the class is abstract.
        return alike is [var closest, ..] && !IsPublicInstanceMember(closest) && IsBelowDotNet(type, closest)
            ? type is ClassSymbol { IsAbstract: true }
            : alike.FirstOrDefault(IsPublicInstanceMember) is not { } own || IsUnrelated(own);

        // An inferred type is not known before everything is declared that the body can use. It counts as the same until then,
        // and 'CheckMembersBesideInferred' asks again. A type with an error, which has been reported, always counts as the same.
        bool HasMoreSpecificTypeThanOverridden()
            => (_areAllDeclared || IsTypeKnown(member))
                && MethodsOf(member).Any(static method => method.ReturnType != TypeSymbol.Error && method.CalledThrough.Any(slot => slot.ReturnType != method.ReturnType));

        bool IsUnrelated(ValueSymbol own) => IsUnrelatedInDotNet(type, member, own);
    }

    /// <summary>
    /// Gets whether <paramref name="own"/>, a member like <paramref name="member"/> that <paramref name="type"/> has, is a public
    /// one of the closest base class that is not from Silk, or of one further up, which runs another for <paramref name="member"/>
    /// because it has the interface (see <see cref="RunsAnother"/>).
    /// </summary>
    private static bool IsUnrelatedInDotNet(NamedTypeSymbol type, ValueSymbol member, ValueSymbol own)
        => own.ContainingType is MetadataTypeSymbol { IsInterface: false }
            && !IsBelowDotNet(type, own)
            && ClosestOutsideSilk(type) is { } dotNet
            && RunsAnother(dotNet, member, own);

    /// <summary>
    /// Gets whether <paramref name="dotNet"/>, a class that is not from Silk, implements <paramref name="member"/>, one of an
    /// interface of its own, with another member than <paramref name="own"/>, its public one like it. An explicit implementation
    /// that only calls the public one does not count as another.
    /// </summary>
    private static bool RunsAnother(MetadataTypeSymbol dotNet, ValueSymbol member, ValueSymbol own)
        => MethodsToMatch(member, own)
            .SelectMany(static pair => pair.Member.CalledThrough.DefaultIfEmpty(pair.Member).Select(slot => (Slot: slot, pair.Implementation)))
            .Any(pair => pair is { Slot: MetadataMethod slot, Implementation: MetadataMethod method } && dotNet.Implements(slot) && !dotNet.Runs(method, slot));

    /// <summary>
    /// Gets the closest one of <paramref name="type"/> and its base classes that is not from Silk, or <see langword="null"/> if
    /// there is none.
    /// </summary>
    private static MetadataTypeSymbol? ClosestOutsideSilk(NamedTypeSymbol type)
        => (type as MetadataTypeSymbol ?? (type as ClassSymbol)?.DotNetBaseClass)?.ClosestOutsideSilk;

    /// <summary>
    /// Gets whether <paramref name="implementation"/>, a method or accessor that <paramref name="type"/> inherits, hides the one
    /// that .NET would run for <paramref name="called"/>, a method or accessor of an interface. That one has exactly the type
    /// of the interface member for .NET, so the other implements it only where an interface overrides it with a more specific
    /// type, or where the two return arrays that differ in null (see <see cref="IsHiddenByOtherArray"/>).
    /// </summary>
    private static bool HidesMatch(DeclaredTypeSymbol type, MetadataMethod called, FunctionSymbol implementation)
        => implementation is MetadataMethod own
            && type is ClassSymbol { DotNetBaseClass: { } baseClass }
            && !HasDotNetInterface(type, called.DeclaringType)
            && baseClass.FindMatchFor(called) is { } match
            && !baseClass.RunTheSame(own, match);

    /// <summary>
    /// Gets <paramref name="type"/>, the classes of the program that it extends, innermost first, and then every interface
    /// of the program that it has.
    /// </summary>
    private IEnumerable<DeclaredTypeSymbol> SelfAndSupertypesOf(DeclaredTypeSymbol type)
        => HierarchyOf(NamedTypeOf(type)).Select(static declaring => declaring.Type).OfType<DeclaredTypeSymbol>().Concat(type.AllInterfaces.OfType<InterfaceSymbol>());

    /// <summary>
    /// Finds which of the interfaces that <paramref name="type"/> has the member <paramref name="name"/> is one of, for
    /// a type that has none of that name itself or from its base classes (rule 4.10.3). Where several have a property
    /// of the name, it is the one that says the most about the member that implements them all: it has more accessors, or the
    /// most specific type. Where one has a method and another a property, it is the property, because a call finds the
    /// method itself (see <see cref="InterfaceMethodsOf"/>). A property that another interface overrides does not count, and
    /// on <c>super</c>, as <paramref name="isSuper"/> says, one with a body comes before one without; the
    /// interface is then that of the member that the code names (see <see cref="NamedOnSuper"/>).
    /// </summary>
    private NamedTypeSymbol? FindInterfaceWith(NamedTypeSymbol type, string name, bool isSuper, UseSite site)
    {
        var includesOwn = !(isSuper && type is DeclaredTypeSymbol declared && IsIn(declared, site.Scope));
        NamedTypeSymbol? closest = null;
        List<ValueSymbol> members = [.. InheritedFromInterfaces(type, name, includesOwn).Where(member => isSuper || !IsHiddenInDotNet(type, member))];
        var properties = members.FindAll(static member => member is ValueMemberSymbol);
        var effective = WithoutOverridden(properties.Where(property => isSuper || IsVisible(property, site)));
        foreach (var inherited in type.AllInterfaces.Where(CanHaveIt))
        {
            if (FindOwnProperty(inherited, name) is { } property && (isSuper || IsVisible(property, site)) && !effective.Contains(property))
                continue;

            if (closest is null
                || FindOwnProperty(inherited, name) is { } other && (FindOwnProperty(closest, name) is not { } known || SaysMoreThan(other, known)))
            {
                closest = inherited;
            }
        }

        return isSuper && closest is not null && FindOwnProperty(closest, name) is { } running && IsNamedOnSuper(running, site)
            ? NamedOnSuper(running, site).ContainingType
            : closest;

        bool CanHaveIt(NamedTypeSymbol inherited)
            => ((inherited is MetadataTypeSymbol dotNet ? DeclaresInstanceMember(dotNet, name) && IsVisible(dotNet, site.Scope) : DeclaresMember(NamedTypeOf(inherited), name, site))
                    || isSuper && FindOwnProperty(inherited, name) is { } property && IsNamedOnSuper(property, site))
                && (!PublicMembersOf(inherited).Any(member => member.Name == name)
                    || members.Exists(member => OwnerOf(member) == inherited));

        bool SaysMoreThan(ValueMemberSymbol property, ValueMemberSymbol other)
            => isSuper && property.IsAbstract != other.IsAbstract ? other.IsAbstract
                : HasMoreAccessorsOrMoreSpecificType(property, other);
    }

    /// <summary>
    /// Gets whether <paramref name="member"/> says more about the member that implements it than <paramref name="other"/>, a
    /// property of the same name, or a method or indexer that also has the same parameters: it has the accessors of the other
    /// and one more, or the same ones and a type that is more specific, or may be (see <see cref="MayHaveMoreSpecificType"/>).
    /// </summary>
    private bool HasMoreAccessorsOrMoreSpecificType(ValueSymbol member, ValueSymbol other)
        => HasAccessorsOf(member, other)
            && (!HasAccessorsOf(other, member) || HasMoreSpecificType(member, other) || MayHaveMoreSpecificType(member, other));

    /// <summary>
    /// Gets whether one of <paramref name="first"/> and <paramref name="second"/>, two members of interfaces, can only be
    /// read and the other only be assigned, so that a use can mean each (rule 4.9.1).
    /// </summary>
    private static bool HaveNoAccessorInCommon(ValueSymbol first, ValueSymbol second) => !HasAccessorsOf(first, second) && !HasAccessorsOf(second, first);

    /// <summary>
    /// Finds the property <paramref name="name"/> that <paramref name="type"/>, an interface, declares itself. The indexers and
    /// static properties of .NET are none (rule 4.10.3).
    /// </summary>
    private static ValueMemberSymbol? FindOwnProperty(NamedTypeSymbol type, string name)
        => type is MetadataTypeSymbol dotNet
            ? dotNet.Properties.FirstOrDefault(property => property.Name == name)
            : ((DeclaredTypeSymbol)type).FindProperty(name);

    /// <summary>
    /// Gets whether <paramref name="type"/>, a .NET interface, itself declares a public member <paramref name="name"/> that is
    /// used on an object, also one that no program can use. For the static ones, see <see cref="FindInterfaceWithStatic"/>.
    /// </summary>
    private static bool DeclaresInstanceMember(MetadataTypeSymbol type, string name)
        => type.Methods.Any(method => IsNamed(method, name) && !method.IsStatic)
            || type.FindOtherMember(name) is { IsPublic: true, Kind: var kind }
                && (kind == MetadataMemberKind.Event || kind == MetadataMemberKind.PropertyOrField && type.FindValueMember(name) is { IsStatic: false });

    /// <summary>
    /// Gets whether a use in <paramref name="type"/> can mean each of <paramref name="first"/> and <paramref name="second"/>,
    /// two inherited interface members with the same name and parameters, because neither has the type, or the accessors, for
    /// both (rule 4.9.1). Those that have been reported are not ambiguous.
    /// </summary>
    private bool IsAmbiguous(NamedTypeSymbol type, ValueSymbol first, ValueSymbol second)
        => !IsInConflict(type, first) && (HaveAmbiguousTypes(first, second) || HaveNoAccessorInCommon(first, second));

    /// <summary>
    /// Gets whether the type of neither of <paramref name="first"/> and <paramref name="second"/>, two interface members with
    /// the same name and parameters, fits both.
    /// </summary>
    private bool HaveAmbiguousTypes(ValueSymbol first, ValueSymbol second)
    {
        var (one, other) = (TypeOf(first), TypeOf(second));
        if (one == TypeSymbol.Error || other == TypeSymbol.Error || DifferByBoxing(first, second) || DifferByBoxing(second, first))
            return false;

        return !CanHaveOneImplementation(first, second)
            || one != other
                && (HasSetter(first) || HasSetter(second)
                    || !IsSubtypeWithNull(one, other) && !IsSubtypeWithNull(other, one) && !MayDeriveFrom(one, other) && !MayDeriveFrom(other, one));
    }

    /// <summary>
    /// Reports the use at <paramref name="span"/> of <paramref name="property"/> in <paramref name="type"/>, if that inherits
    /// it from an interface and another one from a second interface, and the use can mean each. Nothing is reported if the
    /// two have been, as members that <paramref name="type"/> cannot inherit together, or if the type may inherit one that settles
    /// which is meant (see <see cref="IsUnchecked"/>).
    /// </summary>
    /// <returns>Whether the use can mean each of several properties.</returns>
    private bool ReportAmbiguousProperty(NamedTypeSymbol type, ValueMemberSymbol property, TextSpan span, UseSite site)
    {
        if (IsInConflict(type, property))
            return true;
        if (FindAmbiguousProperty(type, property, site) is not { } other)
            return false;

        if (type is not DeclaredTypeSymbol declared || !IsUnchecked(declared, property.Name))
            ReportAmbiguousMember(property, other, span, site.Scope);
        return true;
    }

    /// <summary>
    /// Finds the property that a use of <paramref name="property"/> in <paramref name="type"/> can mean as well (see
    /// <see cref="ReportAmbiguousProperty"/>), or returns <see langword="null"/> if there is none.
    /// </summary>
    private ValueSymbol? FindAmbiguousProperty(NamedTypeSymbol type, ValueMemberSymbol property, UseSite site)
        => property.ContainingType is { IsInterface: true }
            ? EffectiveMembersOf(type, property.Name, isSuper: false, site).FirstOrDefault(other => other is ValueMemberSymbol && IsAmbiguous(type, property, other))
            : null;

    /// <summary>
    /// Reports that the use at <paramref name="span"/> can mean each of <paramref name="first"/> and
    /// <paramref name="second"/>, members of two interfaces that a type extends. The code is in <paramref name="scope"/>.
    /// </summary>
    private void ReportAmbiguousMember(ValueSymbol first, ValueSymbol second, TextSpan span, Scope scope)
    {
        var (one, other) = (InCode(OwnerOf(first), scope), InCode(OwnerOf(second), scope));
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.AmbiguousInterfaceMember,
            span,
            [.. NotesAt(DeclaredAtOf(first), one, first.Name), .. NotesAt(DeclaredAtOf(second), other, second.Name)],
            (first as MetadataFunction)?.MemberName ?? first.Name,
            one,
            other);
    }

    /// <summary>
    /// Gets whether <paramref name="member"/> has a more specific type than <paramref name="other"/>, as far as both are known.
    /// </summary>
    private bool HasMoreSpecificType(ValueSymbol member, ValueSymbol other)
        => IsTypeKnown(member) && IsTypeKnown(other) && TypeOf(member) != TypeOf(other)
            && (IsSubtypeWithNull(TypeOf(member), TypeOf(other)) || DifferByBoxing(member, other));

    /// <summary>
    /// Gets whether only <paramref name="member"/> can have the more specific type of it and <paramref name="other"/>, because
    /// of a header that has been reported (see <see cref="MayDeriveFrom"/>). Its uses then report nothing about the supertypes that are not known.
    /// </summary>
    private bool MayHaveMoreSpecificType(ValueSymbol member, ValueSymbol other)
        => IsTypeKnown(member)
            && IsTypeKnown(other)
            && MayDeriveFrom(TypeOf(member), TypeOf(other))
            && !MayDeriveFrom(TypeOf(other), TypeOf(member));

    /// <summary>
    /// Gets the methods and properties that <paramref name="type"/> has from its interfaces, without the <c>private</c> ones
    /// and those that are implemented explicitly (see <see cref="IsOnlyInInterface"/>). One of an interface of a
    /// library that the type cannot use is there only if it overrides one that it can use (rule 4.10.3).
    /// </summary>
    private IEnumerable<ValueSymbol> InterfaceMembersOf(NamedTypeSymbol type)
        => type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => IsKnownTo(type, member) && !IsOnlyInInterface(type, member) && !IsKeptFromLibrary(type, member));

    /// <summary>
    /// Gets those of them that are named <paramref name="name"/>. An explicit implementation of <paramref name="type"/> itself
    /// does not count unless <paramref name="includesOwn"/>.
    /// </summary>
    private IEnumerable<ValueSymbol> InterfaceMembersOf(NamedTypeSymbol type, string name, bool includesOwn = true)
        => InterfaceMembersToRun(type, name, includesOwn).Where(member => IsKnownTo(type, member));

    /// <summary>
    /// Gets what <see cref="InterfaceMembersOf(NamedTypeSymbol, string, bool)"/> does, without the members that a use on
    /// <paramref name="type"/> does not mean, because a class of another language, or one further up, implements them
    /// explicitly (see <see cref="IsApartInDotNet"/>). The type can still implement those again.
    /// </summary>
    private IEnumerable<ValueSymbol> InheritedFromInterfaces(NamedTypeSymbol type, string name, bool includesOwn = true)
        => InterfaceMembersOf(type, name, includesOwn).Where(member => !IsApartInDotNet(type, member, includesOwn));

    /// <summary>
    /// Gets what <see cref="InterfaceMembersOf(NamedTypeSymbol, string, bool)"/> does, with all members of the interfaces that
    /// <paramref name="type"/> cannot use. A default can call them.
    /// </summary>
    private IEnumerable<ValueSymbol> InterfaceMembersToRun(NamedTypeSymbol type, string name, bool includesOwn = true)
        => type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => member.Name == name && !IsOnlyInInterface(type, member, includesOwn) && !IsKeptFromLibrary(type, member));

    /// <summary>
    /// Gets whether <paramref name="type"/>, or a base class of it in the program, can use <paramref name="member"/>, one of an
    /// interface that the type has, or one that the member overrides.
    /// </summary>
    private static bool IsKnownTo(NamedTypeSymbol type, ValueSymbol member)
        => ImplementedBy(member).Prepend(member).Any(known => CanUse(type, known.ContainingType))
            || type is DeclaredTypeSymbol declared && BaseClassOf(declared) is { } baseClass && IsKnownTo(baseClass, member);

    /// <summary>
    /// Gets whether <paramref name="type"/> can use <paramref name="other"/>, an interface that it has. For a type of a library,
    /// that is whether any code of the program can.
    /// </summary>
    private static bool CanUse(NamedTypeSymbol type, NamedTypeSymbol? other)
        => type is DeclaredTypeSymbol declared ? other is null || declared.CanUse(other) : other is not MetadataTypeSymbol { IsVisibleToSubclasses: false };

    private static IEnumerable<ValueSymbol> PublicMembersOf(NamedTypeSymbol type)
    {
        if (type is MetadataTypeSymbol dotNet)
            return dotNet.InstanceMembers;

        var declared = (InterfaceSymbol)type;
        return declared.Methods.Where(static method => method.Visibility != Visibility.Private)
            .Concat<ValueSymbol>(declared.Properties.Where(static property => property.Visibility != Visibility.Private));
    }

    /// <summary>
    /// Gets the members of the interfaces that <paramref name="type"/> has with the name of <paramref name="member"/>, one
    /// of its methods or properties, and for a method with its parameters. These are the ones that it implements, or in an
    /// interface overrides.
    /// </summary>
    private IEnumerable<ValueSymbol> InterfaceMembersLike(ValueSymbol member, NamedTypeSymbol type)
        => InterfaceMembersOf(type, member.Name).Where(inherited => AreSameMember(inherited, member));

    /// <summary>
    /// Gets whether <paramref name="first"/> and <paramref name="second"/>, which have the same name or are both indexers, are
    /// two properties, or two methods or indexers with the same parameters. A member is always the same as itself, also a method
    /// that <see cref="HaveSameParameters"/> says is like no other: one with a parameter of unknown type, or a generic one of .NET.
    /// </summary>
    private bool AreSameMember(ValueSymbol first, ValueSymbol second)
        => first == second
            || (first is FunctionSymbol method ? second is FunctionSymbol other && HaveSameParameters(method, other) : second is not FunctionSymbol);

    /// <summary>
    /// Finds what <see cref="FindMemberLike(DeclaredTypeSymbol, ValueSymbol, ImmutableArray{ValueSymbol}?, bool)"/> does, also for a
    /// type of another assembly.
    /// </summary>
    private ValueSymbol? FindMemberLike(NamedTypeSymbol type, ValueSymbol member, ImmutableArray<ValueSymbol>? kept = null)
    {
        if (type is not MetadataTypeSymbol dotNet)
            return type is DeclaredTypeSymbol declared ? FindMemberLike(declared, member, kept) : null;

        IEnumerable<ValueSymbol> named = member is FunctionSymbol method
            ? dotNet.LookupLevels.Types
                .SelectMany(static level => level)
                .SelectMany(static declaring => declaring.Methods.Concat(declaring.ProtectedMethods))
                .Where(own => IsNamed(own, method.Name) && HasParametersOf(own, method, dotNet))
            : dotNet.FindProperties(member.Name);
        ImmutableArray<ValueSymbol> all = [.. named.Where(static own => !IsLeftOut(own))];
        // One of a class of Silk comes first, also if it is not public and so implements nothing (rule 4.11).
        if (all is [var closest, ..] && IsBelowDotNet(dotNet, closest) && !IsPublicInstanceMember(closest))
            return null;

        ImmutableArray<ValueSymbol> alike = [.. all.Where(IsPublicInstanceMember)];
        return alike.IsEmpty ? null : FindDotNetMemberLike(dotNet, member, alike, dotNet, kept);
    }

    /// <summary>
    /// Finds the public instance member that <paramref name="type"/> declares, or inherits from its base classes, with the
    /// name of <paramref name="member"/>, one of an interface, and for a method with its parameters, whatever its type is.
    /// The generated methods of a struct count as declared. Of those of the classes that are not from Silk, it can be one that
    /// another hides (see <see cref="FindDotNetMemberLike"/>).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="member">The interface member.</param>
    /// <param name="kept">
    /// The <see cref="FindKeptImplementations"/>, or <see langword="null"/> if they are not known yet. With none, the result is
    /// the member that the type would have if no base class had the interfaces.
    /// </param>
    /// <param name="includesOwn">Whether one that <paramref name="type"/> declares itself counts.</param>
    private ValueSymbol? FindMemberLike(DeclaredTypeSymbol type, ValueSymbol member, ImmutableArray<ValueSymbol>? kept = null, bool includesOwn = true)
    {
        var alike = MembersLike(type, member, includesOwn);
        var closest = alike.FirstOrDefault();
        var found = closest is MetadataMethod or MetadataProperty && type is ClassSymbol { DotNetBaseClass: { } baseClass }
            ? FindDotNetMemberLike(type, member, [.. alike], baseClass, kept)
            : closest;
        return found is not null && IsPublicInstanceMember(found) ? found : null;
    }

    /// <summary>
    /// Gets whether <see cref="FindMemberLike(NamedTypeSymbol, ValueSymbol, ImmutableArray{ValueSymbol}?)"/> finds a member. If
    /// the closest one is a public instance member, that takes no types, so the type of <paramref name="member"/> can be inferred
    /// from it.
    /// </summary>
    private bool HasPublicMemberLike(NamedTypeSymbol type, ValueSymbol member)
        => type is DeclaredTypeSymbol declared && MembersLike(declared, member).FirstOrDefault() is { } closest && IsPublicInstanceMember(closest)
            || FindMemberLike(type, member) is not null;

    /// <summary>
    /// Finds the member that <see cref="FindMemberLike(DeclaredTypeSymbol, ValueSymbol, ImmutableArray{ValueSymbol}?, bool)"/> passes
    /// over only because it is not <c>public</c>. It wins over the interface member <paramref name="member"/> (rule 4.11), but
    /// cannot implement it (rule 4.9.2).
    /// </summary>
    /// <returns>
    /// The member, or <see langword="null"/> if there is none, or if it is not from Silk and the .NET base class also has a
    /// public one, which does not fit.
    /// </returns>
    private ValueSymbol? FindMemberLikeThatIsNotPublic(DeclaredTypeSymbol type, ValueSymbol member)
    {
        ImmutableArray<ValueSymbol> alike = [.. MembersLike(type, member)];
        return alike is [var closest, ..]
            && VisibilityOf(closest) != Visibility.Public
            && (IsBelowDotNet(type, closest) || !alike.Any(IsPublicInstanceMember))
            ? closest
            : null;
    }

    /// <summary>
    /// Gets the members that <paramref name="type"/> declares, or inherits from its base classes, with the name of
    /// <paramref name="member"/>, one of an interface, and for a method with its parameters, the closest first. The generated
    /// methods of a struct count as declared. Those of the program are not there if the type keeps the implementation of its
    /// .NET base class (see <see cref="IsKeptFromLibrary"/>). Without <paramref name="includesOwn"/>, only those that it
    /// inherits and the generated ones are there.
    /// </summary>
    private IEnumerable<ValueSymbol> MembersLike(DeclaredTypeSymbol type, ValueSymbol member, bool includesOwn = true)
    {
        IEnumerable<ValueSymbol> alike;
        if (member is FunctionSymbol method)
        {
            // The methods of 'Any' that it inherits as well never have the signature of an interface method.
            alike = type.Methods.Where(own => includesOwn && own.Name == method.Name)
                .Concat(GeneratedMethodsOf(type, method.Name))
                .Concat(InheritedMethodsOf(type, method.Name))
                .Where(inherited => CanBeLike(inherited, method, type));
        }
        else
        {
            alike = includesOwn && type.FindProperty(member.Name) is { } declared ? [declared] : PropertiesToInheritOf(type, member.Name);
        }

        return IsKeptFromLibrary(type, member) ? alike.Where(static own => own is MetadataMethod or MetadataProperty) : alike;
    }

    /// <summary>
    /// Gets whether <paramref name="inherited"/>, a method that <paramref name="type"/> has, is like <paramref name="method"/>, one
    /// of an interface: it has the same parameters, and what runs for it takes null where that does (see <see cref="FindUnlikeFor"/>).
    /// </summary>
    private bool CanBeLike(FunctionSymbol inherited, FunctionSymbol method, DeclaredTypeSymbol type)
        => !IsLeftOut(inherited)
            && HasParametersOf(inherited, method, type)
            && (inherited is not MetadataMethod dotNet || FindUnlikeFor(type, dotNet, method) is null);

    /// <summary>
    /// Gets the properties <paramref name="name"/> of the base classes of <paramref name="type"/> that an interface member can
    /// be implemented with, the closest first. Unlike <see cref="InheritedPropertiesOf"/>, those of a .NET class are there also
    /// when another member hides them.
    /// </summary>
    private IEnumerable<ValueMemberSymbol> PropertiesToInheritOf(DeclaredTypeSymbol type, string name)
        => InheritedPropertiesOf(type, name).OfType<PropertySymbol>()
            .Concat<ValueMemberSymbol>(type is ClassSymbol { DotNetBaseClass: { } baseClass } ? baseClass.FindProperties(name).Where(static property => !property.IsLeftOut) : []);

    /// <summary>
    /// Finds which of <paramref name="alike"/>, the methods or properties of <paramref name="baseClass"/> with the name and
    /// parameters of <paramref name="member"/>, one of an interface of <paramref name="type"/>, is the one for it (rule
    /// 4.10.3). It is the closest if that belongs to a class of Silk below every class that is not. Otherwise it is the closest
    /// with exactly the type of <paramref name="member"/>, as in C#, or else the closest with a more specific one. If there is
    /// none, it is the closest. The first of <paramref name="kept"/>, which <see cref="FindKeptImplementations"/> finds if that
    /// is <see langword="null"/>, comes before those of the classes that are not from Silk, whether it fits or not.
    /// </summary>
    private ValueSymbol FindDotNetMemberLike(
        NamedTypeSymbol type, ValueSymbol member, ImmutableArray<ValueSymbol> alike, MetadataTypeSymbol baseClass, ImmutableArray<ValueSymbol>? kept)
    {
        // One of a class of Silk comes first, as in one program. So does a member that overrides all the others. Either is the
        // one whatever the types are. The type of 'member' may be being inferred from it.
        var closest = alike[0];
        if (IsBelowDotNet(type, closest) || alike.All(own => own == closest || IsOverriddenBy(own, closest)))
            return closest;

        if ((kept ?? FindKeptImplementations(type, member)) is [var first, ..])
            return first;

        // An interface can override the member with a more specific type. Both are called through it, so one member implements both.
        var typed = type.AllInterfaces
            .SelectMany(PublicMembersOf)
            .Where(own => ImplementedBy(own).Contains(member))
            .Aggregate(member, (most, own) => HasMoreSpecificType(own, most) ? own : most);

        // One that has the type but may be null, or lacks an accessor, does not leave the member to another.
        var found = alike.FirstOrDefault(own => IsPublicInstanceMember(own)
                && HasTypeOf(own, typed, baseClass)
                && (own is not MetadataProperty property || property.HidesOthersFor((ValueMemberSymbol)typed)))
            ?? alike.FirstOrDefault(own => IsPublicInstanceMember(own) && CanImplement(own, typed));
        return found is null ? closest : alike.First(closer => closer == found || IsOverriddenBy(found, closer));

        bool IsOverriddenBy(ValueSymbol other, ValueSymbol closer)
        {
            if (other is MetadataMethod method)
                return baseClass.RunTheSame(method, (MetadataMethod)closer);

            for (var overridden = (closer as MetadataProperty)?.Overridden; overridden is not null; overridden = overridden.Overridden)
            {
                if (overridden == other)
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Finds the members with which the base classes of <paramref name="type"/> that are from Silk implement
    /// <paramref name="member"/>, one of an interface, and those that .NET cannot implement apart from it, as far as the base
    /// classes have their interfaces. The type keeps them unless it implements the members again, also where another member
    /// fits an interface that only the type has better (rule 4.10.3). Explicit implementations are not among them, and neither
    /// is what a class that is not from Silk has for its own interfaces (see <see cref="KeepsWrongImplementationOfDotNet"/>).
    /// </summary>
    private ImmutableArray<ValueSymbol> FindKeptImplementations(NamedTypeSymbol type, ValueSymbol member)
    {
        Stack<NamedTypeSymbol> baseClasses = [];
        for (var current = SilkBaseClassOf(type); current is not null; current = SilkBaseClassOf(current))
            baseClasses.Push(current);
        if (baseClasses.Count == 0)
            return [];

        var dotNet = ClosestOutsideSilk(type);
        ImmutableArray<ValueSymbol> shared = [.. FindSharedMembers(member, type).Where(other => !IsOfDotNet(other))];

        // From the outermost class in, so that what each one keeps is known already.
        Dictionary<ValueSymbol, ValueSymbol> kept = [];
        foreach (var current in baseClasses)
        {
            HashSet<NamedTypeSymbol> interfaces = [.. current.AllInterfaces];
            // A class that has the interface already implements the member again only with one that it declares.
            var declaresLike = MembersOf(current).Any(own => own.Name == member.Name);
            List<(ValueSymbol Member, ValueSymbol Own)> implemented = [];
            foreach (var other in shared.Where(other => (declaresLike || !kept.ContainsKey(other)) && interfaces.Contains(other.ContainingType!)))
            {
                // That one may not fit, and then implements nothing.
                if (FindMemberLike(current, other, KeptFor(FindSharedMembers(other, current))) is { } own && CanImplement(own, other))
                    implemented.Add((other, own));
            }

            foreach (var (other, own) in implemented)
                kept[other] = own;
        }

        return KeptFor(shared);

        bool IsOfDotNet(ValueSymbol other) => SlotsOf(other).Any(slot => dotNet?.Supertypes.Types.Contains(slot.ContainingType) is true);

        ImmutableArray<ValueSymbol> KeptFor(ImmutableArray<ValueSymbol> members) => [.. members.Select(kept.GetValueOrDefault).OfType<ValueSymbol>().Distinct()];
    }

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method or property of <paramref name="baseClass"/>, has exactly the type of
    /// <paramref name="member"/>, one of an interface. A type that Silk does not have is compared as the runtime does, with the
    /// type arguments of the base classes.
    /// </summary>
    private bool HasTypeOf(ValueSymbol own, ValueSymbol member, MetadataTypeSymbol baseClass)
        => OwnObstacleOf(own) is null
            ? DotNetTypesOf(own, member) is var (actual, expected) && actual == expected
            : baseClass.IdentifyTypeOf(own) == (member.ContainingType is MetadataTypeSymbol dotNet ? dotNet.IdentifyTypeOf(member) : IdentityOf(TypeOf(member)));

    /// <summary>
    /// Gets whether <paramref name="member"/>, one of an interface, says that its value is not null, so that one that may be null
    /// does not implement it. A property without a getter gives no value, and a type with an error, which has been reported, says
    /// nothing.
    /// </summary>
    private static bool IsNeverNull(ValueSymbol member) => member switch
    {
        MetadataMethod method => method.IsNeverNull,
        MetadataProperty property => property.GetMethod is MetadataMethod { IsNeverNull: true },
        _ => TypeOf(member) is not NullableTypeSymbol && TypeOf(member) != TypeSymbol.Error,
    };

    /// <summary>
    /// Gets whether <paramref name="found"/>, one of .NET, says that its value may be null, and <paramref name="member"/>, one of an
    /// interface, that its own is not.
    /// </summary>
    private static bool MayBeNullUnlike(ValueSymbol found, ValueSymbol member)
        => found is MetadataMethod { MayReturnNull: true } or MetadataProperty { MayBeNull: true } && IsNeverNull(member);

    private static bool IsDotNet(ValueSymbol member) => member is MetadataFunction or MetadataValueMember;

    private static bool IsPublicInstanceMember(ValueSymbol member)
        => member is FunctionSymbol { Visibility: Visibility.Public } and not MetadataMethod { IsStatic: true } or ValueMemberSymbol { Visibility: Visibility.Public, IsStatic: false };

    /// <summary>
    /// Finds the member of <paramref name="type"/>, its own or one that it inherits from its base classes, that implements
    /// <paramref name="member"/>, one of an interface (rules 4.9.1 and 4.10).
    /// </summary>
    /// <returns>
    /// The member, or <see langword="null"/> if there is none, if it does not fit, or if it needs generic types (see
    /// <see cref="FindMethodThatNeedsGenericTypes"/>).
    /// </returns>
    private ValueSymbol? FindImplementation(DeclaredTypeSymbol type, ValueSymbol member)
        => FindFittingMember(type, member) is { } found && FindMethodThatNeedsGenericTypes(type, member, found) is null ? found : null;

    /// <summary>
    /// Finds the member that <see cref="FindImplementation"/> does, also one that needs generic types. If the type of that one
    /// is not known because of them, it counts as one that fits.
    /// </summary>
    private ValueSymbol? FindFittingMember(DeclaredTypeSymbol type, ValueSymbol member)
        => FindMemberLike(type, member) is { } found && CanImplement(found, member) ? found : null;

    /// <summary>
    /// Gets whether the type and the accessors of <paramref name="found"/>, a member like <paramref name="member"/>, one of an
    /// interface, allow it to implement that.
    /// </summary>
    private bool CanImplement(ValueSymbol found, ValueSymbol member)
    {
        var fits = (found, member) switch
        {
            _ when DeclarationObstacleOf(member) is not null => false,
            _ when !CanImplement(found) => false,
            _ when MayBeNullUnlike(found, member) => false,
            (MetadataProperty, MetadataProperty) when DifferInSetter(found, member) => false,
            (MetadataProperty { GetMethod: null or { Visibility: not Visibility.Public } }, ValueMemberSymbol { GetMethod: not null }) => false,
            (PropertySymbol own, ValueMemberSymbol { HasSetter: true }) => own is { HasSetter: true, SetterVisibility: Visibility.Public },
            (MetadataProperty dotNet, ValueMemberSymbol { HasSetter: true }) => dotNet.Setter?.Method is { IsProtected: false, IsInitOnly: false } setter && CanImplement(setter),
            _ => true,
        };
        if (!fits)
            return false;

        // An error in either type has been reported, or will be once every body is bound.
        var (actual, expected) = TypesToFit(found, member);
        return actual == expected
            || actual == TypeSymbol.Error
            || expected == TypeSymbol.Error
            || actual == SignatureType.Unrepresentable
            || !HasSetter(member) && IsSubtypeForOverride(actual, expected) && (!HasSetter(found) || OverridesImplementation(found, member));
    }

    /// <summary>
    /// Gets whether the setter of <paramref name="found"/>, a .NET property, does not implement that of <paramref name="member"/>,
    /// one of an interface, because of null (see <see cref="MetadataMethod.DiffersInVariables"/>).
    /// </summary>
    private static bool DifferInSetter(ValueSymbol found, ValueSymbol member)
        => OwnObstacleOf(found) is null
            && (found, member) is (MetadataProperty { Setter.Method: { } own }, MetadataProperty { Setter.Method: { } other })
            && own.DiffersInVariables(other, []);

    /// <summary>
    /// Gets whether <paramref name="found"/>, a .NET property, does not implement <paramref name="member"/>, one of a C#
    /// interface that also has a setter, because only one of their types is nullable, so that no property has the type of both
    /// (rule 4.9.1).
    /// </summary>
    private static bool DifferByNullWithSetter(ValueSymbol found, ValueSymbol member)
        => member is MetadataProperty { HasSetter: true, DeclaringType.Assembly.IsSilk: false }
            && HasSetter(found)
            && TypeOf(found) != TypeOf(member)
            && (found is MetadataProperty { MayBeNull: true } && IsNeverNull(member) || DifferInSetter(found, member));

    /// <summary>
    /// Gets whether <paramref name="found"/>, a property of a class, overrides one that implements <paramref name="member"/>, one
    /// of an interface that the base class has. It then runs for that also if it adds a setter, although no property with a
    /// setter can implement one of another type itself (rule 4.9.1).
    /// </summary>
    private bool OverridesImplementation(ValueSymbol found, ValueSymbol member)
        => (found is MetadataProperty dotNet ? dotNet.Overridden : OverriddenBy(found)) is { } overridden
            && SilkBaseClassOf(found.ContainingType!)?.AllInterfaces.Contains(member.ContainingType) is true
            && CanImplement(overridden, member);

    /// <summary>
    /// Finds the .NET method because of which <paramref name="found"/>, the member of <paramref name="type"/> that fits
    /// <paramref name="member"/>, one of an interface, does not implement it yet: its signature has a generic type or a type
    /// parameter, or the type needs a bridge that would have to name the generic class of the method. For an override in an
    /// interface, the type needs one for each member that it is called through, unless the .NET base class implements the whole
    /// member.
    /// </summary>
    /// <returns>The method or accessor, or <see langword="null"/> if there is none.</returns>
    private MetadataMethod? FindMethodThatNeedsGenericTypes(DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol found)
    {
        return MethodsToMatch(member, found)
            .Where(static pair => pair.Implementation is MetadataMethod { Obstacle: not null })
            .Select(static pair => (pair.Member, Method: (MetadataMethod)pair.Implementation))
            .FirstOrDefault(pair => pair.Method.OwnObstacle is not null
                || pair.Member.CalledThrough.DefaultIfEmpty(pair.Member).Any(called => IsOutOfReach(called, pair.Method)))
            .Method;

        bool IsOutOfReach(FunctionSymbol called, MetadataMethod method)
            => !(called is MetadataMethod dotNet && BelongsToImplementedMember(dotNet))
                && (NeedsBridge(type, called, method)
                    ? FindCalledByBridge(type, called, method) is null
                    : ((ClassSymbol)type).DotNetBaseClass!.HasOtherMethodLike(method));

        // Of a property, .NET must implement every accessor, as for the members that 'DefineBridges' leaves out.
        bool BelongsToImplementedMember(MetadataMethod called)
            => PublicMembersOf(called.DeclaringType).Any(owner => IsOrHasAccessor(owner, called) && IsLeftToDotNet(type, owner));
    }

    /// <summary>
    /// Gets whether nothing but generic types keeps <paramref name="member"/>, if it is one of .NET, from implementing one of an
    /// interface. In a class that is not generic, a member with a generic type in its signature just does not fit.
    /// </summary>
    private static bool CanImplement(ValueSymbol member) => OwnObstacleOf(member) is var obstacle
        && (obstacle is null || obstacle == MemberObstacle.GenericTypes && member.ContainingType is MetadataTypeSymbol { Arity: > 0 });

    private static MemberObstacle? OwnObstacleOf(ValueSymbol? member) => member switch
    {
        MetadataMethod method => method.OwnObstacle,
        MetadataProperty property => property.OwnObstacle,
        _ => null,
    };

    private static bool HasGetter(ValueSymbol member) => member is ValueMemberSymbol { GetMethod: not null } or MetadataIndexer { Property.GetMethod: not null };

    private static bool HasSetter(ValueSymbol member) => member is ValueMemberSymbol { HasSetter: true } or MetadataIndexer { Property.HasSetter: true };

    /// <summary>
    /// Gets <paramref name="member"/> itself if it is a method, or its accessors.
    /// </summary>
    private static IEnumerable<FunctionSymbol> MethodsOf(ValueSymbol member) => member switch
    {
        MetadataIndexer { Property: var property } => MethodsOf(property),
        ValueMemberSymbol { GetMethod: var getter, SetMethod: var setter } => new[] { getter, setter }.OfType<FunctionSymbol>(),
        _ => [(FunctionSymbol)member],
    };

    /// <summary>
    /// Gets the member of a class or struct that <paramref name="member"/>, one of an interface, is implemented by, as the
    /// pairs of methods that .NET matches: the methods themselves, or the accessors of the properties.
    /// </summary>
    private static IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> MethodsToMatch(ValueSymbol member, ValueSymbol implementation)
    {
        if (member is FunctionSymbol method)
            return [(method, (FunctionSymbol)implementation)];

        var (property, own) = ((ValueMemberSymbol)member, (ValueMemberSymbol)implementation);
        return new[] { (Member: property.GetMethod, Implementation: own.GetMethod), (Member: property.SetMethod, Implementation: own.SetMethod) }
            .Where(static pair => pair is { Member: not null, Implementation: not null })
            .Select(static pair => (pair.Member!, pair.Implementation!));
    }

    /// <summary>
    /// Finds the interface members that .NET would not match with the members of each class or struct that implement them,
    /// once the type of every member is known: .NET finds only a virtual method with exactly the same signature, in the
    /// closest class that has one, and none in a base class for an interface that the .NET base class has too (runtime
    /// semantics 10.13). In an interface, it has a method apart for everything that is overridden. Others keep .NET from
    /// matching a member that implements nothing (see <see cref="BridgesToDefaultsOfDotNetBase"/> and
    /// <see cref="BridgesPastMethodsLikeDefaults"/>).
    /// </summary>
    private void DefineBridges()
    {
        Dictionary<FunctionSymbol, MethodSymbol> forwarders = [];
        foreach (var type in _typesInOrder.OfType<InterfaceSymbol>())
        {
            var accessors = type.AllProperties.SelectMany(static property => new[] { property.Getter, property.Setter }).OfType<AccessorSymbol>();
            type.Bridges =
            [
                .. type.Methods.Concat(type.ExplicitMethods).Concat<FunctionSymbol>(accessors)
                    .SelectMany(static own => own.CalledThrough.Concat(own.ExplicitlyImplemented.Skip(1)).Select(overridden => (overridden, own))),
            ];
        }

        // Another assembly may need one, and finds the explicit implementations of an interface by them.
        foreach (var type in _typesInOrder.Where(static type => type is InterfaceSymbol or ClassSymbol { CanBeExtended: true }))
        {
            foreach (var own in type.ExplicitMembers.SelectMany(MethodsOf).Where(static own => !own.ExplicitlyImplemented.IsEmpty))
                _ = ForwarderTo(own, forwarders);
        }

        // What a member with an error is meant for may not be known.
        var hasErrors = _programDiagnostics.HasErrors;
        foreach (var type in _typesInOrder.Where(static type => type is not InterfaceSymbol))
        {
            if (type is ClassSymbol @class)
                @class.InterfacesLeftToLibrary = FindInterfacesLeftToLibrary(@class);
            ImmutableArray<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges =
            [
                .. type.ReimplementedInterfaces
                    .Union(InterfacesMatchedAgain(type))
                    .SelectMany(PublicMembersOf)
                    // An abstract class leaves out what another of its interfaces overrides with a type that is too specific. One that
                    // may be null keeps its bridge for the subclasses in C#, unless the abstract member can override it.
                    .Where(member => type is not ClassSymbol { IsAbstract: true }
                        || (FindExplicitImplementation(type, member) ?? FindImplementation(type, member)) is not { } running
                        || FindSharedMembers(member, type).All(shared => Fits(running, shared) && !(MayBeNullUnlike(running, shared) && IsOverridable(running)) || CanImplement(running, shared)))
                    .SelectMany(member => FindExplicitImplementation(type, member) is { } known
                        // An abstract class can leave a member to its subclasses because the implementation does not fit.
                        ? Fits(known, member) ? BridgesToExplicit(type, member, known, forwarders) : []
                        : !IsLeftToDotNet(type, member) && FindImplementation(type, member) is { } implementation ? BridgesTo(type, member, implementation)
                        : BridgesToKept(type, member)),
                .. BridgesToDefaultsOfDotNetBase(type),
            ];
            // An explicit implementation in an interface has its bridge already.
            bridges = [.. bridges, .. BridgesPastMethodsLikeDefaults(type, forwarders).ExceptBy(bridges.Select(static bridge => bridge.Member), static bridge => bridge.Member)];
            // No other assembly can call a method of an interface that it cannot use, but .NET lets it implement one.
            type.Bridges = [.. bridges.Where(bridge => CanUse(type, bridge.Implementation.ContainingType))];
            if (!hasErrors && bridges.Except(type.Bridges).Select(static bridge => bridge.Member).FirstOrDefault(member => CanUse(type, member.ContainingType)) is { } needed)
                ReportNeedForHidden(type, needed);
        }

        DefineLeftOutMembers(forwarders);
        DefineHiddenBridges(forwarders);

        bool IsOverridable(ValueSymbol running)
            => running is FunctionSymbol method ? FindReasonNotToOverride(method) is null : CanBeOverridden((ValueMemberSymbol)running);
    }

    private void ReportNeedForHidden(DeclaredTypeSymbol type, FunctionSymbol needed)
        => ReportUnsupported(type.Declaration.Name.Span, $"Having '{(IsAccessor(needed) ? needed.Name[4..] : needed.Name)}' in '{type.Name}' beside the one of an interface that it cannot use");

    /// <summary>
    /// Finds what .NET would not match with <paramref name="implementation"/>, the public member of the class or struct
    /// <paramref name="type"/> that implements <paramref name="member"/>, one of an interface. Where a base class runs an
    /// implementation for that interface only, .NET would keep that one unless the type declares the public member itself.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesTo(DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol implementation)
        => MethodsToMatch(member, implementation)
            .Where(pair => NeedsBridge(type, pair.Member, pair.Implementation)
                || pair.Member.CalledThrough.IsEmpty
                && implementation.ContainingType != type
                && BaseClassOf(type) is { } baseClass
                && baseClass.IsOrImplements(member.ContainingType!)
                && IsOnlyInInterface(baseClass, member))
            .Select(pair => (pair.Member, FindCalledByBridge(type, pair.Member, pair.Implementation)
                ?? throw new UnreachableException($"A bridge can call '{pair.Implementation.Name}'.")));

    /// <summary>
    /// Finds what .NET would match with a member of <paramref name="type"/> that does not fit <paramref name="member"/>, one of
    /// an interface, although a base class of Silk implements that with another, which the type keeps (rule 4.10.3): the two
    /// return arrays that differ in null, so for .NET they have the same type (rule 10.1.4).
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesToKept(DeclaredTypeSymbol type, ValueSymbol member)
        => FindMemberLike(type, member) is { } own
            && TypeOf(own).DotNetType is ArrayTypeSymbol actual
            && TypeOf(member).DotNetType is ArrayTypeSymbol expected
            && !expected.Accepts(actual)
            && FindKeptImplementations(type, member) is [var kept]
            ? MethodsToMatch(member, kept)
                .Where(pair => pair.Member.CalledThrough.IsEmpty && HasVirtualMethodLike(type, pair.Member, until: null))
                .Select(pair => (pair.Member, Implementation: FindCalledByBridge(type, pair.Member, pair.Implementation)))
                .Where(static pair => pair.Implementation is not null)
                .Select(static pair => (pair.Member, pair.Implementation!))
            : [];

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class or struct, needs a bridge because .NET would not match
    /// <paramref name="member"/>, a method or accessor of an interface, with <paramref name="implementation"/> (see
    /// <see cref="DefineBridges"/>). An override in an interface is called through what it overrides, which is matched itself.
    /// </summary>
    private bool NeedsBridge(DeclaredTypeSymbol type, FunctionSymbol member, FunctionSymbol implementation)
        => member.CalledThrough.IsEmpty
            && (!implementation.IsVirtual
                || implementation.ReturnType.DotNetType != member.ReturnType.DotNetType
                // Not every language names the accessors of a property like Silk and C# do.
                || implementation.Name != member.Name
                || implementation.ContainingType != type && HasDotNetInterface(type, member.ContainingType)
                || HasVirtualMethodLike(type, implementation, implementation.EnclosingType)
                || IsHiddenByOtherArray(type, member, implementation)
                || FindRunningOfOtherKind(type, member) is not null);

    /// <summary>
    /// Gets whether .NET would run a method or accessor for <paramref name="member"/>, one of an interface, that hides
    /// <paramref name="implementation"/> in a .NET base class of <paramref name="type"/>, although it says something else about
    /// null in the elements of its array. For .NET, the arrays have the same type (rule 10.1.4).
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
                .FirstOrDefault(own => own is { IsVirtual: true, IsLeftOut: false } && own.Name == member.Name && HasRuntimeSignatureOf(own, member, baseClass)) is { } hiding
            && TypeOfValue(hiding) is ArrayTypeSymbol actual
            && !expected.Accepts(actual);

        // That of a setter is its parameter.
        static TypeSymbol TypeOfValue(FunctionSymbol method)
            => (method.ReturnType == TypeSymbol.Unit && method.Parameters is [.., var value] ? value.Type : method.ReturnType).DotNetType;
    }

    /// <summary>
    /// Finds the method that a bridge of <paramref name="type"/> calls to run <paramref name="implementation"/> for
    /// <paramref name="member"/>, a method or accessor of an interface: that one, or for one of a generic .NET class, which no
    /// code can name yet, one that it overrides and that fits as well.
    /// </summary>
    /// <returns>The method, or <see langword="null"/> if there is none.</returns>
    private FunctionSymbol? FindCalledByBridge(DeclaredTypeSymbol type, FunctionSymbol member, FunctionSymbol implementation)
    {
        if (implementation is not MetadataMethod { Obstacle: not null } method || type is not ClassSymbol { DotNetBaseClass: { } baseClass })
            return implementation;

        // Whether the member may be null has been compared already.
        return baseClass.FindUsableMethod(method) is { } usable
            && (usable.ReturnType.DotNetType == member.ReturnType.DotNetType || IsSubtypeForOverride(usable.ReturnType.DotNetType, member.ReturnType.DotNetType))
                ? usable
                : null;
    }

    private void ReportNotInInterface(TextSpan span, string part)
        => _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceCannotHave, span, part);

    /// <summary>
    /// Adds <paramref name="method"/> to its interface, and reports what is wrong with it there. What it overrides is found
    /// once every interface has its members (see <see cref="CheckInterfaceMembers"/>).
    /// </summary>
    private void BindInterfaceMethod(MethodSymbol method, FunctionDeclaration declaration, bool isNameFree)
    {
        var type = method.DeclaringType;
        CheckPrivateMember(declaration.Modifiers, declaration.Body is not null, declaration.Name.Span);
        if (HasSignatureOfAny(method) || HidesMethodOfAny(method))
        {
            // The methods of 'Any' are members of every value of the interface, so whether a call means this one is not known.
            if (isNameFree)
                _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, declaration.Name.Span, method.Name, "method", TypeSymbol.Any.Name);
            return;
        }

        type.AddMethod(method, replaced: null);
    }

    /// <summary>
    /// Checks the parts of <paramref name="property"/>, one of an interface that <paramref name="syntax"/> declares: it has
    /// no initializer and no backing field (rule 4.10.2), and a default one has a body for each of its accessors (rule 4.10.1).
    /// </summary>
    /// <param name="syntax">The declaration.</param>
    /// <param name="property">The property.</param>
    /// <param name="fieldUse">Where an accessor uses <c>field</c>, or <see langword="null"/> if none does.</param>
    private void CheckInterfaceProperty(PropertyDeclaration syntax, PropertySymbol property, TextSpan? fieldUse)
    {
        if (syntax.Initializer is { Span: var initializer })
            ReportNotInInterface(initializer, "a property initializer");
        if (fieldUse is { } span)
            ReportNotInInterface(span, "a backing field");
        else if (property is { HasCustomAccessor: true, HasUnknownAccessors: false } && (property.Getter.IsGenerated || property.Setter is { IsGenerated: true }))
            _diagnostics.Report(DiagnosticDescriptors.Binder.DefaultPropertyWithoutBody, property.DeclaredAt, property.Name);
        if (property.ExplicitName is null)
        {
            if (!property.HasUnknownAccessors)
                CheckPrivateMember(syntax.Modifiers, property.HasCustomAccessor || syntax.Initializer is not null, syntax.Name.Span);
        }
        else if (property is { HasCustomAccessor: false, HasUnknownAccessors: false } && syntax is { Initializer: null, Type: not null })
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingBody, property.DeclaredAt, property.Name);
        }
    }

    /// <summary>
    /// Reports a <c>private</c> member of an interface, named at <paramref name="span"/>, that has no body: no other type can
    /// implement it (rule 4.10.2). An <c>override</c> cannot be <c>private</c> anyway, which is reported once it is known
    /// what it overrides.
    /// </summary>
    private void CheckPrivateMember(IReadOnlyList<Modifier> modifiers, bool hasBody, TextSpan span)
    {
        if (!hasBody
            && modifiers.Any(static modifier => modifier.Kind == ModifierKind.Private)
            && !modifiers.Any(static modifier => modifier.Kind == ModifierKind.Override))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.PrivateInterfaceMemberWithoutBody, span);
        }
    }

    /// <summary>
    /// Checks the members of every interface against those that it inherits, once all of them are declared. An interface
    /// comes after those that it extends, whose members with an error are not compared with its own.
    /// </summary>
    private void CheckInterfaces()
    {
        ImmutableArray<InterfaceSymbol> interfaces = [.. _typesInOrder.OfType<InterfaceSymbol>()];
        var order = StronglyConnectedComponents<InterfaceSymbol>.Find(interfaces, static type => type.Interfaces.OfType<InterfaceSymbol>());
        foreach (var type in interfaces.OrderBy(type => order[type]))
            CheckInterfaceMembers(type);
    }

    /// <summary>
    /// Checks the members of <paramref name="type"/> against those that it inherits from the interfaces that it extends, or
    /// reports what is wrong: one that needs <c>override</c> or does not fit what it overrides, one that overrides nothing,
    /// or one that has the name of a member of another kind (rules 4.9 to 4.9.5).
    /// </summary>
    private void CheckInterfaceMembers(InterfaceSymbol type)
    {
        BindExplicitMembers(type);

        // Another overload is still checked, so the names fail only at the end.
        ValueSymbol[] failed = [.. type.Methods.Concat<ValueSymbol>(type.Properties).Where(member => !CheckAgainstInherited(type, member, () => CheckInterfaceMember(member, type)))];
        foreach (var member in failed)
            DeclareFailedMember(type, member.Name);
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
    /// base class, and that no one member can implement because of their types (rules 4.9.1 and 4.10.5). Those that the
    /// base class, or a .NET one, inherits together have been checked there. An interface may extend the interfaces of all of
    /// them. Of several conflicts of one member, the first is reported that boxing would not solve, or else the first.
    /// </summary>
    private void CheckInheritedInterfaceMembers(DeclaredTypeSymbol type)
    {
        // Those that are implemented explicitly need no other member.
        HashSet<ValueSymbol> known = [.. InterfaceMembersOf(type).Where(member => !IsApartInDotNet(type, member, includesOwn: false))];
        List<ValueSymbol> inherited = [.. InterfacesOfBaseClass(type).SelectMany(PublicMembersOf).Where(known.Contains)];
        List<(ValueSymbol First, ValueSymbol Second, NamedTypeSymbol Listed)> conflicts = [];
        foreach (var listed in type.Interfaces)
        {
            ValueSymbol[] members = [.. listed.AllInterfaces.Prepend(listed).SelectMany(PublicMembersOf).Where(known.Contains).Except(inherited)];
            foreach (var member in members)
            {
                if (!IsNotComparable(member))
                {
                    conflicts.AddRange(inherited
                        .Where(other => !IsNotComparable(other) && other.Name == member.Name && AreSameMember(other, member) && !CanHaveOneImplementation(other, member) && !AreOfDotNetBase(type, other, member))
                        .Select(other => (other, member, listed)));
                }

                inherited.Add(member);
            }
        }

        var ordered = conflicts
            .OrderBy(conflict => DifferByBoxing(conflict.First, conflict.Second) || DifferByBoxing(conflict.Second, conflict.First));
        foreach (var (first, second, listed) in ordered)
        {
            if (IsInConflict(type, second))
                continue;

            DeclareConflict(type, second);
            ReportConflict(type, first, second, _listedInterfaces[(type, listed)]);
        }
    }

    /// <summary>
    /// Gets whether a parameter of <paramref name="function"/> has an unknown type or the name of another one.
    /// </summary>
    private static bool HasFailedParameters(FunctionSymbol function)
        => HasFailedParameterType(function) || function.Parameters.DistinctBy(static parameter => parameter.Name).Count() < function.Parameters.Count;

    /// <summary>
    /// Gets whether <paramref name="type"/> has the interfaces of both <paramref name="member"/> and <paramref name="other"/>
    /// from its .NET base class, which then has an implementation for one of them, or leaves both to one member.
    /// </summary>
    private static bool AreOfDotNetBase(DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol other)
        => InterfacesOfDotNetBase(type).Contains(member.ContainingType) && InterfacesOfDotNetBase(type).Contains(other.ContainingType);

    /// <summary>
    /// Gets whether the type of <paramref name="member"/>, one of an interface, says nothing about the others: its type is
    /// inferred, which only happens later (see <see cref="CheckInheritedDefaults()"/>), or no member of the program can
    /// implement it.
    /// </summary>
    private static bool IsNotComparable(ValueSymbol member) => IsTypeInferred(member) || DeclarationObstacleOf(member) is not null;

    /// <summary>
    /// Records that <paramref name="type"/> has been reported for inheriting several members like <paramref name="member"/>,
    /// one of an interface (see <see cref="IsInConflict"/>).
    /// </summary>
    private void DeclareConflict(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (!_conflictingMembers.TryGetValue(type, out var conflicting))
            _conflictingMembers.Add(type, conflicting = []);
        conflicting.Add(member);
        _undecidedMembers.Add((type, member.Name));
    }

    /// <summary>
    /// Reports that no member can implement both <paramref name="first"/> and <paramref name="second"/>, one of an interface,
    /// which <paramref name="type"/> inherits, the second from what it lists at <paramref name="span"/>, unless their name
    /// <see cref="IsUnchecked"/>.
    /// </summary>
    private void ReportConflict(DeclaredTypeSymbol type, ValueSymbol first, ValueSymbol second, TextSpan span)
    {
        if (IsUnchecked(type, first.Name))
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
            var own = _memberScopes[type].LookupLocalValueCandidates(first.Name).FirstOrDefault(member => AreSameMember(member, first));
            ValueSymbol[] toImplement = InterfacesOfBaseClass(type).Contains(first.ContainingType) ? [second]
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
    /// Gets whether <paramref name="member"/> is one of an interface, and <paramref name="type"/> has been reported for
    /// inheriting several with its name and parameters: no member can implement them all, or the type must override them.
    /// </summary>
    private bool IsInConflict(NamedTypeSymbol type, ValueSymbol member)
        => _conflictingMembers.Count > 0
            && type is DeclaredTypeSymbol declared
            && member.ContainingType is { IsInterface: true }
            && SelfAndSupertypesOf(declared).Any(inherited => _conflictingMembers.GetValueOrDefault(inherited)?.Exists(other => other.Name == member.Name && AreSameMember(other, member)) is true);

    /// <summary>
    /// Gets whether there is a type that a member can have which implements or overrides both <paramref name="first"/> and
    /// <paramref name="second"/> (rule 4.9.1): that of one of them, or of an object that has both types.
    /// </summary>
    private bool CanHaveOneImplementation(ValueSymbol first, ValueSymbol second)
    {
        var (type, other) = (TypeOf(first), TypeOf(second));
        if (type == other || type == TypeSymbol.Error || other == TypeSymbol.Error)
            return true;

        // No member returns both 'Nothing' and another type (rule 3.4.2).
        if (type == TypeSymbol.Nothing || other == TypeSymbol.Nothing)
            return false;

        var haveSetter = HasSetter(first) || HasSetter(second);
        // A 'T' fits a 'T?' too. For a property of another language, what its setter takes is compared apart.
        if (!haveSetter || IsOfOtherLanguage(first) || IsOfOtherLanguage(second))
            (type, other) = (type.DotNetType, other.DotNetType);

        return type == other
            || !haveSetter
            && (MayBeOneObject(type, other)
                || type is { HasValue: true, IsValueType: false }
                    && other is { HasValue: true, IsValueType: false }
                    && OperatorTable.CanBeOneObject(type, other, _core));
    }

    /// <summary>
    /// Gets whether <paramref name="specific"/> and <paramref name="general"/> are members of interfaces, and a value of the
    /// type of the first converts to that of the second only by boxing, so that rule 4.10.5 would allow one member for both.
    /// </summary>
    private bool DifferByBoxing(ValueSymbol specific, ValueSymbol general)
        => specific.ContainingType is { IsInterface: true }
            && general.ContainingType is { IsInterface: true }
            && !HasSetter(general)
            && TypeOf(specific) is { IsValueType: true } type
            && TypeOf(general) is { IsValueType: false } reference
            && IsImplicitConversion(type, reference);

    /// <summary>
    /// Finds the abstract members of the interfaces that <paramref name="type"/>, a struct or a class that can be created,
    /// has and leaves out (rule 4.10), and those with a body where an inherited member of the class, which wins over them
    /// (rule 4.11), does not fit. One that an inherited member could implement but for its type is reported here, if no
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
        var checkedBase = CheckedBaseClassOf(type);

        // What a member of a class with an error was meant to implement is not missing.
        HashSet<ValueSymbol> implemented =
        [
            .. SelfAndSupertypesOf(type)
                .Where(static declaring => declaring is not InterfaceSymbol)
                .SelectMany(static declaring => declaring.Methods.Concat<ValueSymbol>(declaring.Properties))
                .SelectMany(ImplementedBy),
        ];
        List<ValueSymbol> missing = [];
        List<ValueSymbol> reported = [];
        HashSet<ValueSymbol> overridden = [.. type.AllInterfaces.SelectMany(PublicMembersOf).SelectMany(ImplementedBy)];
        // The members that no type of the program can have are reported with the interface.
        var dotNetBase = (type as ClassSymbol)?.DotNetBaseClass;
        var checkedClass = checkedBase ?? (NamedTypeSymbol?)CheckedLibraryClassOf(type);
        var checkedInterfaces = checkedClass?.AllInterfaces ?? [];
        // One member is for an interface member and its overrides, and the type of the most specific override mostly says enough.
        // But a property with a setter needs the type of each (rule 4.9.1).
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
                && DeclarationObstacleOf(member) is null
                && (checkedBase is null || !IsLeftOutByDotNet(checkedBase, member))
                && (IsKnownTo(type, member) || !IsOfDotNetClass(member))
                && (!MayMeanFailedMember(type, member.Name) || FindImplementationIfListed(type, member) is not null));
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
                if (!IsInConflict(type, member))
                    missing.Add(member);
                continue;
            }

            if (InheritsWrongImplementation(type, member) && !IsInConflict(type, member))
            {
                // One of the other kind may be meant to implement it (rule 4.10.7). One that the .NET class leaves out is reported itself.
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
                || IsInConflict(type, member)
                || HasMatchOfOtherKind(member)
                || IsReportedForNullInBaseClass(type, member)
                // Once the base class implements what the member overrides, that may be all that is left to do.
                || ImplementedBy(member).Any(overridden => IsReportedInBaseClass(type, overridden))
                || reported.Exists(other => other.Name == member.Name && AreSameMember(other, member)))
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
                ReportConflict(type, inherited, member, _listedInterfaces[(type, listed)]);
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
                .. InterfacesOfDotNetBase(type).Except(type.AllInterfaces).SelectMany(PublicMembersOf)
                    .Where(member => IsLeftOutByDotNet(type, member) && !IsTakenOfOtherKind(type, member) && !IsOfDotNetClass(member)),
            ];
            missing.AddRange(leftOut.Except(leftOut.SelectMany(ImplementedBy)));
            ReportReplacedInLibrary(type);
        }

        return missing;

        // An interface of C# that the checked class does not have can take away the body that runs there (rule 10.5.4). None does if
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
                && SlotsOf(member).OfType<MetadataMethod>().Any(slot => FindOverridingInSilk(checkedClass, slot) is null);

        // A base class can implement a member with a method of .NET that the type, or an abstract class between them, overrides with one
        // that takes no null. The type can still implement the member explicitly, or list the interface again and have the default.
        bool LosesImplementation(ValueSymbol member)
            => dotNetBase is not null
                && SlotsOf(member).OfType<MetadataMethod>().Any(slot => dotNetBase.FindMatchFor(slot) is { } match
                    && FindUnlikeFor(type, match, slot) is { } unlike
                    && !IsOfOtherLanguage(unlike)
                    && !IsImplementedByDotNet(type, slot)
                    && IsImplementedInBase(slot)
                    && !DefaultsLikeMethods(type).Any(found => found.Slot == slot))
                && FindExplicitImplementation(type, member) is null;

        bool IsImplementedInBase(MetadataMethod slot)
        {
            for (var current = BaseClassOf(type); current is not null; current = BaseClassOf(current))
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
        // explicit implementation, beside which the property is unrelated (rule 4.11). So has a base class of Silk, but what it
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

        // .NET takes any 'void' method for the member, but one that returns 'Nothing' counts only as itself (rule 3.4.2).
        bool DiffersInNothing(ValueSymbol member)
            => member is MetadataMethod { DeclaringType: var @interface }
                && dotNetBase?.Supertypes.Types.Contains(@interface) is not true
                && FindMemberLike(type, member) is MetadataMethod own
                && (own.ReturnType == TypeSymbol.Nothing) != (TypeOf(member) == TypeSymbol.Nothing);

        bool IsOfDotNetClass(ValueSymbol member) => dotNetMembers.Exists(leftOut => StandsFor(leftOut, member));

        bool IsReportedOfDotNetClass(ValueSymbol member) => dotNetMembers.Exists(leftOut => StandsFor(leftOut, member) && LacksDotNetMember(type, leftOut));

        bool StandsFor(ValueSymbol leftOut, ValueSymbol member) => IsLike(member, leftOut) && SaysAtLeast(leftOut, member);

        // An abstract class of a library can leave a member out because what its own base class implements does not fit. .NET runs
        // that, unless a class of the program has a member of its own.
        bool IsLeftBesideKept(ValueSymbol member)
            => dotNetBase is { Kind: MetadataTypeKind.AbstractClass }
                && KeepsUnfitting(member)
                && FindImplementation(type, member) is null
                && !IsReportedOfDotNetClass(member);

        bool KeepsUnfitting(ValueSymbol member) => FindKeptImplementations(type, member).Any(own => !CanImplement(own, member));

        // The .NET base class implements what the member overrides, possibly with a method that no program can name. That one
        // runs instead of a default.
        bool RunsInDotNetBase(ValueSymbol member) => MethodsOf(member).Any(method => method.CalledThrough.Any(overridden
            => overridden is MetadataMethod dotNet && HasDotNetInterface(type, dotNet.DeclaringType) && IsImplementedByDotNet(type, dotNet)));
    }

    /// <summary>
    /// Gets the closest base class of <paramref name="type"/> in the program that can be created, which was checked itself, or
    /// <see langword="null"/> if there is none.
    /// </summary>
    private static ClassSymbol? CheckedBaseClassOf(DeclaredTypeSymbol type)
    {
        var baseClass = BaseClassOf(type);
        while (baseClass is { IsAbstract: true })
            baseClass = BaseClassOf(baseClass);
        return baseClass;
    }

    /// <summary>
    /// Gets the closest base class of <paramref name="type"/> from a library that can be created, and so has a member for each one
    /// of its interfaces, or <see langword="null"/> if there is none.
    /// </summary>
    private static MetadataTypeSymbol? CheckedLibraryClassOf(DeclaredTypeSymbol type)
    {
        var baseClass = (type as ClassSymbol)?.DotNetBaseClass;
        while (baseClass is { Kind: MetadataTypeKind.AbstractClass })
            baseClass = baseClass.SilkBaseClass;
        return baseClass;
    }

    /// <summary>
    /// Gets whether <paramref name="own"/>, a member of a class or struct, would implement <paramref name="member"/>, one of an
    /// interface that is implemented explicitly, if it were marked <c>override</c>. <see cref="CheckMembersBesideExplicit"/>
    /// reports that.
    /// </summary>
    private bool LacksOverride(ValueSymbol own, ValueSymbol member)
        => DeclaringTypeOfMember(own) is { } declaring
            && !IsMarkedOverride(own)
            && FindMembersToImplementAgain(own, declaring).Any(shared => shared.Contains(member) && shared.All(other => Fits(own, other)));

    /// <summary>
    /// Reports each of <paramref name="missing"/>, the interface members that <paramref name="type"/> does not implement, for
    /// which it has a member that is not <c>public</c> (rule 4.9.2). Of those that one explicit implementation is for, only
    /// the one with the most specific type is reported, because that is the type which the implementation needs.
    /// </summary>
    /// <returns>The members that nothing is reported about.</returns>
    private List<ValueSymbol> ReportNotPublic(DeclaredTypeSymbol type, ImmutableArray<ValueSymbol> missing)
    {
        List<ValueSymbol> others = [];
        HashSet<ValueSymbol> reported = [];
        foreach (var member in missing.Where(member => !reported.Contains(member)))
        {
            ImmutableArray<ValueSymbol> shared = [.. missing.Intersect(FindSharedMembersWithBase(member, type))];
            var named = shared.Aggregate(member, (closest, other) => HasMoreSpecificType(other, closest) ? other : closest);
            // The type may be unable to use an interface that its base class lists. Then it can implement none of them.
            if (InheritsWrongImplementation(type, member)
                || FindMemberLikeThatIsNotPublic(type, member) is not { } own
                || shared.Any(other => FindNameIn(other.ContainingType!, _bodyScopes[type]) is null)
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

    private void ReportNotPublic(DeclaredTypeSymbol type, ValueSymbol own, ValueSymbol member, string advice)
    {
        // An override marked 'public' has been reported, and the member that it overrides is the reason.
        while (HasOtherVisibilityThanWritten(own) && OverriddenBy(own) is { } overridden)
            own = overridden;

        var owner = TypeNames.Of(OwnerOf(own), OwnerOf(member)).First;
        var @interface = NameIn(member.ContainingType!, _bodyScopes[type]);
        // The name alone is not enough where the type has several methods of the name.
        var parameters = member is FunctionSymbol method
            && type.AllInterfaces.SelectMany(PublicMembersOf)
                .Concat(type.Methods)
                .Concat(InheritedMethodsOf(type, method.Name))
                .OfType<FunctionSymbol>()
                .Any(other => other.Name == method.Name && !HasParametersOf(other, method, type))
            ? ParameterTypes(method, new TypeNames(TypesIn(method)))
            : "";
        // The generated 'Copy' of a struct is declared nowhere.
        var declaredHere = OwnerOf(own) == type ? DeclaredAtOf(own) : null;
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.ImplementationNotPublic,
            declaredHere ?? SpanOfListed(type, OwnerOf(member)),
            declaredHere is null ? NotesAt(DeclaredAtOf(own), owner, own.Name) : [],
            $"{owner}.{own.Name}{parameters}",
            $"{@interface}.{member.Name}{parameters}",
            VisibilityOf(own).Keyword,
            advice);
    }

    private static Visibility VisibilityOf(ValueSymbol member) => member is FunctionSymbol method ? method.Visibility : ((ValueMemberSymbol)member).Visibility;

    /// <summary>
    /// Gets whether the declaration of <paramref name="member"/> has another visibility modifier than that of the member it
    /// overrides, which is reported (see <see cref="CheckOverrideVisibility"/>).
    /// </summary>
    private static bool HasOtherVisibilityThanWritten(ValueSymbol member)
        => Visibility.FindModifier(ModifiersOf(member), DeclaringTypeOfMember(member)) is { Kind.Visibility: var written } && written != VisibilityOf(member);

    private static IReadOnlyList<Modifier> ModifiersOf(ValueSymbol member) => member switch
    {
        MethodSymbol method => method.Declaration?.Modifiers ?? [],
        PropertySymbol property => property.Modifiers,
        _ => [],
    };

    /// <summary>
    /// Gets whether <paramref name="member"/> is one of an interface that the .NET base class of <paramref name="type"/> has,
    /// and that class leaves it to its subclasses (see <see cref="MetadataTypeSymbol.Implements"/>), or has one that says
    /// something else about null, which comes before a default (rule 4.11). For an override in a Silk interface, that is so if it
    /// leaves what .NET calls it through, which another override can implement too.
    /// </summary>
    private bool IsLeftOutByDotNet(DeclaredTypeSymbol type, ValueSymbol member)
        => HasDotNetInterface(type, member.ContainingType)
            && DeclarationObstacleOf(member) is null
            && MethodsOf(member)
                .SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method))
                .OfType<MetadataMethod>()
                .Any(method => IsAbstractIn(type, method) ? !IsImplementedByDotNet(type, method) : ((ClassSymbol)type).DotNetBaseClass!.DiffersInNull(method));

    /// <summary>
    /// Reports that <paramref name="member"/>, one of <paramref name="type"/>, is not marked <c>override</c> though it
    /// overrides <paramref name="inherited"/>, or implements it (rule 4.9). One that cannot override it because of its type is
    /// meant to be another member, unless the type must have an override: what it inherits, or another interface member that it
    /// implements with that, has no body. A member of a base class implements those of its interfaces itself.
    /// </summary>
    private void ReportMissingOverride(ValueSymbol member, ValueSymbol inherited, DeclaredTypeSymbol type)
    {
        var isOfInterface = inherited.ContainingType is { IsInterface: true };
        var isImplementation = isOfInterface && type is not InterfaceSymbol;
        var isOverride = IsAbstract(inherited) || isOfInterface && ImplementedBy(member).Any(IsAbstract) || MayHaveTypeOf(member, inherited);
        _diagnostics.Report(
            isImplementation ? DiagnosticDescriptors.Binder.MissingOverrideOfInterfaceMember : DiagnosticDescriptors.Binder.MissingOverride,
            DeclaredAtOf(member)!.Value,
            NotesAt(inherited, type),
            member.Name,
            isOverride ? $"must be marked 'override'{InsteadOfOverride(member, inherited)} because it {(isImplementation ? "implements" : "overrides")}" : "would hide",
            OwnerNameOf(inherited, type),
            isOverride ? "" : "; give it another name");
    }

    private static string InsteadOfOverride(ValueSymbol member, ValueSymbol inherited)
        => ModifierAdvice.InsteadOfOverride(ModifiersOf(member), VisibilityOf(inherited));

    /// <summary>
    /// Gets whether <paramref name="member"/> could override <paramref name="inherited"/> as far as their types tell
    /// (rule 4.9.1). One that is not known yet may fit, and so may one that differs only in whether it can be null.
    /// </summary>
    private bool MayHaveTypeOf(ValueSymbol member, ValueSymbol inherited)
    {
        if (!IsTypeKnown(member) || !IsTypeKnown(inherited))
            return true;

        var (actual, expected) = (TypeOf(member).NonNullable, TypeOf(inherited).NonNullable);
        return actual == expected
            || actual == TypeSymbol.Error
            || expected == TypeSymbol.Error
            || !HasSetter(member) && !HasSetter(inherited) && IsSubtypeForOverride(actual, expected);
    }

    /// <summary>
    /// Checks that <paramref name="member"/>, a method or property of the class or struct <paramref name="type"/> that
    /// overrides none of a base class, fits every interface member that it implements, or reports why not (rules 4.9.1,
    /// 4.9.2 and 4.9.5).
    /// </summary>
    /// <returns>Whether nothing is reported. An inferred type is checked when it is inferred.</returns>
    private bool CheckImplementation(ValueSymbol member, IReadOnlyList<Modifier> modifiers, DeclaredTypeSymbol type)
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
    private bool CheckTypeAgainst(IEnumerable<ValueSymbol> implemented, ValueSymbol member)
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
            return _overridesOfInferred.ContainsKey(member) || FitsImplemented(member, TypeOf(member), _diagnostics);

        _inferredImplementations.Add(member);
        return true;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of <paramref name="member"/>, fits every interface member that it implements,
    /// or reports the first that it does not fit to <paramref name="diagnostics"/>. Those whose own types are not known yet are
    /// compared later. Those that are known are compared with what they override first (see <see cref="TryCheckOverridesUpTo"/>).
    /// </summary>
    private bool FitsImplemented(ValueSymbol member, TypeSymbol type, DiagnosticBag diagnostics)
        => ImplementedBy(member)
            .Where(implemented => TryCheckOverridesUpTo(implemented) && MustFit(member, implemented))
            .All(implemented => CheckOverrideType(member, type, implemented, diagnostics));

    /// <summary>
    /// Gets whether <paramref name="member"/> is reported if its type does not fit <paramref name="implemented"/>, unless that has
    /// been, as one of several that no one member fits, or in a base class.
    /// </summary>
    private bool MustFit(ValueSymbol member, ValueSymbol implemented)
        => !(DeclaringTypeOfMember(member) is { } declaring && IsInConflict(declaring, implemented)) && !IsCheckedInBaseClass(member, implemented);

    /// <summary>
    /// Gets whether <paramref name="member"/> overrides one of a base class that implements <paramref name="implemented"/> or has
    /// been reported because it does not fit: a class that can be created has a member for each one of its interfaces. The
    /// class of <paramref name="member"/> is checked all the same for an interface that it lists again.
    /// </summary>
    private bool IsCheckedInBaseClass(ValueSymbol member, ValueSymbol implemented)
    {
        if (member is not (MethodSymbol { Overridden: not null } or PropertySymbol { Overridden: not null }))
            return false;

        var (type, owner) = (DeclaringTypeOfMember(member)!, implemented.ContainingType!);
        return !type.Interfaces.Any(listed => _core.IsSubtype(listed, owner))
            && (SelfAndSupertypesOf(type).OfType<ClassSymbol>().Skip(1).Any(inherited => !inherited.IsAbstract && inherited.IsOrImplements(owner))
                || (type as ClassSymbol)?.DotNetBaseClass?.SilkClasses.Any(inherited => inherited.Kind != MetadataTypeKind.AbstractClass && inherited.AllInterfaces.Contains(owner)) is true);
    }

    private static bool HasFailedParameterType(ValueSymbol member)
        => member is FunctionSymbol method && method.Parameters.Any(static parameter => parameter.Type == TypeSymbol.Error);

    private static IEnumerable<ValueSymbol> ImplementedBy(ValueSymbol member) => InterfaceMembers.ImplementedBy(member);

    private static DeclaredTypeSymbol? DeclaringTypeOfMember(ValueSymbol member) => member.ContainingType as DeclaredTypeSymbol;
}
