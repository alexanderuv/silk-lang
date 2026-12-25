using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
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
    private readonly Dictionary<DeclaredTypeSymbol, List<(ValueSymbol Member, NamedTypeSymbol Interface)>> _explicitMembersToAdd = [];
    // The members that are like one which a base class or an interface implements explicitly, which their type can implement
    // again and which they do not implement, with that type. The types of both tell whether that is right.
    private readonly HashSet<(ValueSymbol Member, DeclaredTypeSymbol Type)> _membersBesideExplicit = [];
    // The overrides that implement members which base classes implement apart, as far as the types that were known then tell,
    // with their type and what 'FindMembersToImplement' needs besides them. The base classes come first.
    private readonly List<(ValueSymbol Member, DeclaredTypeSymbol Type, ValueSymbol? Overridden, bool CanBeAssigned)> _overridesOfApart = [];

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
        if (named is NamedTypeSymbol { IsInterface: true } @interface && type.Interfaces.Any(listed => ExtendedBy(listed).Prepend(listed).Contains(@interface)))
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
            _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceNotListed, span, type.Name, written, explicitName.Name);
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
    /// <returns>Whether nothing is reported.</returns>
    private bool BindExplicitMember(ValueSymbol member, NamedTypeSymbol @interface, DeclaredTypeSymbol type)
    {
        var name = ExplicitNameOf(member)!;
        var span = DeclaredAtOf(member)!.Value;
        ValueSymbol[] named = [.. PublicMembersOf(@interface).Where(other => other.Name == name.Member)];
        if (Array.Find(named, other => AreSameMember(other, member)) is not { } target)
        {
            // One that has been reported may be the one that is meant.
            if (@interface is MetadataTypeSymbol dotNet && FindUndeclarableLike(dotNet, name.Member, member) is { } reason)
            {
                ReportUndeclarableMember(type, dotNet, name.Member, reason, span);
            }
            else if (@interface is not DeclaredTypeSymbol declared || !HasFailedMember(declared, name.Member) && !HasFailedParameterType(member) && !named.Any(HasFailedParameterType))
            {
                var similar = named.Length > 0 ? named : ExtendedBy(@interface).SelectMany(PublicMembersOf).Where(other => other.Name == name.Member);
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

        if (ReportUndeclarableDefault(target, [target], span, type))
            return false;

        // One without 'override', which is an error, is linked too, so that nothing more is reported about the two.
        var isValid = IsMarkedOverride(member);
        if (!isValid)
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitMemberMissingOverride, span, NotesAt(target, type), name.Name);

        var implemented = FindSharedMembers(target, type);
        if (member is PropertySymbol property)
        {
            property.Implement([.. implemented.Cast<ValueMemberSymbol>()]);
            property.TakeTypeOf((ValueMemberSymbol)target);
            if (property is { TypeSyntax: null, DeclaringType: StructSymbol } && ((ValueMemberSymbol)target).Type is ArrayTypeSymbol)
            {
                // Two of them would be compared by reference (rule 4.4.5).
                ReportUnsupported(span, "An array property in a struct body");
                isValid = false;
            }

            if (property is { HasSetter: true, IsSetterUnknown: false } && property.Implemented.All(static other => !other.HasSetter))
            {
                var setter = property.Declaration?.Accessors?.Setter?.Keyword.Span ?? span;
                _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitPropertyWithSetter, setter, NotesAt(target, type), name.Name);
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
    /// <paramref name="member"/> is meant for although it has no such parameters (rule 10.5.4).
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
    /// Gets <paramref name="member"/>, one of an interface that <paramref name="type"/> has, and all those of its interfaces
    /// that .NET cannot implement apart from it, because one overrides the other or both override the same one. They have the
    /// same name and parameters.
    /// </summary>
    private static ImmutableArray<ValueSymbol> FindSharedMembers(ValueSymbol member, DeclaredTypeSymbol type)
        => InterfaceMembers.FindShared(member, type.AllInterfaces.SelectMany(PublicMembersOf));

    /// <summary>
    /// Gets what <see cref="FindSharedMembers"/> does, also among the interfaces that <paramref name="type"/> has only from its
    /// .NET base class. It has them itself once it lists one of them (rule 4.10.3).
    /// </summary>
    private static ImmutableArray<ValueSymbol> FindSharedMembersWithBase(ValueSymbol member, DeclaredTypeSymbol type)
        => InterfaceMembers.FindShared(member, type.AllInterfaces.Union(InterfacesOfDotNetBase(type)).SelectMany(PublicMembersOf));

    /// <summary>
    /// Gets what a message advises to do about <paramref name="member"/>, one of an interface that <paramref name="type"/> has
    /// and that the message calls <paramref name="name"/>: implement it explicitly.
    /// </summary>
    /// <returns>The advice, or <see langword="null"/> if the type cannot use the interface.</returns>
    private string? AdviceToImplementExplicitly(DeclaredTypeSymbol type, ValueSymbol member, string name)
    {
        if (FindNameIn(member.ContainingType!, _bodyScopes[type]) is not { } @interface)
            return null;

        var list = "";
        // Only a type that lists the interface can implement a member of it explicitly.
        if (!type.Interfaces.Any(listed => _core.IsSubtype(listed, OwnerOf(member))))
        {
            if (FindNameIn(member.ContainingType!, BodyScopeOf(type.DeclaringType)) is not { } nameInHeader)
                return null;
            list = $"list '{TokenSpelling.InCode(nameInHeader)}' and ";
        }

        // One that implements the property for several members has a setter if any of them has.
        var keyword = member is FunctionSymbol ? "func" : FindSharedMembersWithBase(member, type).Any(HasSetter) ? "var" : "let";
        return $"{list}implement {name} explicitly, as 'override {keyword} {TokenSpelling.InCode($"{@interface}.{member.Name}")}'";
    }

    /// <summary>
    /// Finds the explicit implementation that runs for <paramref name="member"/>, one of an interface, in the objects of
    /// <paramref name="type"/>, which then does not have <paramref name="member"/> among its own members: the one that the type
    /// declares, or the one of the closest base class, unless a member of a class in between implements it again, and
    /// otherwise the most specific one of an interface, unless the type has a member of its own that comes before every
    /// default (rule 4.11). Where the base classes implement members apart that the type has together, it is none of theirs.
    /// </summary>
    /// <param name="type">The type, which has the interface.</param>
    /// <param name="member">The method or property.</param>
    /// <param name="includesOwn">Whether one that <paramref name="type"/> declares itself counts, which <c>super</c> passes over.</param>
    /// <returns>The implementation, or <see langword="null"/> if none is explicit.</returns>
    private ValueSymbol? FindExplicitImplementation(DeclaredTypeSymbol type, ValueSymbol member, bool includesOwn = true)
    {
        if (!HasExplicitMember(type, member.Name))
            return null;

        // Where the classes implement the members apart that only a subclass has together, none is for the subclass.
        var shared = FindSharedMembers(member, type);
        if (FindClassImplementations(type, shared, includesOwn) is { IsEmpty: false } implementing)
            return implementing is [var found] && IsExplicit(found) ? found : null;

        return FindClosestOverrides(type.AllInterfaces, member).Find(IsExplicit) is { } implementation
            && !ComesBeforeDefault(FindFirstWith(shared, type), member, implementation.ContainingType!, MethodsToMatch(member, implementation).Select(static pair => pair.Member))
                ? implementation
                : null;
    }

    /// <summary>
    /// Finds the class that has an interface of <paramref name="shared"/> first: <paramref name="type"/> or one of its base
    /// classes. Its members implement those of the interface also where it inherits them.
    /// </summary>
    private static DeclaredTypeSymbol FindFirstWith(ImmutableArray<ValueSymbol> shared, DeclaredTypeSymbol type)
    {
        var first = type;
        while (BaseClassOf(first) is { } baseClass && shared.Any(other => baseClass.IsOrImplements(other.ContainingType!)))
            first = baseClass;
        return first;
    }

    /// <summary>
    /// Gets whether <paramref name="first"/>, the class or struct that has <paramref name="member"/> first (see
    /// <see cref="FindFirstWith"/>), has a member apart from its interfaces that comes before the body which
    /// <paramref name="overriding"/>, another interface, gives to <paramref name="methods"/>, those of the member (rule 4.11).
    /// </summary>
    private bool ComesBeforeDefault(DeclaredTypeSymbol first, ValueSymbol member, NamedTypeSymbol overriding, IEnumerable<FunctionSymbol> methods)
    {
        // A class of the program between the type and a library class that has the interface of the implementation does not
        // implement the member, because only the library class has it (rule 4.10.3).
        return HasDotNetInterface(first, overriding)
            ? methods.SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method))
                .Any(called => called is MetadataMethod dotNet && ((ClassSymbol)first).DotNetBaseClass!.Implements(dotNet))
            : InheritsMemberLike(first, member) || IsImplementedByDotNet(first, member);
    }

    /// <summary>
    /// Finds the members of <paramref name="type"/> and its base classes that implement <paramref name="shared"/>, interface
    /// members that .NET cannot implement apart from one another in the type. There are several where the base classes lack
    /// the interface that joins the members and implement them apart. The type then has none, because it can have only one
    /// (rule 4.10.6).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="shared">The interface members. One that a class declares for the first of them comes before its others.</param>
    /// <param name="includesOwn">Whether one that <paramref name="type"/> declares itself counts.</param>
    private ImmutableArray<ValueSymbol> FindClassImplementations(DeclaredTypeSymbol type, ImmutableArray<ValueSymbol> shared, bool includesOwn = true)
    {
        List<ValueSymbol> found = [];
        Stack<(DeclaredTypeSymbol Type, ImmutableArray<ValueSymbol> Shared)> pending = new([(type, shared)]);
        while (pending.TryPop(out var next))
        {
            var (current, members) = next;
            if (includesOwn || current != type)
            {
                ValueSymbol[] own = [.. MembersOf(current).Where(own => ImplementedBy(own).Any(members.Contains))];
                if ((Array.Find(own, own => ImplementedBy(own).Contains(members[0])) ?? own.FirstOrDefault()) is { } closest)
                {
                    found.Add(closest);
                    continue;
                }
            }

            var baseClass = BaseClassOf(current);
            List<ValueSymbol> inherited = [.. members.Where(member => baseClass?.IsOrImplements(member.ContainingType!) is true)];
            // Only the class that has the interface first can implement it with a member that it inherits.
            if (inherited.Count == 0 && FindInheritedImplementation(current, members[0]) is { } implementation)
                found.Add(implementation);

            // The base class can have the members apart.
            while (inherited is [var first, ..])
            {
                var together = InterfaceMembers.FindShared(first, inherited);
                inherited.RemoveAll(together.Contains);
                pending.Push((baseClass!, together));
            }
        }

        return [.. found.Distinct()];
    }

    /// <summary>
    /// Finds the member that <paramref name="type"/> inherits from its base classes and that implements
    /// <paramref name="member"/>, one of an interface, without an <c>override</c> that says so. As long as a type is not
    /// inferred, the member may fit. No member does so for an interface that the .NET base class has (rule 4.10.3).
    /// </summary>
    private ValueSymbol? FindInheritedImplementation(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (HasDotNetInterface(type, member.ContainingType))
            return null;

        ImmutableArray<ValueSymbol> alike = [.. MembersLike(type, member)];
        var found = IsTypeKnown(member) && alike.All(IsTypeKnown) ? FindFittingMember(type, member)
            : alike.FirstOrDefault() is { } closest && IsPublicInstanceMember(closest) ? closest
            : null;
        return found?.ContainingType == type ? null : found;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> has <paramref name="member"/>, one of an interface, together with others that its
    /// base classes implement apart from it (see <see cref="FindClassImplementations"/>). The type or a subclass must implement
    /// them again, so what the interfaces have for them does not matter. That the type itself does so counts only if
    /// <paramref name="includesOwn"/>.
    /// </summary>
    private bool IsImplementedApart(DeclaredTypeSymbol type, ValueSymbol member, bool includesOwn = true)
        => HasExplicitMember(type, member.Name) && FindClassImplementations(type, FindSharedMembers(member, type), includesOwn).Length > 1;

    /// <summary>
    /// Gets whether <paramref name="type"/>, one of its base classes or one of its interfaces implements a member
    /// <paramref name="name"/> explicitly. Few types do, and what comes after this check compares all their interface members.
    /// </summary>
    private static bool HasExplicitMember(DeclaredTypeSymbol type, string name)
    {
        for (var current = type; current is not null; current = BaseClassOf(current))
        {
            if (current.ExplicitMembers.Any(IsNamed))
                return true;
        }

        return type.AllInterfaces.Any(inherited => (inherited is MetadataTypeSymbol dotNet ? dotNet.ExplicitMembers : ((DeclaredTypeSymbol)inherited).ExplicitMembers).Any(IsNamed));

        bool IsNamed(ValueSymbol member) => ExplicitNameOf(member)!.Member == name;
    }

    /// <summary>
    /// Finds the explicit implementation that <paramref name="type"/>, if it is an interface of another assembly, has for
    /// <paramref name="member"/>, one of an interface that it extends: the most specific one. The values of the type then do not
    /// have the member.
    /// </summary>
    /// <returns>The implementation, or <see langword="null"/> if none is explicit.</returns>
    private static ValueSymbol? FindExplicitInLibrary(MetadataTypeSymbol? type, ValueSymbol member)
        => type is { IsInterface: true } && ExtendedBy(type).Prepend(type) is var interfaces && interfaces.Any(static own => own is MetadataTypeSymbol { ExplicitMembers.IsEmpty: false })
            ? FindClosestOverrides(interfaces, member).Find(IsExplicit)
            : null;

    /// <summary>
    /// Gets whether a use of <paramref name="property"/>, one that <paramref name="type"/> declares or inherits, does not mean
    /// it if the type is an interface of another assembly. Another one of its interfaces overrides or hides it, implements it
    /// explicitly, or has a property of the name that says more: it has a setter, or a more specific type (rule 4.9.1). One that
    /// a program can use comes before any other.
    /// </summary>
    private bool IsReplacedInInterfaces(MetadataTypeSymbol type, MetadataValueMember? property)
        => type.IsInterface
            && property is MetadataProperty used
            && FindOwnProperty(used.DeclaringType, used.Name) == used
            && (FindPropertiesInInterfaces(type, used.Name) is not { Count: > 0 } remaining
                || remaining.Aggregate((closest, other) => IsPreferredInLibrary(other, closest) ? other : closest) != used);

    /// <summary>
    /// Gets whether a use on a value of an interface of another assembly means <paramref name="property"/> rather than
    /// <paramref name="other"/>, a property of the same name: only that one can be read, or else it says more.
    /// </summary>
    private bool IsPreferredInLibrary(ValueMemberSymbol property, ValueMemberSymbol other)
        => CanBeRead(property) == CanBeRead(other) ? HasSetterOrMoreSpecificType(property, other) : CanBeRead(property);

    /// <summary>
    /// Gets whether a program can read <paramref name="property"/>, one of an interface of another assembly: Silk supports its
    /// type, and it is never null.
    /// </summary>
    private static bool CanBeRead(ValueMemberSymbol property) => property is not MetadataProperty { Obstacle: not null } && !MayBeNull(property);

    private static bool MayBeNull(ValueMemberSymbol property) => property is MetadataProperty { MayBeNull: true };

    /// <summary>
    /// Finds the properties <paramref name="name"/> that a use on a value of <paramref name="type"/>, an interface of another
    /// assembly, can mean: those of it and the interfaces that it extends that no other one overrides or hides, and that none
    /// implements explicitly.
    /// </summary>
    private List<ValueMemberSymbol> FindPropertiesInInterfaces(MetadataTypeSymbol type, string name)
        =>
        [
            .. WithoutOverridden(type.ExtendedInterfaces.Prepend(type).Select(other => FindOwnProperty(other, name)).OfType<ValueSymbol>())
                .Where(member => FindExplicitInLibrary(type, member) is null)
                .Cast<ValueMemberSymbol>(),
        ];

    /// <summary>
    /// Reports the use at <paramref name="span"/> of <paramref name="property"/> on a value of <paramref name="type"/>, an
    /// interface of another assembly, if it can also mean a property of another interface, as <see cref="ReportAmbiguousProperty"/>
    /// does for a type of the program.
    /// </summary>
    /// <returns>Whether the use can mean each of several properties.</returns>
    private bool ReportAmbiguousPropertyInLibrary(MetadataTypeSymbol type, ValueMemberSymbol property, TextSpan span)
    {
        if (FindPropertiesInInterfaces(type, property.Name).Find(other => other != property && IsAmbiguousWith(other)) is not { } other)
            return false;

        ReportAmbiguousMember(property, other, span);
        return true;

        // With a setter, the types must be the same, and 'String?' is not 'String'. A type that Silk does not support yet cannot
        // be compared. It is certainly another one, but without a setter the property that can be used is taken.
        bool IsAmbiguousWith(ValueMemberSymbol other)
        {
            var hasSetter = property.HasSetter || other.HasSetter;
            return other is MetadataProperty { Obstacle: not null } ? hasSetter
                : hasSetter && MayBeNull(property) != MayBeNull(other) || HaveAmbiguousTypes(property, other);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class, must implement <paramref name="member"/>, a member of an interface which
    /// only the class has, because of what its base classes implement: one explicit implementation whose type or accessors do
    /// not fit, or several for the member and others that .NET cannot implement apart from it, at least one of them explicit.
    /// </summary>
    private bool InheritsWrongImplementation(DeclaredTypeSymbol type, ValueSymbol member)
        => HasExplicitMember(type, member.Name)
            && FindClassImplementations(type, FindSharedMembers(member, type)) switch
            {
                [] => false,
                [var only] => IsExplicit(only) && DeclaringTypeOfMember(only) != type && !Fits(only, member),
                _ => true,
            };

    /// <summary>
    /// Gets the overrides of <paramref name="member"/>, one of an interface, that the others of <paramref name="interfaces"/>,
    /// those of one type, declare, explicit ones included, without those that another one of them overrides. .NET can run only
    /// one.
    /// </summary>
    private static List<ValueSymbol> FindClosestOverrides(IEnumerable<NamedTypeSymbol> interfaces, ValueSymbol member)
    {
        List<ValueSymbol> overrides = [.. interfaces.SelectMany(MembersOf).Where(other => ImplementedBy(other).Contains(member))];
        NamedTypeSymbol[] declaring = [.. overrides.Select(static other => other.ContainingType!)];
        overrides.RemoveAll(overridden => declaring.Any(other => ExtendedBy(other).Contains(overridden.ContainingType)));
        return overrides;
    }

    /// <summary>
    /// Gets the methods and properties that <paramref name="type"/>, one of the program or a .NET interface, declares, with the
    /// explicit implementations.
    /// </summary>
    private static IEnumerable<ValueSymbol> MembersOf(NamedTypeSymbol type) => type switch
    {
        DeclaredTypeSymbol declared => declared.Methods.Concat<ValueSymbol>(declared.Properties).Concat(declared.ExplicitMembers),
        MetadataTypeSymbol dotNet => dotNet.InstanceMembers.Concat(dotNet.ExplicitMembers),
        _ => [],
    };

    private static bool IsExplicit(ValueSymbol member) => ExplicitNameOf(member) is not null;

    private static ExplicitName? ExplicitNameOf(ValueSymbol member) => member switch
    {
        MethodSymbol method => method.ExplicitName,
        PropertySymbol property => property.ExplicitName,
        MetadataMethod method => method.ExplicitName,
        MetadataProperty property => property.ExplicitName,
        _ => null,
    };

    /// <summary>
    /// Gets the interface members that <paramref name="member"/>, a method or property of <paramref name="type"/>, implements
    /// or overrides. If it is marked <c>override</c>, those that the type does not inherit, because they are implemented
    /// explicitly, are among them if the type can implement them again (see <see cref="FindMembersToImplementAgain"/>), unless the
    /// member is there for something else and does not fit them. The same goes for those that base classes implement apart (see
    /// <see cref="IsImplementedApart"/>). Where a type is inferred, it may fit, and is checked once it is known.
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="type">Its type.</param>
    /// <param name="overridden">The member of a base class that it overrides, if there is one.</param>
    /// <param name="canBeAssigned">Whether it can implement a member with a setter.</param>
    private ImmutableArray<ValueSymbol> FindMembersToImplement(
        ValueSymbol member, DeclaredTypeSymbol type, ValueSymbol? overridden = null, bool canBeAssigned = true)
    {
        ImmutableArray<ValueSymbol> inherited = [.. InterfaceMembersLike(member, type).Where(other => canBeAssigned || !HasSetter(other))];
        if (IsMarkedOverride(member) && inherited.Where(other => IsImplementedApart(type, other)).ToHashSet() is { Count: > 0 } apart)
        {
            var rest = inherited.RemoveAll(apart.Contains);
            ImmutableArray<ValueSymbol> related = overridden is null ? rest : rest.Add(overridden);
            if (!related.IsEmpty)
            {
                if (apart.Concat(related).Append(member).Any(static other => !IsTypeKnown(other)))
                    _overridesOfApart.Add((member, type, overridden, canBeAssigned));
                inherited = inherited.RemoveAll(other => apart.Contains(other) && !FindSharedMembers(other, type).All(shared => MayImplement(shared, related)));
            }
        }

        var again = FindMembersToImplementAgain(member, type);
        if (again.IsEmpty)
            return inherited;

        if (!IsMarkedOverride(member))
        {
            _membersBesideExplicit.Add((member, type));
            return inherited;
        }

        var others = overridden is null ? inherited : inherited.Add(overridden);
        var fitting = again.RemoveAll(shared => !shared.All(hidden => MayImplement(hidden, others)));
        if (others.IsEmpty && fitting.IsEmpty)
            return [.. inherited.Union(again.SelectMany(static shared => shared))];

        if (fitting.Length < again.Length)
            _membersBesideExplicit.Add((member, type));
        return [.. inherited.Union(fitting.SelectMany(static shared => shared))];

        bool MayImplement(ValueSymbol hidden, ImmutableArray<ValueSymbol> others)
            => DeclarationObstacleOf(hidden) is null
                && (canBeAssigned || !HasSetter(hidden))
                && (!IsTypeKnown(hidden)
                    || (IsTypeKnown(member) ? Fits(member, hidden) : others.All(other => !IsTypeKnown(other) || CanHaveOneImplementation(other, hidden))));
    }

    /// <summary>
    /// Finds again what the overrides implement for which it depended on types that can only be inferred now, before they are
    /// compared with it.
    /// </summary>
    private void LinkOverridesOfApart()
    {
        List<ValueSymbol> related = [];
        foreach (var (member, _, overridden, _) in _overridesOfApart)
        {
            related.AddRange(ImplementedBy(member));
            for (var inherited = overridden; inherited is not null; inherited = OverriddenBy(inherited))
                related.Add(inherited);
        }

        // Inferring those types may infer that of an override, which is compared at once with what it implements.
        foreach (var (member, type, overridden, _) in _overridesOfApart)
            Link(member, type, overridden, []);
        foreach (var other in related)
            _ = TypeOf(other);

        foreach (var (member, type, overridden, canBeAssigned) in _overridesOfApart.ToList())
        {
            Link(member, type, overridden, FindMembersToImplement(member, type, overridden, canBeAssigned));
            // One that fits what it overrides fits these, too.
            if (overridden is null && IsTypeInferred(member) && IsTypeKnown(member) && !FitsImplemented(member, TypeOf(member), _programDiagnostics))
                _failedOverrides.Add(member);
        }

        static void Link(ValueSymbol member, DeclaredTypeSymbol type, ValueSymbol? overridden, ImmutableArray<ValueSymbol> implemented)
        {
            implemented = implemented.RemoveAll(static other => DeclarationObstacleOf(other) is not null);
            if (member is PropertySymbol property)
                property.Implement([.. implemented.Cast<ValueMemberSymbol>()]);
            else
                Implement((MethodSymbol)member, type, implemented, overridden as FunctionSymbol);
        }
    }

    /// <summary>
    /// Gets the interface members like <paramref name="member"/> that <paramref name="type"/> does not inherit, because a base
    /// class or an interface implements them explicitly, but can implement again, because it lists an interface of them or because
    /// it is a .NET interface that implements them. Those that .NET cannot implement apart from one another are together.
    /// </summary>
    private ImmutableArray<ImmutableArray<ValueSymbol>> FindMembersToImplementAgain(ValueSymbol member, DeclaredTypeSymbol type)
    {
        List<ValueSymbol> hidden =
        [
            .. type.AllInterfaces
                .SelectMany(PublicMembersOf)
                .Where(other => other.Name == member.Name
                    && AreSameMember(other, member)
                    && (FindExplicitImplementation(type, other) is { } known ? DeclaringTypeOfMember(known) != type : FindSettlingInterface(type, other) is not null)),
        ];
        if (hidden.Count == 0)
            return [];

        HashSet<TypeSymbol> listed = [.. type.Interfaces.SelectMany(static listed => ExtendedBy(listed).Prepend(listed))];
        var found = ImmutableArray.CreateBuilder<ImmutableArray<ValueSymbol>>();
        while (hidden is [var first, ..])
        {
            var shared = FindSharedMembers(first, type);
            hidden.RemoveAll(shared.Contains);
            if (shared.Any(other => listed.Contains(OwnerOf(other))) || FindSettlingInterface(type, first) is not null)
                found.Add(shared);
        }

        return found.DrainToImmutable();
    }

    /// <summary>
    /// Reports the members that have the parameters and the type of one that is implemented explicitly, and that their type
    /// would implement again if they were marked <c>override</c> (rule 4.10.6), once the types of all can be inferred. Where a
    /// type has an error, the member may be meant to be apart. Those that the runtime would take for another one are reported
    /// too (see <see cref="ReportTakenForSettled"/>).
    /// </summary>
    private void CheckMembersBesideExplicit()
    {
        foreach (var (member, type) in _membersBesideExplicit.Where(beside => !_failedOverrides.Contains(beside.Member) && TypeOf(beside.Member) != TypeSymbol.Error))
        {
            var again = FindMembersToImplementAgain(member, type);
            var fitting = again.FirstOrDefault(shared
                => shared.All(other => DeclarationObstacleOf(other) is null && TypeOf(other) != TypeSymbol.Error && Fits(member, other)));
            if (!fitting.IsDefault && !IsMarkedOverride(member))
                ReportMissingOverride(member, fitting[0], type);
            else
                ReportTakenForSettled(member, type, again);
        }
    }

    private static bool IsMarkedOverride(ValueSymbol member) => member is MethodSymbol { IsOverride: true } or PropertySymbol { IsOverride: true };

    /// <summary>
    /// Gets whether <paramref name="member"/> has the type and the setter that <paramref name="implemented"/> needs.
    /// </summary>
    private bool Fits(ValueSymbol member, ValueSymbol implemented)
    {
        var (type, expected) = (TypeOf(member), TypeOf(implemented));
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
        var includesOwn = !(isSuper && IsIn(type, site.Scope));
        var members = type.AllInterfaces
            .SelectMany(PublicMembersOf)
            .Where(member => member.Name == name && IsVisible(member, site))
            .OrderByDescending(member => member is FunctionSymbol == isCall);
        foreach (var member in members)
        {
            if (FindExplicitImplementation(type, member, includesOwn) is not { } found)
            {
                if (FindSettlingInterface(type, member, includesOwn) is not { } settling)
                    continue;

                if (!IsInConflict(type, member))
                    ReportSettledMember(settling, member, isSuper, span, site.Scope);
                return true;
            }

            // Which implementation it has may have been reported.
            if (!IsInConflict(type, member))
            {
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.ExplicitMemberUsedOnType,
                    span,
                    NotesAt(found, type),
                    OwnerNameOf(found, type),
                    found.Name,
                    ExplicitNameOf(found)!.Interface,
                    InterfaceInCode(found, type.AllInterfaces, site.Scope));
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Reports the use at <paramref name="span"/> of a member <paramref name="name"/> on a value of <paramref name="type"/> as
    /// <see cref="ReportExplicitMember"/> does, if the type is an interface of another assembly. The use is in <paramref name="scope"/>.
    /// </summary>
    private bool ReportExplicitInLibrary(MetadataTypeSymbol type, string name, TextSpan span, Scope scope)
    {
        if (!type.IsInterface
            || ExtendedBy(type)
                .SelectMany(PublicMembersOf)
                .Where(member => member.Name == name)
                .Select(member => FindExplicitInLibrary(type, member))
                .FirstOrDefault(static found => found is not null) is not { } found)
        {
            return false;
        }

        _diagnostics.Report(
            DiagnosticDescriptors.Binder.ExplicitMemberUsedOnType,
            span,
            OwnerOf(found).Name,
            found.Name,
            ExplicitNameOf(found)!.Interface,
            InterfaceInCode(found, ExtendedBy(type), scope));
        return true;
    }

    /// <summary>
    /// Gets the interface that <paramref name="implementation"/>, an explicit one, is for, as code in <paramref name="scope"/>
    /// writes it. It is one of <paramref name="interfaces"/>.
    /// </summary>
    private string InterfaceInCode(ValueSymbol implementation, IEnumerable<NamedTypeSymbol> interfaces, Scope scope)
    {
        var name = ExplicitNameOf(implementation)!.FullInterface;
        return TokenSpelling.InCode(NameIn(interfaces.First(@interface => @interface.FullName == name), scope));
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
    /// An override in an interface is called through what it overrides, which is matched itself.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="member">The interface member.</param>
    /// <param name="implementation">Its implementation, in the type, a base class or an interface.</param>
    /// <param name="forwarders">The methods that call the <c>private</c> implementations from other types, to which one can be added.</param>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesToExplicit(
        DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol implementation, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        foreach (var (slot, running) in MethodsToMatch(member, implementation).Where(static pair => pair.Member.CalledThrough.IsEmpty))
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
                yield return (slot, ForwarderTo(running, forwarders));
            }
        }
    }

    /// <summary>
    /// Gets the method that other types call to run <paramref name="implementation"/>, a method or accessor that implements one
    /// of an interface explicitly, and adds it to the type and to <paramref name="forwarders"/> if there is none yet.
    /// </summary>
    private static FunctionSymbol ForwarderTo(FunctionSymbol implementation, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        if (implementation is MetadataMethod { Body: { } body })
            return body;

        if (!forwarders.TryGetValue(implementation, out var forwarder))
        {
            forwarder = MethodSymbol.CreateForwarder(implementation);
            forwarders.Add(implementation, forwarder);
            implementation.EnclosingType!.Forwarders = implementation.EnclosingType.Forwarders.Add((forwarder, implementation));
        }

        return forwarder;
    }

    /// <summary>
    /// Gets the interfaces whose members .NET matches with those of the class <paramref name="type"/> although neither lists
    /// nor implements them again. If the base class is <c>abstract</c>, .NET looks again for each member that no class
    /// implements, also for one that an interface implements explicitly, and would take a public method of the class for it.
    /// </summary>
    private IEnumerable<NamedTypeSymbol> InterfacesMatchedAgain(DeclaredTypeSymbol type)
        => BaseClassOf(type) is not { IsAbstract: true }
            ? []
            : type.AllInterfaces.Where(inherited => PublicMembersOf(inherited).Any(member => !ImplementedBy(member).Any()
                && FindExplicitImplementation(type, member) is { } implementation
                && implementation.ContainingType is { IsInterface: true }
                && MethodsToMatch(member, implementation).Any(pair => HasVirtualMethodLike(type, pair.Member, until: null))));

    /// <summary>
    /// Gets the bridges that <paramref name="type"/>, a class, needs because .NET would take its public methods for members of
    /// interfaces that only its .NET base class has. They do not implement them (rule 4.10.3), but if the base class is
    /// <c>abstract</c>, .NET looks again for each member that no class implements. The bridge runs the default of the interfaces.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesToDefaultsOfDotNetBase(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase, BaseType: ClassSymbol { IsAbstract: true } or MetadataTypeSymbol { Kind: MetadataTypeKind.AbstractClass } })
            return [];

        ImmutableArray<NamedTypeSymbol> interfaces = [.. InterfacesOfDotNetBase(type)];
        return interfaces.Except(type.AllInterfaces)
            .SelectMany(PublicMembersOf)
            .Where(member => !ImplementedBy(member).Any() && DeclarationObstacleOf(member) is null)
            .SelectMany(member => FindRunning(member) is { } running ? MethodsToMatch(member, running) : [])
            .Where(pair => pair.Implementation is { IsAbstract: false }
                && pair.Member is MetadataMethod slot
                && HasVirtualMethodLike(type, slot, until: null)
                && !dotNetBase.Implements(slot)
                // No program can name the other body that an interface of C# gives it.
                && !interfaces.Any(other => UnnamedOverridesOf(type, other).Any(own => own.Overridden == slot) && other is MetadataTypeSymbol { IsSilkInterface: false }));

        // An override without a body takes the default away.
        ValueSymbol? FindRunning(ValueSymbol member)
            => FindClosestOverrides(interfaces, member) is { Count: > 0 } overrides ? overrides.Find(static own => !IsAbstract(own)) : member;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> or one of its base classes before <paramref name="until"/> declares a virtual method
    /// that .NET takes for <paramref name="function"/>.
    /// </summary>
    private bool HasVirtualMethodLike(DeclaredTypeSymbol type, FunctionSymbol function, TypeSymbol? until)
    {
        for (var current = type; current is not null && current != until; current = BaseClassOf(current))
        {
            if (FunctionsNamed(current, function.Name).Any(own => own.IsVirtual && HasRuntimeSignatureOf(own, function)))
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
        if (!type.AllInterfaces.SelectMany(MembersOf).Any(IsExplicit))
            return;

        foreach (var member in type.AllInterfaces.SelectMany(PublicMembersOf).Where(static member => !ImplementedBy(member).Any()))
        {
            if (FindClosestOverrides(type.AllInterfaces, member) is not [var first, .., var second] overrides
                || !overrides.Exists(IsExplicit)
                || FindExplicitImplementation(type, member) is not { } running
                || running.ContainingType is not { IsInterface: true } declaring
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
    private readonly record struct ExplicitTarget(ExplicitName Name, NamedTypeSymbol? Interface);
}
