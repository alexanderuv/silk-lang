using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The interfaces that a type lists, their members, and how the members of a class implement them (rules 4.7.1 and 4.9
/// to 4.10.5).
/// </summary>
internal sealed partial class Binder
{
    // Where each type lists each of its interfaces.
    private readonly Dictionary<(DeclaredTypeSymbol Type, InterfaceSymbol Listed), TextSpan> _listedInterfaces = [];
    // The methods and properties whose types are inferred and must then fit the interface members that they implement.
    private readonly HashSet<ValueSymbol> _inferredImplementations = [];
    // One of the interface members that no one member can implement together, by the type that inherits them and has been
    // reported. It stands for all those with its name and parameters.
    private readonly Dictionary<DeclaredTypeSymbol, List<ValueSymbol>> _conflictingMembers = [];

    /// <summary>
    /// Finds the interfaces that every interface of the program extends, and reports what is wrong with them. Which
    /// type a name means never depends on them, because an interface has no nested types.
    /// </summary>
    private void BindInterfaceHeaders()
    {
        ImmutableArray<InterfaceSymbol> interfaces = [.. _typesInOrder.OfType<InterfaceSymbol>()];
        foreach (var type in interfaces)
        {
            List<NamedTypeSymbol> listed = [];
            var listsUnknownTypes = false;
            foreach (var specifier in type.Declaration.DelegationSpecifiers)
                listsUnknownTypes |= BindListedType(specifier.Type, type) is not { } found || !TryListInterface(found, specifier, type, listed);
            type.DefineInterfaces([.. listed.OfType<InterfaceSymbol>()], listsUnknownTypes);
        }

        var components = StronglyConnectedComponents<InterfaceSymbol>.Find(interfaces, static type => type.Interfaces);
        var cycles = interfaces
            .Select(type => (Type: type, OnCycle: type.Interfaces.RemoveAll(listed => components[listed] != components[type])))
            .Where(static cycle => !cycle.OnCycle.IsEmpty)
            .ToList();
        foreach (var (type, onCycle) in cycles)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseTypeCycle, _listedInterfaces[(type, onCycle[0])], type.Name);
            type.DefineInterfaces(type.Interfaces.RemoveRange(onCycle), listsUnknownTypes: true);
        }

        foreach (var type in interfaces)
        {
            foreach (var extended in type.Interfaces)
                CheckExtendedTypeIsVisible(type, extended, _listedInterfaces[(type, extended)]);
        }
    }

    /// <summary>
    /// Adds <paramref name="found"/>, the interface that <paramref name="specifier"/> in the header of
    /// <paramref name="type"/> lists, to <paramref name="listed"/>, or reports why it cannot be listed there (rule 4.7.1).
    /// </summary>
    /// <returns>Whether the interface is known. One of .NET is not supported yet.</returns>
    private bool TryListInterface(NamedTypeSymbol found, DelegationSpecifier specifier, DeclaredTypeSymbol type, List<NamedTypeSymbol> listed)
    {
        var span = specifier.Type.Span;
        if (listed.Contains(found))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceListedTwice, span, found.Name);
            return found is InterfaceSymbol;
        }

        listed.Add(found);
        var constructor = specifier as ConstructorDelegation;
        if (constructor is not null)
            _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceWithParentheses, constructor.OpenParen.Span, found.Name);

        if (found is InterfaceSymbol @interface)
        {
            _listedInterfaces.Add((type, @interface), span);
            return true;
        }

        if (constructor is null)
            ReportUnsupported(span, type is ClassSymbol ? "Implementing a .NET interface" : "Extending a .NET interface");
        return false;
    }

    /// <summary>
    /// Gets <paramref name="type"/>, the classes of the program that it extends, innermost first, and then every interface
    /// that it has.
    /// </summary>
    private IEnumerable<DeclaredTypeSymbol> SelfAndSupertypesOf(DeclaredTypeSymbol type)
        => HierarchyOf(NamedTypeOf(type)).Select(static declaring => declaring.Type).OfType<DeclaredTypeSymbol>().Concat(type.AllInterfaces);

    /// <summary>
    /// Finds which of the interfaces that <paramref name="type"/> has the member <paramref name="name"/> is one of, for
    /// a type that has none of that name itself or from its base classes (rule 4.10.3). Where several have a property
    /// of the name, it is the one that says the most about the member that implements them all: it has a setter, or the
    /// most specific type. Where one has a method and another a property, it is the property, because a call finds the
    /// method itself (see <see cref="InterfaceMethodsOf"/>).
    /// </summary>
    private InterfaceSymbol? FindInterfaceWith(DeclaredTypeSymbol type, string name, UseSite site)
    {
        InterfaceSymbol? closest = null;
        foreach (var inherited in type.AllInterfaces.Where(inherited => DeclaresMember(NamedTypeOf(inherited), name, site)))
        {
            if (closest is null
                || inherited.FindProperty(name) is { } other && (closest.FindProperty(name) is not { } known || SaysMoreThan(other, known)))
            {
                closest = inherited;
            }
        }

        return closest;

        bool SaysMoreThan(PropertySymbol property, PropertySymbol other)
            => property.HasSetter == other.HasSetter ? HasMoreSpecificType(property, other) : property.HasSetter;
    }

    /// <summary>
    /// Gets the methods <paramref name="name"/> that <paramref name="type"/> inherits from the interfaces that it has,
    /// without those that it, or one of its base classes, implements. Of several with the same parameters it is the one
    /// with the most specific return type, or all of them if a call does not say which one is meant (see
    /// <see cref="IsAmbiguous"/>). On <c>super</c>, as <paramref name="isSuper"/> says, any of them is an error.
    /// </summary>
    private ImmutableArray<FunctionSymbol> InterfaceMethodsOf(DeclaredTypeSymbol type, string name, bool isSuper)
    {
        List<FunctionSymbol> found = [];
        foreach (var method in InterfaceMembersOf(type, name).OfType<MethodSymbol>())
        {
            // It takes the place of all those that it says more than.
            var same = found.FindAll(other => HaveSameSignature(other, method) && (isSuper || !IsAmbiguous(type, other, method)));
            if (!same.TrueForAll(other => HasMoreSpecificType(method, other)))
                continue;

            found.RemoveAll(same.Contains);
            found.Add(method);
        }

        if (found.Count > 0)
            found.RemoveAll(method => FindMemberLike(type, method) is not null);
        return [.. found];
    }

    /// <summary>
    /// Gets whether a use in <paramref name="type"/> can mean each of <paramref name="first"/> and <paramref name="second"/>,
    /// two inherited interface members with the same name and parameters, because the type of neither fits both
    /// (rule 4.9.1). Those that have been reported, or whose types have, are not ambiguous.
    /// </summary>
    private bool IsAmbiguous(DeclaredTypeSymbol type, ValueSymbol first, ValueSymbol second)
    {
        if (IsReported(first) || IsReported(second) || IsInConflict(type, first))
            return false;

        var (one, other) = (TypeOf(first), TypeOf(second));
        if (one == TypeSymbol.Error || other == TypeSymbol.Error)
            return false;

        return !CanHaveOneImplementation(first, second) && !DifferByBoxing(first, second) && !DifferByBoxing(second, first)
            || one != other && !_core.IsSubtype(one, other) && !_core.IsSubtype(other, one) && !MayDeriveFrom(one, other) && !MayDeriveFrom(other, one);
    }

    /// <summary>
    /// Reports the use at <paramref name="span"/> of <paramref name="property"/> in <paramref name="type"/>, if that inherits
    /// it from an interface and another one from a second interface, and the use can mean each. Nothing is reported if the
    /// two have been, as members that <paramref name="type"/> cannot inherit together.
    /// </summary>
    /// <returns>Whether the use can mean each of several properties.</returns>
    private bool ReportAmbiguousProperty(DeclaredTypeSymbol type, PropertySymbol property, TextSpan span)
    {
        if (IsInConflict(type, property))
            return true;
        if (FindAmbiguousProperty(type, property) is not { } other)
            return false;

        ReportAmbiguousMember(property, other, span);
        return true;
    }

    /// <summary>
    /// Finds the property that a use of <paramref name="property"/> in <paramref name="type"/> can mean as well (see
    /// <see cref="ReportAmbiguousProperty"/>), or returns <see langword="null"/> if there is none.
    /// </summary>
    private ValueSymbol? FindAmbiguousProperty(DeclaredTypeSymbol type, PropertySymbol property)
        => property.DeclaringType is InterfaceSymbol
            ? InterfaceMembersOf(type, property.Name).FirstOrDefault(other => other is PropertySymbol && IsAmbiguous(type, property, other))
            : null;

    /// <summary>
    /// Reports that the use at <paramref name="span"/> can mean each of <paramref name="first"/> and
    /// <paramref name="second"/>, members of two interfaces that a type extends.
    /// </summary>
    private void ReportAmbiguousMember(ValueSymbol first, ValueSymbol second, TextSpan span)
    {
        var names = new TypeNames([OwnerOf(first), OwnerOf(second)]);
        var (one, other) = (names.Of(OwnerOf(first)), names.Of(OwnerOf(second)));
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.AmbiguousInterfaceMember,
            span,
            [.. NotesAt(DeclaredAtOf(first), one, first.Name), .. NotesAt(DeclaredAtOf(second), other, second.Name)],
            first.Name,
            one,
            other);
    }

    /// <summary>
    /// Gets whether <paramref name="member"/> has a more specific type than <paramref name="other"/>, as far as both are known.
    /// </summary>
    private bool HasMoreSpecificType(ValueSymbol member, ValueSymbol other)
        => IsTypeKnown(member) && IsTypeKnown(other) && TypeOf(member) != TypeOf(other) && _core.IsSubtype(TypeOf(member), TypeOf(other));

    /// <summary>
    /// Gets the methods and properties <paramref name="name"/> of the interfaces that <paramref name="type"/> has, without
    /// the <c>private</c> ones.
    /// </summary>
    private static IEnumerable<ValueSymbol> InterfaceMembersOf(DeclaredTypeSymbol type, string name)
        => type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => member.Name == name);

    private static IEnumerable<ValueSymbol> PublicMembersOf(InterfaceSymbol type)
        => type.Methods.Where(static method => method.Visibility != Visibility.Private)
            .Concat<ValueSymbol>(type.Properties.Where(static property => property.Visibility != Visibility.Private));

    /// <summary>
    /// Gets the members of the interfaces that <paramref name="type"/> has with the name of <paramref name="member"/>, one
    /// of its methods or properties, and for a method with its parameters. These are the ones that it implements, or in an
    /// interface overrides. Those that have failed (see <see cref="_failedOverrides"/>) are the last.
    /// </summary>
    private IEnumerable<ValueSymbol> InterfaceMembersLike(ValueSymbol member, DeclaredTypeSymbol type)
        => InterfaceMembersOf(type, member.Name).Where(inherited => AreSameMember(inherited, member)).OrderBy(_failedOverrides.Contains);

    /// <summary>
    /// Gets whether <paramref name="first"/> and <paramref name="second"/>, which have the same name, are two properties, or
    /// two methods with the same parameters.
    /// </summary>
    private static bool AreSameMember(ValueSymbol first, ValueSymbol second)
        => first is FunctionSymbol method ? second is FunctionSymbol other && HaveSameSignature(method, other) : second is not FunctionSymbol;

    /// <summary>
    /// Finds the public instance member that <paramref name="type"/> declares, or inherits from its base classes, with the
    /// name of <paramref name="member"/>, one of an interface, and for a method with its parameters, whatever its type is.
    /// </summary>
    private ValueSymbol? FindMemberLike(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (member is not FunctionSymbol method)
        {
            var property = type.FindProperty(member.Name) ?? (type is ClassSymbol @class ? InheritedPropertiesOf(@class, member.Name).FirstOrDefault() : null);
            return property is PropertySymbol { Visibility: Visibility.Public } or MetadataProperty { IsStatic: false, Getter.Method.IsProtected: false } ? property : null;
        }

        // The methods of 'Any' that it inherits as well never have the signature of an interface method.
        var found = type.Methods.Where(own => own.Name == method.Name)
            .Concat(InheritedMethodsOf(type, method.Name))
            .FirstOrDefault(inherited => HasParametersOf(inherited, method, type));
        return found is { Visibility: Visibility.Public } and not (MetadataMethod { IsStatic: true } or MetadataMethod { IsProtected: true }) ? found : null;
    }

    /// <summary>
    /// Finds the member of <paramref name="type"/>, its own or one that it inherits from its base classes, that implements
    /// <paramref name="member"/>, one of an interface (rules 4.9.1 and 4.10).
    /// </summary>
    /// <returns>The member, or <see langword="null"/> if there is none or if it does not fit.</returns>
    private ValueSymbol? FindImplementation(ClassSymbol type, ValueSymbol member)
    {
        var found = FindMemberLike(type, member);
        var fits = (found, member) switch
        {
            (MetadataMethod { Obstacle: not null } or MetadataMethod { MayReturnNull: true }, _) => false,
            (MetadataProperty { Obstacle: not null } or MetadataProperty { MayBeNull: true }, _) => false,
            (PropertySymbol own, PropertySymbol { HasSetter: true }) => own is { HasSetter: true, SetterVisibility: Visibility.Public },
            (MetadataProperty dotNet, PropertySymbol { HasSetter: true }) => dotNet.Setter is { Method: { IsProtected: false, IsInitOnly: false, Obstacle: null } },
            _ => found is not null,
        };
        if (!fits || found is null)
            return null;

        // An error in a type of its own has been reported.
        var (actual, expected) = (TypeOf(found), TypeOf(member));
        return actual == expected || actual == TypeSymbol.Error || !HasSetter(found) && !HasSetter(member) && IsSubtypeForOverride(actual, expected) ? found : null;
    }

    private static bool HasSetter(ValueSymbol member) => member is PropertySymbol { HasSetter: true } or MetadataProperty { Setter: not null };

    /// <summary>
    /// Gets the member of a class that <paramref name="member"/>, one of an interface, is implemented by, as the pairs of
    /// methods that .NET matches: the methods themselves, or the accessors of the properties.
    /// </summary>
    private static IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> MethodsToMatch(ValueSymbol member, ValueSymbol implementation)
    {
        if (member is FunctionSymbol method)
            return [(method, (FunctionSymbol)implementation)];

        var property = (PropertySymbol)member;
        var (getter, setter) = implementation switch
        {
            PropertySymbol own => (own.Getter, own.Setter),
            MetadataProperty dotNet => (dotNet.Getter?.Method, dotNet.Setter?.Method),
            _ => default((FunctionSymbol?, FunctionSymbol?)),
        };
        return new[] { (Member: (FunctionSymbol?)property.Getter, Implementation: getter), (Member: property.Setter, Implementation: setter) }
            .Where(static pair => pair is { Member: not null, Implementation: not null })
            .Select(static pair => (pair.Member!, pair.Implementation!));
    }

    /// <summary>
    /// Finds the interface members that .NET would not match with the members of each class that implement them, once the
    /// type of every member is known: .NET finds only a virtual method with exactly the same signature, in the closest class
    /// that has one (runtime semantics 10.13).
    /// </summary>
    private void DefineBridges()
    {
        foreach (var type in _typesInOrder.OfType<ClassSymbol>())
        {
            type.Bridges =
            [
                .. type.ReimplementedInterfaces
                    .SelectMany(PublicMembersOf)
                    .SelectMany(member => FindImplementation(type, member) is { } implementation ? MethodsToMatch(member, implementation) : [])
                    .Where(pair => !pair.Implementation.IsVirtual
                        || pair.Implementation.ReturnType != pair.Member.ReturnType
                        || HasOtherMethodLike(type, pair.Implementation)),
            ];
        }

        static bool HasOtherMethodLike(ClassSymbol type, FunctionSymbol implementation)
        {
            for (var current = type; current is not null && current != implementation.EnclosingType; current = current.BaseType as ClassSymbol)
            {
                if (current.DeclaresVirtualMethodLike(implementation))
                    return true;
            }

            return false;
        }
    }

    private void ReportNotInInterface(TextSpan span, string part)
        => _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceCannotHave, span, part);

    /// <summary>
    /// Adds <paramref name="method"/> to its interface, and reports what an interface cannot have or what is not
    /// supported there yet.
    /// </summary>
    private void BindInterfaceMethod(MethodSymbol method, FunctionDeclaration declaration, bool isNameFree)
    {
        var type = method.DeclaringType;
        CheckDefaultMember(declaration.Modifiers, declaration.Body is not null, declaration.Name.Span);
        foreach (var parameter in declaration.Parameters)
        {
            if (parameter.DefaultValue is { Span: var span })
                ReportUnsupported(span, "A default value in an interface");
        }

        if (HasSignatureOfAny(method) || HidesMethodOfAny(method))
        {
            // The methods of 'Any' are members of every value of the interface, so whether a call means this one is not known.
            if (isNameFree)
                _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, declaration.Name.Span, method.Name, "method", TypeSymbol.Any.Name);
            DeclareFailedMember(type, method.Name);
            return;
        }

        if (!isNameFree)
            _failedOverrides.Add(method);
        type.AddMethod(method, replaced: null);
    }

    /// <summary>
    /// Checks the parts of <paramref name="property"/>, one of an interface that <paramref name="syntax"/> declares: it has
    /// no initializer and no backing field (rule 4.10.2), and bodies are not supported yet.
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
        else
            CheckDefaultMember(syntax.Modifiers, property.HasCustomAccessor, syntax.Name.Span);
    }

    /// <summary>
    /// Reports a <c>private</c> member of an interface, or one with a body, which are not supported yet. An
    /// <c>override</c> is reported once it is known what it overrides (see <see cref="CheckInterfaceMembers"/>).
    /// </summary>
    private void CheckDefaultMember(IEnumerable<Modifier> modifiers, bool hasBody, TextSpan span)
    {
        if (modifiers.FirstOrDefault(static modifier => modifier.Kind is ModifierKind.Private or ModifierKind.Override) is { } modifier)
        {
            if (modifier.Kind == ModifierKind.Private)
                ReportUnsupported(modifier.Span, "A 'private' interface member");
        }
        else if (hasBody)
        {
            ReportUnsupported(span, "An interface member with a body");
        }
    }

    /// <summary>
    /// Checks the members of every interface against those that it inherits, once all of them are declared.
    /// </summary>
    private void CheckInterfaces()
    {
        foreach (var type in _typesInOrder.OfType<InterfaceSymbol>())
            CheckInterfaceMembers(type);
    }

    /// <summary>
    /// Checks the members of <paramref name="type"/> against those that it inherits from the interfaces that it extends, or
    /// reports what is wrong: one that needs <c>override</c>, one that overrides nothing, or one that has the name of a
    /// member of another kind (rules 4.9 and 4.9.4).
    /// </summary>
    private void CheckInterfaceMembers(InterfaceSymbol type)
    {
        foreach (var method in type.Methods)
            Check(method, DeclarationOf(method).Name.Span, method.IsOverride, DeclarationOf(method).Modifiers);
        foreach (var property in type.Properties.Where(property => !IsNameOfMethodOfAny(property.Name)))
            Check(property, property.DeclaredAt, property.IsOverride, property.Modifiers);

        void Check(ValueSymbol member, TextSpan span, bool isOverride, IEnumerable<Modifier> modifiers)
        {
            var overridden = InterfaceMembersLike(member, type).FirstOrDefault();
            if (isOverride && overridden is not null)
                ReportUnsupported(modifiers.First(static modifier => modifier.Kind == ModifierKind.Override).Span, "Overriding an interface member in an interface");
            else if (overridden is not null)
                _diagnostics.Report(DiagnosticDescriptors.Binder.MissingOverride, span, NotesAt(overridden, type), member.Name, OwnerNameOf(overridden, type));
            else if (isOverride && (MayInheritUnknownMember(type, member.Name, isStatic: false) || HasFailedParameterType(member))
                || !isOverride && !ReportHidingMember(type, member, span))
                return;
            else if (isOverride && member is MethodSymbol method)
                ReportOverrideOfNothing(method, span);
            else if (isOverride)
                ReportNothingToOverride(member, type, span);

            _failedOverrides.Add(member);
        }
    }

    /// <summary>
    /// Reports the interface members that <paramref name="type"/> inherits from the interfaces that it lists and from its
    /// base class, and that no one member can implement because of their types (rules 4.9.1 and 4.10.5). Those that the
    /// base class inherits together have been checked there. An interface may extend the interfaces of all of them. Of
    /// several conflicts of one member, the first is reported that boxing would not solve, or else the first.
    /// </summary>
    private void CheckInheritedInterfaceMembers(ClassSymbol type)
    {
        List<ValueSymbol> inherited = [.. (type.BaseType as ClassSymbol)?.AllInterfaces.SelectMany(PublicMembersOf) ?? []];
        List<(ValueSymbol First, ValueSymbol Second, InterfaceSymbol Listed)> conflicts = [];
        foreach (var listed in type.Interfaces)
        {
            ValueSymbol[] members = [.. listed.AllInterfaces.Prepend(listed).SelectMany(PublicMembersOf).Except(inherited)];
            foreach (var member in members)
            {
                if (!IsReported(member))
                {
                    conflicts.AddRange(inherited
                        .Where(other => !IsReported(other) && other.Name == member.Name && AreSameMember(other, member) && !CanHaveOneImplementation(other, member))
                        .Select(other => (other, member, listed)));
                }

                inherited.Add(member);
            }
        }

        foreach (var (first, second, listed) in conflicts.OrderBy(conflict => DifferByBoxing(conflict.First, conflict.Second) || DifferByBoxing(conflict.Second, conflict.First)))
        {
            if (IsInConflict(type, second))
                continue;

            if (!_conflictingMembers.TryGetValue(type, out var conflicting))
                _conflictingMembers.Add(type, conflicting = []);
            conflicting.Add(second);
            ReportConflict(type, first, second, _listedInterfaces[(type, listed)]);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="member"/>, one of an interface, has been reported, so that its type says nothing about the
    /// others: for its name, for what it overrides or hides, or for a body, without which it always has a written type.
    /// </summary>
    private bool IsReported(ValueSymbol member) => IsTypeInferred(member) || _failedOverrides.Contains(member);

    /// <summary>
    /// Reports that no member can implement both <paramref name="first"/> and <paramref name="second"/>, one of an interface,
    /// which <paramref name="type"/> inherits, the second from what it lists at <paramref name="span"/>.
    /// </summary>
    private void ReportConflict(DeclaredTypeSymbol type, ValueSymbol first, ValueSymbol second, TextSpan span)
    {
        var names = new TypeNames([type, OwnerOf(first), OwnerOf(second)]);
        ImmutableArray<DiagnosticNote> notes = [.. NoteAt(first), .. NoteAt(second)];
        var (specific, general) = DifferByBoxing(first, second) ? (first, second) : (second, first);
        if (DifferByBoxing(specific, general))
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
            _diagnostics.Report(DiagnosticDescriptors.Binder.NoCommonReturnType, span, notes, names.Of(type), QualifiedName(first), QualifiedName(second));
        }

        string QualifiedName(ValueSymbol member) => $"{names.Of(OwnerOf(member))}.{member.Name}";

        ImmutableArray<DiagnosticNote> NoteAt(ValueSymbol member) => NotesAt(DeclaredAtOf(member), names.Of(OwnerOf(member)), member.Name);
    }

    /// <summary>
    /// Gets whether <paramref name="member"/> is one of an interface, and no member can implement all those with its name and
    /// parameters that <paramref name="type"/> inherits, which has been reported.
    /// </summary>
    private bool IsInConflict(DeclaredTypeSymbol type, ValueSymbol member)
        => _conflictingMembers.Count > 0
            && DeclaringTypeOfMember(member) is InterfaceSymbol
            && SelfAndSupertypesOf(type).Any(inherited => _conflictingMembers.GetValueOrDefault(inherited)?.Exists(other => other.Name == member.Name && AreSameMember(other, member)) is true);

    /// <summary>
    /// Gets whether there is a type that a member can have which implements or overrides both <paramref name="first"/> and
    /// <paramref name="second"/> (rule 4.9.1): that of one of them, or of an object that has both types.
    /// </summary>
    private bool CanHaveOneImplementation(ValueSymbol first, ValueSymbol second)
    {
        var (type, other) = (TypeOf(first), TypeOf(second));
        if (type == other || type == TypeSymbol.Error || other == TypeSymbol.Error || MayDeriveFrom(type, other) || MayDeriveFrom(other, type))
            return true;

        return !HasSetter(first)
            && !HasSetter(second)
            && type is { HasValue: true, IsValueType: false }
            && other is { HasValue: true, IsValueType: false }
            && OperatorTable.CanBeOneObject(type, other, _core);
    }

    /// <summary>
    /// Gets whether <paramref name="specific"/> and <paramref name="general"/> are members of interfaces, and a value of the
    /// type of the first converts to that of the second only by boxing, so that rule 4.10.5 would allow one member for both.
    /// </summary>
    private bool DifferByBoxing(ValueSymbol specific, ValueSymbol general)
        => OwnerOf(specific) is InterfaceSymbol
            && OwnerOf(general) is InterfaceSymbol
            && !HasSetter(general)
            && TypeOf(specific) is { IsValueType: true } type
            && type != TypeOf(general)
            && _core.IsSubtype(type, TypeOf(general));

    /// <summary>
    /// Finds the abstract members of the interfaces that <paramref name="type"/>, a class that can be created, has and
    /// leaves out (rule 4.10). One that an inherited member could implement but for its type is reported here, if no
    /// member could.
    /// </summary>
    private List<ValueSymbol> FindMissingInterfaceMembers(ClassSymbol type)
    {
        // The closest base class that can be created was checked itself. It has every member of its interfaces, or was
        // reported for those that it lacks, so its subclasses are not reported for them again.
        var checkedBase = type.BaseType as ClassSymbol;
        while (checkedBase is { IsAbstract: true })
            checkedBase = checkedBase.BaseType as ClassSymbol;

        // What a member with an error was meant to implement is not missing.
        HashSet<ValueSymbol> implemented =
        [
            .. SelfAndSupertypesOf(type)
                .SelectMany(static declaring => declaring.Methods.Concat<ValueSymbol>(declaring.Properties))
                .SelectMany(ImplementedBy),
        ];
        List<ValueSymbol> missing = [];
        List<ValueSymbol> reported = [];
        foreach (var member in type.AllInterfaces.Except(checkedBase?.AllInterfaces ?? []).SelectMany(KnownAbstractMembersOf))
        {
            // One whose own parameter types have an error may be meant to implement it.
            if (_failedOverrides.Contains(member)
                || implemented.Contains(member)
                || IsInConflict(type, member)
                || reported.Exists(other => other.Name == member.Name && AreSameMember(other, member))
                || FindImplementation(type, member) is not null
                || InheritedMethodsOf(type, member.Name).Concat(type.Methods.Where(own => own.Name == member.Name)).Any(static method => method is MethodSymbol && HasFailedParameterType(method)))
            {
                continue;
            }

            // One that has failed may be meant to implement it too.
            var inherited = FindMemberLike(type, member);
            if (inherited is not null && _failedOverrides.Contains(inherited))
                continue;

            if (inherited is not (null or MetadataFunction { Obstacle: not null } or MetadataProperty { Obstacle: not null })
                && !CanHaveOneImplementation(inherited, member)
                && type.Interfaces.FirstOrDefault(listed => listed.IsOrImplements((InterfaceSymbol)OwnerOf(member))) is { } listed)
            {
                ReportConflict(type, inherited, member, _listedInterfaces[(type, listed)]);
                reported.Add(member);
            }
            else
            {
                missing.Add(member);
            }
        }

        return missing;
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, one of the class <paramref name="type"/> named at <paramref name="span"/>, is not
    /// marked <c>override</c> though it implements <paramref name="implemented"/> (rule 4.9).
    /// </summary>
    private void ReportMissingOverride(ValueSymbol member, ValueSymbol implemented, TextSpan span, ClassSymbol type)
        => _diagnostics.Report(
            DiagnosticDescriptors.Binder.MissingOverrideOfInterfaceMember, span, NotesAt(implemented, type), member.Name, OwnerNameOf(implemented, type));

    /// <summary>
    /// Checks that <paramref name="member"/>, a method or property of the class <paramref name="type"/> that overrides none of a
    /// base class, fits every interface member that it implements, or reports why not (rules 4.9.1, 4.9.2 and 4.9.5).
    /// </summary>
    /// <returns>Whether nothing is reported. An inferred type is checked when it is inferred.</returns>
    private bool CheckImplementation(ValueSymbol member, IReadOnlyList<Modifier> modifiers, ClassSymbol type)
    {
        var implemented = ImplementedBy(member);
        var hasRightVisibility = CheckOverrideVisibility(modifiers, implemented.First(), Visibility.Public, type);
        return CheckTypeAgainst(implemented, member) && hasRightVisibility;
    }

    /// <summary>
    /// Checks that <paramref name="member"/> has the setter and, if it is written, the type that each of
    /// <paramref name="implemented"/> needs, or reports the first that it does not fit. An inferred type is checked when it is
    /// inferred.
    /// </summary>
    private bool CheckTypeAgainst(IEnumerable<ValueSymbol> implemented, ValueSymbol member)
    {
        if (member is PropertySymbol { HasSetter: false, DeclaringType: { } type } property
            && property.Overridden is not { HasSetter: true }
            && implemented.OfType<PropertySymbol>().FirstOrDefault(other => other is { HasSetter: true, IsSetterUnknown: false } && !_failedOverrides.Contains(other) && !IsCheckedInBaseClass(property, other)) is { } withSetter)
        {
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.OverrideWithoutSetter, property.DeclaredAt, NotesAt(withSetter, type), property.Name, OwnerNameOf(withSetter, type));
            return false;
        }

        if (!IsTypeInferred(member))
            return FitsImplemented(member, TypeOf(member), _diagnostics);

        _inferredImplementations.Add(member);
        return true;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of <paramref name="member"/>, fits every interface member that it implements,
    /// or reports the first that it does not fit to <paramref name="diagnostics"/>. Those that no one member fits have been
    /// reported, and so have those that the member of a base class, which <paramref name="member"/> overrides, does not fit.
    /// </summary>
    private bool FitsImplemented(ValueSymbol member, TypeSymbol type, DiagnosticBag diagnostics)
        => ImplementedBy(member)
            .Where(implemented => !IsTypeInferred(implemented)
                && !(DeclaringTypeOfMember(member) is { } declaring && IsInConflict(declaring, implemented))
                && !IsCheckedInBaseClass(member, implemented))
            .All(implemented => CheckOverrideType(member, type, implemented, diagnostics));

    /// <summary>
    /// Gets whether <paramref name="member"/> overrides one of a base class that implements <paramref name="implemented"/> or has
    /// been reported because it does not fit: a class that can be created has a member for each one of its interfaces. The
    /// class of <paramref name="member"/> is checked all the same for an interface that it lists again.
    /// </summary>
    private bool IsCheckedInBaseClass(ValueSymbol member, ValueSymbol implemented)
    {
        if (member is not (MethodSymbol { Overridden: not null } or PropertySymbol { Overridden: not null }))
            return false;

        var (type, owner) = (DeclaringTypeOfMember(member)!, (InterfaceSymbol)OwnerOf(implemented));
        return !type.Interfaces.Any(listed => listed.IsOrImplements(owner))
            && SelfAndSupertypesOf(type).OfType<ClassSymbol>().Skip(1).Any(inherited => !inherited.IsAbstract && inherited.IsOrImplements(owner));
    }

    private static bool HasFailedParameterType(ValueSymbol member)
        => member is FunctionSymbol method && method.Parameters.Any(static parameter => parameter.Type == TypeSymbol.Error);

    private static IEnumerable<ValueSymbol> ImplementedBy(ValueSymbol member) => member switch
    {
        MethodSymbol method => method.Implemented,
        PropertySymbol property => property.Implemented,
        _ => [],
    };

    private static DeclaredTypeSymbol? DeclaringTypeOfMember(ValueSymbol member)
        => member is PropertySymbol property ? property.DeclaringType : (member as FunctionSymbol)?.EnclosingType;
}
