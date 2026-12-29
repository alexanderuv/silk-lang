using System.Collections.Immutable;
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

namespace Silk.Compiler.Binding;

/// <summary>
/// The members that implement one of an interface explicitly, for that interface only, and the interface members
/// that a type does not inherit because of them.
/// </summary>
internal sealed partial class Binder
{
    // The explicit implementations that each type declares, in source order, with the interface before their names. What they
    // implement is known only once every interface has its members.
    private readonly Dictionary<DeclaredTypeSymbol, List<(ValueSymbol Member, NamedTypeSymbol Interface)>> _explicitMembersToAdd = [];
    // The members that are like one which a base class or an interface implements explicitly, which their type can implement
    // again and which they do not implement, with that type. The types of both tell whether that is right.
    private readonly List<(ValueSymbol Member, DeclaredTypeSymbol Type)> _membersBesideExplicit = [];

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
        if (named is NamedTypeSymbol { IsInterface: true } @interface && type.Interfaces.Any(listed => listed.AllInterfaces.Prepend(listed).Contains(@interface)))
            return new ExplicitTarget(new ExplicitName(written, @interface.FullName, member), @interface);

        // The member may be meant to be one of the type. That is not always reported here.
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
            return;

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
        BindModifiers(parameter.Modifiers);
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.ExplicitPropertyInConstructor, parameter.Name.Span, $"{WrittenName(explicitInterface.Type)}.{parameter.Name.Value}", type.Name);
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
                failed.Add(NameOf(member));
        }

        foreach (var name in failed)
            DeclareFailedMember(type, name);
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
                var declared = meant is [var only] ? $"; '{OwnerNameOf(only, type)}' declares '{TokenSpelling.InCode(only.Name)}{ParametersOrTypeInCode(only, type)}'" : "";
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.ExplicitMemberImplementsNothing, span, [.. similar.SelectMany(other => NotesAt(other, type))], name.Interface, name.Name, declared);
            }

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
                // Two of them would be compared by reference.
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
    /// Gets <paramref name="member"/>, one of an interface that <paramref name="type"/> has, and all those of its interfaces
    /// that .NET cannot implement apart from it, because one overrides the other or both override the same one. They have the
    /// same name and parameters.
    /// </summary>
    private static ImmutableArray<ValueSymbol> FindSharedMembers(ValueSymbol member, NamedTypeSymbol type)
        => InterfaceMembers.FindShared(member, (type is DeclaredTypeSymbol declared ? declared.AllInterfaces : InterfacesOf(type)).SelectMany(PublicMembersOf));

    /// <summary>
    /// Gets what <see cref="FindSharedMembers"/> does, also among the interfaces that <paramref name="type"/> has only from its
    /// .NET base class. It has them itself once it lists one of them.
    /// </summary>
    private static ImmutableArray<ValueSymbol> FindSharedMembersWithBase(ValueSymbol member, DeclaredTypeSymbol type)
        => InterfaceMembers.FindShared(member, type.AllInterfaces.Union(InterfacesOfDotNetBase(type)).SelectMany(PublicMembersOf));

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

        // One that implements the property for several members has a setter if any of them has. One with a body in an interface is computed.
        var keyword = member is FunctionSymbol ? "func" : type is InterfaceSymbol || FindSharedMembersWithBase(member, type).Any(HasSetter) ? "var" : "let";
        return (list, $"override {keyword} {TokenSpelling.InCode($"{@interface}.{member.Name}")}{parameters}");
    }

    /// <summary>
    /// Finds the explicit implementation that runs for <paramref name="member"/>, one of an interface, in the objects of
    /// <paramref name="type"/>, which then does not have <paramref name="member"/> among its own members: the one that the type
    /// declares, or the one of the closest base class, unless a member of a class in between implements it again, and
    /// otherwise the most specific one of an interface, unless the type has a member of its own that comes before every
    /// default. Where the base classes implement members apart that the type has together, it is one of theirs,
    /// although the type must implement them again (see <see cref="InheritsWrongImplementation"/>).
    /// </summary>
    /// <param name="type">The type, which has the interface.</param>
    /// <param name="member">The method or property.</param>
    /// <param name="includesOwn">Whether one that <paramref name="type"/> declares itself counts, which <c>super</c> passes over.</param>
    /// <returns>The implementation, or <see langword="null"/> if none is explicit.</returns>
    private ValueSymbol? FindExplicitImplementation(NamedTypeSymbol type, ValueSymbol member, bool includesOwn = true)
    {
        if (!HasExplicitMember(type, member.Name))
            return null;

        var shared = FindSharedMembers(member, type);
        if (FindClassImplementations(type, shared, includesOwn) is { IsEmpty: false } implementing)
        {
            if (implementing is [var only])
                return IsExplicit(only) ? only : null;

            // None of several is for the type, which does not inherit the member either. That of the closest class stands for them.
            var closest = implementing.FirstOrDefault(IsExplicit);
            return implementing.FirstOrDefault(own => IsExplicit(own) && own.ContainingType == closest?.ContainingType && ImplementedBy(own).Contains(member)) ?? closest;
        }

        return FindClosestOverrides(type.AllInterfaces, member).Find(IsExplicit) is { } implementation
            && !ComesBeforeDefault(type, FindFirstWith(shared, type), member, shared, implementation.ContainingType!, MethodsToMatch(member, implementation).Select(static pair => pair.Member))
                ? implementation
                : null;
    }

    /// <summary>
    /// Finds the members of <paramref name="type"/> and its base classes that implement <paramref name="shared"/>, interface
    /// members that .NET cannot implement apart from one another in the type (see <see cref="FindSharedMembers"/>). There are
    /// several where the base classes lack the interface that joins the members and implement them apart. The type then needs
    /// one of its own. Those of the closest classes come first.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="shared">The interface members. One that a class declares for the first of them comes before its others.</param>
    /// <param name="includesOwn">Whether one that <paramref name="type"/> declares itself counts.</param>
    /// <param name="includesInherited">
    /// Whether a member counts that a class inherits, so that no <c>override</c> says that it implements one of an interface
    /// which the class lists. That infers the types of the members.
    /// </param>
    private ImmutableArray<ValueSymbol> FindClassImplementations(
        NamedTypeSymbol type, ImmutableArray<ValueSymbol> shared, bool includesOwn = true, bool includesInherited = false)
    {
        List<ValueSymbol> found = [];
        Queue<(NamedTypeSymbol Type, ImmutableArray<ValueSymbol> Shared)> pending = new([(type, shared)]);
        while (pending.TryDequeue(out var next))
        {
            var (current, members) = next;
            var inLibrary = FindInLibrary(current, members);
            if (includesOwn || current != type)
            {
                ValueSymbol[] own = [.. (current is MetadataTypeSymbol library ? library.ExplicitMembers : MembersOf(current)).Where(own => ImplementedBy(own).Any(members.Contains))];
                if ((Array.Find(own, own => ImplementedBy(own).Contains(members[0])) ?? own.FirstOrDefault()) is { } closest)
                {
                    found.Add(closest);
                    continue;
                }

                if (inLibrary is not null && ((MetadataTypeSymbol)current).HasPublicMemberFor(members))
                {
                    found.Add(inLibrary);
                    continue;
                }
            }

            var baseClass = SilkBaseClassOf(current);
            List<ValueSymbol> ofBase = [.. members.Where(member => baseClass?.AllInterfaces.Contains(member.ContainingType) is true)];
            // Only the class that has the interface first can implement it with a member that it inherits. Where the .NET base class
            // has it too, that is so for one of a class of Silk between them.
            if (includesInherited
                && ofBase.Count == 0
                && (inLibrary ?? FindInherited(current, members[0])) is { } inherited
                && inherited.ContainingType != current
                && (IsBelowDotNet(current, inherited)
                    || !members.Any(member => HasDotNetInterface(current, member.ContainingType)
                        || (current as MetadataTypeSymbol)?.ClosestOutsideSilk?.Supertypes.Types.Contains(member.ContainingType) is true))
                && members.All(member => CanImplement(inherited, member)))
            {
                found.Add(inherited);
            }

            // The base class can have the members apart.
            while (ofBase is [var first, ..])
            {
                var together = InterfaceMembers.FindShared(first, ofBase);
                ofBase.RemoveAll(together.Contains);
                pending.Enqueue((baseClass!, together));
            }
        }

        return [.. found.Distinct()];

        // One that the type declares itself does not stand in the way of what it inherits either, if it does not count.
        ValueSymbol? FindInherited(NamedTypeSymbol current, ValueSymbol member)
            => current == type && type is DeclaredTypeSymbol declared ? FindMemberLike(declared, member, includesOwn: includesOwn) : FindMemberLike(current, member);

        // Finds the public member of a class of a library that fits the given ones, or what overrides it in the subclasses. That
        // infers no types.
        ValueSymbol? FindInLibrary(NamedTypeSymbol current, ImmutableArray<ValueSymbol> members)
            => current is not MetadataTypeSymbol || FindMemberLike(current, members[0]) is not { } like || !members.All(member => CanImplement(like, member)) ? null
                : type is DeclaredTypeSymbol declared ? MembersLike(declared, members[0]).FirstOrDefault(IsPublicInstanceMember)
                : FindMemberLike(type, members[0]);
    }

    /// <summary>
    /// Finds the class that has an interface of <paramref name="shared"/> first: <paramref name="type"/> or one of its base
    /// classes in the program. Its members implement those of the interface also where it inherits them.
    /// </summary>
    private static NamedTypeSymbol FindFirstWith(ImmutableArray<ValueSymbol> shared, NamedTypeSymbol type)
    {
        var first = type;
        while (first is DeclaredTypeSymbol declared && BaseClassOf(declared) is { } baseClass && shared.Any(other => baseClass.IsOrImplements(other.ContainingType!)))
            first = baseClass;
        return first;
    }

    /// <summary>
    /// Gets the class that <paramref name="type"/> extends, of the program or of another assembly, or <see langword="null"/>
    /// if there is none, or if it is one of an assembly that is not from Silk and <paramref name="type"/> is not of the program.
    /// </summary>
    private static NamedTypeSymbol? SilkBaseClassOf(NamedTypeSymbol type)
        => type is DeclaredTypeSymbol declared ? BaseClassOf(declared) ?? (NamedTypeSymbol?)(type as ClassSymbol)?.DotNetBaseClass : ((MetadataTypeSymbol)type).SilkBaseClass;

    /// <summary>
    /// Gets whether <paramref name="type"/> has a member apart from its interfaces that comes before the body which
    /// <paramref name="overriding"/>, another interface, gives to <paramref name="methods"/>, those of <paramref name="member"/>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="first">The one of it and its base classes that has the member first (see <see cref="FindFirstWith"/>).</param>
    /// <param name="member">The method or property of an interface.</param>
    /// <param name="shared">Those that .NET cannot implement apart from it, and itself.</param>
    /// <param name="overriding">The interface with the body.</param>
    /// <param name="methods">The methods or accessors that the body is for.</param>
    private bool ComesBeforeDefault(
        NamedTypeSymbol type, NamedTypeSymbol first, ValueSymbol member, ImmutableArray<ValueSymbol> shared, NamedTypeSymbol overriding, IEnumerable<FunctionSymbol> methods)
    {
        // Where a library class has the interface already, only an 'override' implements the member again, so no unrelated one of
        // a class between does. Nor does one below a class of C# that has it.
        var libraryClass = type as MetadataTypeSymbol ?? (type as ClassSymbol)?.DotNetBaseClass;
        if (first is DeclaredTypeSymbol declaring
            && !HasDotNetInterface(declaring, overriding)
            && !shared.Any(other => libraryClass?.AllInterfaces.Contains(other.ContainingType) is true))
        {
            return InheritsMemberLike(declaring, member) ? InheritsImplementation(type, declaring, member, shared) : IsImplementedByDotNet(declaring, member);
        }

        if (libraryClass!.Assembly.IsSilk && CanCompareTypes(shared) && FindMemberLike(libraryClass, member) is not null)
            return InheritsImplementation(type, libraryClass, member, shared);

        return methods.SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method))
            .Any(called => called is MetadataMethod dotNet && (libraryClass.Implements(dotNet) || libraryClass.DiffersInNull(dotNet)));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> inherits an implementation of <paramref name="shared"/>, interface members that .NET
    /// cannot implement apart from one another. A base class can have implemented some of them. A member that fits none is
    /// unrelated. Where a type that this depends on cannot be inferred yet, each member counts as unrelated to the
    /// overrides that are bound, and as an implementation to a use whose type is being inferred, which can need its default
    /// values (see <see cref="CheckAssumedDefaults"/>).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="first">The one of it and its base classes that has the members first. It inherits a member like them.</param>
    /// <param name="member">One of <paramref name="shared"/>.</param>
    /// <param name="shared">The interface members.</param>
    private bool InheritsImplementation(NamedTypeSymbol type, NamedTypeSymbol first, ValueSymbol member, ImmutableArray<ValueSymbol> shared)
    {
        if (!CanCompareTypes(first is DeclaredTypeSymbol declaring ? shared.Concat(MembersLike(declaring, member)) : shared))
            return _areAllDeclared;

        if (!FindClassImplementations(type, shared, includesOwn: false, includesInherited: true).IsEmpty)
            return true;

        // What the .NET base class runs for an interface of its own comes before a default, too. So does a member of C# with
        // exactly the type that may be null or lacks an accessor, which is an error. One that can implement the most
        // specific of the members, but has a setter and so does not fit the others, is unrelated.
        var mostSpecific = shared.Aggregate(member, (most, other) => HasMoreSpecificType(other, most) ? other : most);
        return (first as MetadataTypeSymbol ?? (first as ClassSymbol)?.DotNetBaseClass) is { } dotNetBase
            && (shared.Any(IsRunByDotNet)
                || FindMemberLike(first, member) is { ContainingType: MetadataTypeSymbol { Assembly.IsSilk: false } } inherited
                    && HasTypeOf(inherited, mostSpecific, dotNetBase)
                    && (!CanImplement(inherited, mostSpecific) || shared.All(other => CanImplement(inherited, other))));

        bool IsRunByDotNet(ValueSymbol other) => first is DeclaredTypeSymbol declared
            ? HasDotNetInterface(declared, other.ContainingType) && IsImplementedByDotNet(declared, other)
            : dotNetBase.ClosestOutsideSilk is { } dotNet && SlotsOf(other).Any(slot => slot is MetadataMethod method && dotNet.Implements(method));
    }

    /// <summary>
    /// Gets whether the types of <paramref name="members"/> are known or can be inferred now. While another type is being
    /// inferred, that could make a cycle.
    /// </summary>
    private bool CanCompareTypes(IEnumerable<ValueSymbol> members) => _areAllDeclared && _inference.Current is null || members.All(IsTypeKnown);

    /// <summary>
    /// Gets whether <paramref name="type"/>, one of its base classes or one of its interfaces implements a member
    /// <paramref name="name"/> explicitly. Few types do, and what comes after this check compares all their interface members.
    /// </summary>
    private static bool HasExplicitMember(NamedTypeSymbol type, string name)
    {
        for (var current = type as DeclaredTypeSymbol; current is not null; current = BaseClassOf(current))
        {
            if (current.ExplicitMembers.Any(IsNamed))
                return true;
        }

        if ((type as MetadataTypeSymbol ?? (type as ClassSymbol)?.DotNetBaseClass)?.InheritedExplicitMembers.Any(IsNamed) is true)
            return true;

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
        => type is { IsInterface: true } && type.AllInterfaces.Prepend(type) is var interfaces && interfaces.Any(static own => own is MetadataTypeSymbol { ExplicitMembers.IsEmpty: false })
            ? FindClosestOverrides(interfaces, member).Find(IsExplicit)
            : null;

    /// <summary>
    /// Gets whether the values of <paramref name="type"/>, if it is an interface of another assembly, do not have
    /// <paramref name="member"/>, one of it or an interface that it extends, because it is implemented for that interface only,
    /// as <see cref="IsOnlyInInterface"/> does for a type of the program.
    /// </summary>
    private bool IsOnlyInInterfaceOfLibrary(MetadataTypeSymbol? type, ValueSymbol member)
        => type is { IsInterface: true } && (FindExplicitInLibrary(type, member) is not null || FindBodyBesideAnother(type, member) is not null);

    /// <summary>
    /// Gets whether a use of <paramref name="property"/>, one that <paramref name="type"/> declares or inherits, does not mean
    /// it if the type is an interface of another assembly. Another one of its interfaces overrides or hides it, implements it
    /// explicitly, or has a property of the name that says more: it has more accessors, or a more specific type.
    /// One that a program can use comes before any other.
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
        => CanBeRead(property) == CanBeRead(other) ? HasMoreAccessorsOrMoreSpecificType(property, other) : CanBeRead(property);

    /// <summary>
    /// Gets whether a program can read <paramref name="property"/>, one of an interface of another assembly: Silk supports its
    /// type.
    /// </summary>
    private static bool CanBeRead(ValueMemberSymbol property) => property is not MetadataProperty { Obstacle: not null };

    /// <summary>
    /// Finds the properties <paramref name="name"/> that a use on a value of <paramref name="type"/>, an interface of another
    /// assembly, can mean: those of it and the interfaces that it extends that no other one overrides or hides, as a <c>new</c>
    /// method of C# does too, and that none implements explicitly.
    /// </summary>
    private List<ValueMemberSymbol> FindPropertiesInInterfaces(MetadataTypeSymbol type, string name)
        =>
        [
            .. WithoutOverridden(type.ExtendedInterfaces.Prepend(type).Select(other => FindOwnProperty(other, name)).OfType<ValueSymbol>())
                .Where(member => !IsOnlyInInterfaceOfLibrary(type, member)
                    && !type.ExtendedInterfaces.Prepend(type).Any(other => other.ExtendedInterfaces.Contains(member.ContainingType) && HasMethodInLibrary(type, other, name)))
                .Cast<ValueMemberSymbol>(),
        ];

    /// <summary>
    /// Reports the use at <paramref name="span"/> of <paramref name="property"/> on a value of <paramref name="type"/>, an
    /// interface of another assembly, if it can also mean a property of another interface, as <see cref="ReportAmbiguousProperty"/>
    /// does for a type of the program.
    /// </summary>
    /// <returns>Whether the use can mean each of several properties.</returns>
    private bool ReportAmbiguousPropertyInLibrary(MetadataTypeSymbol type, ValueMemberSymbol property, TextSpan span, Scope scope)
    {
        if (FindPropertiesInInterfaces(type, property.Name).Find(other => other != property && IsAmbiguousWith(other)) is not { } other)
            return false;

        ReportAmbiguousMember(property, other, span, scope);
        return true;

        // With a setter, the types must be the same, and 'String?' is not 'String'. A type that Silk does not support yet cannot
        // be compared. It is certainly another one, but without a setter the property that can be used is taken.
        bool IsAmbiguousWith(ValueMemberSymbol other)
        {
            var hasSetter = property.HasSetter || other.HasSetter;
            return other is MetadataProperty { Obstacle: not null } ? hasSetter
                : HaveAmbiguousTypes(property, other) || HaveNoAccessorInCommon(property, other);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class, must implement <paramref name="member"/>, a member of an interface which
    /// only the class has, because of what its base classes implement: one explicit implementation whose type or accessors do
    /// not fit, or several for the member and others that .NET cannot implement apart from it, at least one of them explicit. It
    /// must also do so if a base class that is not from Silk implements what the member overrides, and that does not fit.
    /// </summary>
    private bool InheritsWrongImplementation(DeclaredTypeSymbol type, ValueSymbol member)
        => HasExplicitMember(type, member.Name)
            && FindClassImplementations(type, FindSharedMembers(member, type), includesInherited: true) switch
            {
                [] => false,
                [var only] => IsExplicit(only) && only.ContainingType != type && !FitsAsDeclared(only, member),
                _ => true,
            }
            || IsImplementedApartByDotNet(type, member)
            || KeepsWrongImplementationOfDotNet(type, member);

    /// <summary>
    /// Gets whether the closest base class of <paramref name="type"/> that is not from Silk implements <paramref name="member"/>,
    /// one of an interface, and others that .NET cannot implement apart from it with several members: with a public one that of
    /// an interface which only <paramref name="type"/> or a class of Silk between the two has, and with another that of an
    /// interface of its own. An explicit default that runs for <paramref name="member"/> counts like that public member. Without
    /// either, what the class has for its own interfaces does not count.
    /// </summary>
    private bool IsImplementedApartByDotNet(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (type is not ClassSymbol { DotNetBaseClass.ClosestOutsideSilk: { } dotNet } || !type.AllInterfaces.Any(dotNet.Supertypes.Types.Contains))
            return false;

        var shared = FindSharedMembers(member, type);
        ImmutableArray<ValueSymbol> ofDotNet = [.. shared.Where(other => dotNet.Supertypes.Types.Contains(other.ContainingType))];
        // An interface that only overrides the member adds no slot, so it joins nothing.
        if (ofDotNet.IsEmpty || !shared.Any(HasSlotOfSilk))
            return false;

        // One with an error is reported itself, and what implements it is not known.
        if (shared.Any(static other => TypeOf(other) == TypeSymbol.Error))
            return false;

        // 'FindClassImplementations' passes over what the type inherits from the .NET class if the type is the first to list the
        // other interface, because the .NET class has one of the interfaces.
        var implementing = FindClassImplementations(type, shared, includesInherited: true);
        if (implementing.IsEmpty)
        {
            // The type can also have a member that fits only some of them, and so implements none.
            if (FindExplicitImplementation(type, member) is not null)
                return ofDotNet.SelectMany(SlotsOf).OfType<MetadataMethod>().Any(dotNet.Implements);

            implementing = [.. shared.Where(HasSlotOfSilk).Select(other => FindFittingMember(type, other)).OfType<ValueSymbol>().Distinct()];
        }

        return implementing
            .Where(own => !IsBelowDotNet(type, own))
            .Any(own => ofDotNet.Any(other => RunsAnother(dotNet, other, own)));

        bool HasSlotOfSilk(ValueSymbol other) => SlotsOf(other).Any(slot => !dotNet.Supertypes.Types.Contains(slot.ContainingType));
    }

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
                    .Where(slot => dotNet.Supertypes.Types.Contains(slot.DeclaringType) && dotNet.Implements(slot))
                    .Select(slot => (Slot: slot, HasOtherType: slot.ReturnType.DotNetType != method.ReturnType.DotNetType, DiffersInNull: DiffersInNull(type, slot, member.ContainingType!, MemberFit.IsNeverNull(method)))))
                .Where(static slot => slot.HasOtherType || slot.DiffersInNull)
                .Select(static slot => (slot.Slot, slot.DiffersInNull)),
        ];
        var isApart = FindKeptImplementations(type, member).Length > 1;
        var isNull = MayBeNullBesideExplicitOverride(type, dotNet, member);
        if (slots.IsEmpty && !isApart && !isNull)
            return false;

        // One with an error is reported itself, and what implements it is not known.
        var shared = FindSharedMembers(member, type);
        if (shared.Any(static other => TypeOf(other) == TypeSymbol.Error)
            || FindClassImplementations(type, shared, includesInherited: true).Any(own => IsBelowDotNet(type, own)))
        {
            return false;
        }

        if (isApart || isNull)
            return true;

        ImmutableArray<ValueSymbol> fitting =
        [
            .. MembersLike(type, member).Where(own => !IsBelowDotNet(type, own) && IsPublicInstanceMember(own) && CanImplement(own, member)),
        ];
        // One that differs in null fits only as a 'T' of a generic class, which is reported as such unless another member hides it.
        return slots.Any(slot => !(slot.DiffersInNull ? fitting.Take(1) : fitting).Any(own => IsRunFor(slot.Method, own)));

        bool IsRunFor(MetadataMethod slot, ValueSymbol own)
            => MethodsToMatch(member, own)
                .Where(pair => pair.Member.CalledThrough.Contains(slot))
                .Any(pair => pair.Implementation is MetadataMethod method && dotNet.Runs(method, slot));
    }

    /// <summary>
    /// Gets whether <paramref name="member"/>, one that <paramref name="type"/> declares or inherits, belongs to a class of Silk
    /// below the closest base class that is not. One of a class of Silk further up counts as one of that base class.
    /// </summary>
    private static bool IsBelowDotNet(NamedTypeSymbol type, ValueSymbol member)
        => member.ContainingType is not MetadataTypeSymbol declaring
            || (type as MetadataTypeSymbol ?? (type as ClassSymbol)?.DotNetBaseClass)?.SilkClasses.Contains(declaring) is true;

    /// <summary>
    /// Gets the overrides of <paramref name="member"/>, one of an interface, that the others of <paramref name="interfaces"/>,
    /// those of one type, declare, explicit ones included, without those that another one of them overrides. .NET can run only
    /// one.
    /// </summary>
    private static List<ValueSymbol> FindClosestOverrides(IEnumerable<NamedTypeSymbol> interfaces, ValueSymbol member)
    {
        List<ValueSymbol> overrides = [.. interfaces.SelectMany(MembersOf).Where(other => ImplementedBy(other).Contains(member))];
        NamedTypeSymbol[] declaring = [.. overrides.Select(static other => other.ContainingType!)];
        overrides.RemoveAll(overridden => declaring.Any(other => other.AllInterfaces.Contains(overridden.ContainingType)));
        return overrides;
    }

    /// <summary>
    /// Finds the default that runs for <paramref name="member"/>, one of an interface, in the objects of a type with
    /// <paramref name="interfaces"/> if no class implements it. If an override without a body takes away the default of any member
    /// that .NET cannot implement apart from this one, there is none for all of them: the type must implement them together.
    /// </summary>
    /// <returns>The member itself or an override, or <see langword="null"/> if there is no default.</returns>
    private static ValueSymbol? FindDefaultAmong(ImmutableArray<NamedTypeSymbol> interfaces, ValueSymbol member)
    {
        List<ValueSymbol> withoutBody =
        [
            .. InterfaceMembers.FindShared(member, interfaces.SelectMany(PublicMembersOf)).Where(static shared => IsAbstract(shared) && ImplementedBy(shared).Any()),
        ];
        // One that another interface overrides again takes nothing away.
        if (withoutBody.Count > 0 && withoutBody.Except(interfaces.SelectMany(MembersOf).SelectMany(ImplementedBy)).Any())
            return null;

        return FindDefaultApart(interfaces, member);
    }

    /// <summary>
    /// Does what <see cref="FindDefaultAmong"/> does for a member that the type has only from a base class which is not from Silk.
    /// Such a class can implement each member apart, so an override without a body takes away only the defaults of what it
    /// overrides itself.
    /// </summary>
    private static ValueSymbol? FindDefaultApart(ImmutableArray<NamedTypeSymbol> interfaces, ValueSymbol member)
    {
        var overrides = FindClosestOverrides(interfaces, member);
        return overrides.Exists(IsAbstract) ? null
            : overrides is [var first, ..] ? first
            : IsAbstract(member) ? null : member;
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

    /// <summary>
    /// Gets the interface members that <paramref name="member"/>, a method or property of the class or struct
    /// <paramref name="type"/>, implements. For a public one of another assembly, .NET finds them by its name and signature.
    /// </summary>
    private IEnumerable<ValueSymbol> ImplementedIn(NamedTypeSymbol type, ValueSymbol member)
        => type is MetadataTypeSymbol && !IsExplicit(member)
            ? InterfaceMembersToRun(type, member.Name).Where(inherited => AreSameMember(inherited, member))
            : ImplementedBy(member);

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
        ImmutableArray<ValueSymbol> inherited = [.. InterfaceMembersLike(member, type).Where(other => canBeAssigned || !HasSetter(other))];
        var again = FindMembersToImplementAgain(member, type);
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
            => DeclarationObstacleOf(hidden) is null
                && (canBeAssigned || !HasSetter(hidden))
                && (!IsTypeKnown(hidden)
                    || (IsTypeKnown(member) ? FitsAsDeclared(member, hidden) : others.All(other => !IsTypeKnown(other) || CanHaveOneImplementation(other, hidden))));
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

        HashSet<TypeSymbol> listed = [.. type.Interfaces.SelectMany(static listed => listed.AllInterfaces.Prepend(listed))];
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
    /// would implement again if they were marked <c>override</c>, once the types of all can be inferred. Where a
    /// type has an error, the member may be meant to be apart. Those that the runtime would take for another one are reported
    /// too (see <see cref="ReportTakenForSettled"/>).
    /// </summary>
    private void CheckMembersBesideExplicit()
    {
        foreach (var (member, type) in _membersBesideExplicit.Where(beside => TypeOf(beside.Member) != TypeSymbol.Error && !IsUnchecked(beside.Type, beside.Member.Name)))
        {
            var again = FindMembersToImplementAgain(member, type);
            if (!IsMarkedOverride(member) && again.FirstOrDefault(shared => FitsAllOf(member, shared)) is { IsDefault: false } fitting)
                ReportMissingOverride(member, fitting[0], type);
            else
                ReportTakenForSettled(member, type, again);
        }
    }

    /// <summary>
    /// Gets whether <see cref="CheckMembersBesideExplicit"/> reports that <paramref name="method"/> is not marked
    /// <c>override</c>. That is not known while the types cannot be compared.
    /// </summary>
    private bool WillBeReportedWithoutOverride(FunctionSymbol method)
        => !IsMarkedOverride(method)
            && DeclaringTypeOfMember(method) is { } type
            && FindMembersToImplementAgain(method, type).Any(shared => CanCompareTypes([method, .. shared]) && TypeOf(method) != TypeSymbol.Error && FitsAllOf(method, shared));

    private bool FitsAllOf(ValueSymbol member, ImmutableArray<ValueSymbol> shared)
        => shared.All(other => DeclarationObstacleOf(other) is null && TypeOf(other) != TypeSymbol.Error && FitsAsDeclared(member, other));

    private static bool IsMarkedOverride(ValueSymbol member) => member is MethodSymbol { IsOverride: true } or PropertySymbol { IsOverride: true };

    /// <summary>
    /// Gets whether <paramref name="member"/> has the type and the setter that <paramref name="implemented"/> needs. One that is
    /// not visible enough is reported where it is declared. Where another language lets a property of its own with a setter
    /// implement one without, an override in Silk does not undo that.
    /// </summary>
    private bool FitsAsDeclared(ValueSymbol member, ValueSymbol implemented)
        => Fits(member, implemented, ignored: Misfits.Visibility)
            || !HasSetter(implemented)
                && Fits(member, implemented, ignored: Misfits.Visibility | Misfits.SetterNull)
                && IsRunOutsideSilk(member.ContainingType!, implemented);

    /// <summary>
    /// Gets whether nothing but <paramref name="ignored"/> keeps <paramref name="member"/> from fitting
    /// <paramref name="implemented"/>. An error in the type of either has been reported, or will be once every body is bound.
    /// </summary>
    private bool Fits(ValueSymbol member, ValueSymbol implemented, Misfits ignored)
        => (MisfitsOf(member, implemented) & ~(ignored | Misfits.Unknown)) == Misfits.None;

    /// <summary>
    /// Gets whether a base class of <paramref name="type"/> that is not from Silk implements <paramref name="member"/> (see
    /// <see cref="IsImplementedOutsideSilk"/>), and no class of Silk does so explicitly. That comes before an explicit default, so a property of
    /// the type that overrides the one which implements <paramref name="member"/> is not apart from it.
    /// </summary>
    /// <remarks>
    /// A property beside an explicit implementation of that base class should be apart, but if it is virtual, .NET would run it for
    /// <paramref name="member"/>. Until that is prevented, it is an error too (#799).
    /// </remarks>
    private bool IsRunOutsideSilk(NamedTypeSymbol type, ValueSymbol member)
        => IsImplementedOutsideSilk(type, member) && FindExplicitImplementation(type, member) is not { ContainingType.IsInterface: false };

    /// <summary>
    /// Gets whether a base class of <paramref name="type"/> that is not from Silk implements <paramref name="member"/>, one of an
    /// interface, itself. Implementing one that <paramref name="member"/> overrides is not enough.
    /// </summary>
    private static bool IsImplementedOutsideSilk(NamedTypeSymbol type, ValueSymbol member)
        => ClosestOutsideSilk(type) is { } dotNet
            && SlotsOf(member).Any(slot => slot is MetadataMethod method && method.DeclaringType == member.ContainingType && dotNet.Implements(method));

    /// <summary>
    /// Reports the use at <paramref name="span"/> of a member <paramref name="name"/> on a <paramref name="type"/> that has it
    /// only through an interface, or through several, because it is implemented explicitly.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="isSuper">Whether it is used on <c>super</c>.</param>
    /// <param name="isCall">Whether it is called. If two interfaces have a method and a property of the name, that tells which is meant.</param>
    /// <param name="receiver">The value that it is used on, or <see langword="null"/> if there is none.</param>
    /// <param name="span">Where the program names it.</param>
    /// <param name="site">The use.</param>
    /// <param name="context">The context of the use.</param>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportExplicitMember(
        NamedTypeSymbol type, string name, bool isSuper, bool isCall, BoundExpression? receiver, TextSpan span, UseSite site, BindingContext context)
    {
        var includesOwn = !(isSuper && type is DeclaredTypeSymbol declared && IsIn(declared, site.Scope));
        var members = type.AllInterfaces
            .SelectMany(PublicMembersOf)
            .Where(member => member.Name == name && IsVisible(member, site))
            .OrderByDescending(member => member is FunctionSymbol == isCall);
        List<MemberOfInterface> found = [];
        foreach (var member in members)
        {
            if (FindOnlyInInterface(type, member, includesOwn, span) is not { } use)
                continue;

            // Which implementation it has may have been reported.
            var isReported = !use.IsInDotNetClass && IsInConflict(type, member);
            if (found.Count == 0 && isReported)
                return true;
            if (!isReported)
                found.Add(use);
        }

        return ReportOnlyInInterfaces(found, type, name, isSuper, receiver, span, context);
    }

    /// <summary>
    /// Reports the use at <paramref name="span"/> of a member <paramref name="name"/> on a value of <paramref name="type"/> as
    /// <see cref="ReportExplicitMember"/> does, if the type is an interface of another assembly.
    /// </summary>
    private bool ReportExplicitInLibrary(
        MetadataTypeSymbol type, string name, bool isSuper, bool isCall, BoundExpression? receiver, TextSpan span, BindingContext context)
    {
        if (!type.IsInterface)
            return false;

        var found = type.AllInterfaces
            .SelectMany(PublicMembersOf)
            .Where(member => member.Name == name)
            .OrderByDescending(member => member is FunctionSymbol == isCall)
            .Select(member => FindExplicitInLibrary(type, member) is { } implementation ? OfExplicit(implementation, member, type, OwnerOf(implementation).Name, [], span)
                : FindBodyBesideAnother(type, member) is { } settling ? OfSettled(settling, member, type)
                : null)
            .OfType<MemberOfInterface>();
        return ReportOnlyInInterfaces([.. found], type, name, isSuper, receiver, span, context);
    }

    /// <summary>
    /// A member that a type has only through an interface.
    /// </summary>
    /// <param name="Member">The member of the interface.</param>
    /// <param name="Interface">The interface that it is used through.</param>
    /// <param name="Owner">The type that implements it, in a message.</param>
    /// <param name="Name">The member with the interface, in a message.</param>
    /// <param name="InterfaceName">The interface, in a message.</param>
    private sealed record MemberOfInterface(ValueSymbol Member, NamedTypeSymbol Interface, string Owner, string Name, string InterfaceName)
    {
        /// <summary>Gets the notes at what implements it.</summary>
        public ImmutableArray<DiagnosticNote> Notes { get; init; } = [];

        /// <summary>Gets the member that implements it explicitly, or <see langword="null"/> if that is one that no program can name.</summary>
        public ValueSymbol? Implementation { get; init; }

        /// <summary>Gets whether a class that is not from Silk implements it.</summary>
        public bool IsInDotNetClass { get; init; }

        /// <summary>Gets whether a .NET interface gives it a body (see <see cref="FindSettlingInterface"/>).</summary>
        public bool IsSettled { get; init; }

        /// <summary>Gets whether the use may change the value if that is a struct.</summary>
        public bool ChangesStruct { get; init; }
    }

    /// <summary>
    /// Gets how <paramref name="type"/> has <paramref name="member"/>, one of its interfaces, which is used at <paramref name="span"/>,
    /// or <see langword="null"/> if it is a member of the type itself.
    /// </summary>
    private MemberOfInterface? FindOnlyInInterface(NamedTypeSymbol type, ValueSymbol member, bool includesOwn, TextSpan span)
    {
        if (FindExplicitImplementation(type, member, includesOwn) is { } implementation)
            return OfExplicit(implementation, member, type, OwnerNameOf(implementation, type), NotesAt(implementation, type), span);
        if (FindDotNetClassWithExplicit(type, member, includesOwn) is { } implementing)
        {
            // The implementation is for what the member overrides, if it does.
            var @interface = SlotsOf(member).First().ContainingType!;
            var names = new TypeNames([type, implementing.SilkType, @interface]);
            return new(member, @interface, names.Of(implementing.SilkType), $"{names.Of(@interface)}.{member.Name}", names.Of(@interface)) { IsInDotNetClass = true };
        }

        return FindSettlingInterface(type, member, includesOwn) is { } settling ? OfSettled(settling, member, type) : null;
    }

    private MemberOfInterface OfExplicit(
        ValueSymbol implementation, ValueSymbol member, NamedTypeSymbol type, string owner, ImmutableArray<DiagnosticNote> notes, TextSpan span)
    {
        var name = ExplicitNameOf(implementation)!;
        return new(member, type.AllInterfaces.First(@interface => @interface.FullName == name.FullInterface), owner, implementation.Name, name.Interface)
        {
            Notes = notes,
            Implementation = implementation,
            ChangesStruct = implementation switch
            {
                { ContainingType: { IsInterface: true } declaring } => FindChangeFrom(type, declaring) is not null,
                ValueMemberSymbol { SetMethod.IsMutating: true } => ChangesProperty(implementation, span),
                _ => implementation is FunctionSymbol { IsMutating: true },
            },
        };
    }

    private MemberOfInterface OfSettled(NamedTypeSymbol settling, ValueSymbol member, NamedTypeSymbol type)
    {
        var names = new TypeNames([settling, OwnerOf(member)]);
        var @interface = names.Of(OwnerOf(member));
        return new(
            member, member.ContainingType!, names.Of(settling), member is MetadataIndexer indexer ? indexer.NameWith(@interface) : $"{@interface}.{member.Name}", @interface)
        {
            Notes = NotesAt(DeclaredAtOf(member), @interface, member.Name),
            IsSettled = true,
            ChangesStruct = FindChangeFrom(type, settling) is not null,
        };
    }

    /// <summary>
    /// Gets whether the code that names <paramref name="member"/> at <paramref name="span"/>, a property or indexer, assigns it or something
    /// in a struct that it holds, or calls a <c>mutating</c> method on that. A method of .NET runs on a copy anyway.
    /// </summary>
    private bool ChangesProperty(ValueSymbol member, TextSpan span)
    {
        if (PartUsed(_use) is not { } used)
            return false;

        var isCall = _use is { Kind: UseKind.Call };
        var (name, target) = PlaceOf(used);
        if (name == span)
            return !isCall;
        return target is not null && TypeOfPart(target) is { IsValueType: true } changed
            && (!isCall || used is MemberAccessExpression call && changed is not MetadataTypeSymbol { Assembly.IsSilk: false }
                && MembersOf(changed).Any(own => own.Name == call.Name && own is FunctionSymbol method && Places.ChangesOwner(method, changed)));

        // Of the property, or of something in the structs that it holds. One that is not known yet counts as the struct that it is in.
        NamedTypeSymbol? TypeOfPart(Expression written)
        {
            var part = ValueBefore(written);
            var (name, target) = PlaceOf(part);
            if (name == span)
                return TypeOf(member) as NamedTypeSymbol;
            if (target is null || TypeOfPart(target) is not { IsValueType: true } holder)
                return null;
            var inner = part is MemberAccessExpression access ? MembersOf(holder).FirstOrDefault(own => own.Name == access.Name && own is ValueMemberSymbol) : null;
            return inner is not null && IsTypeKnown(inner) ? TypeOf(inner) as NamedTypeSymbol : holder;
        }

        static (TextSpan Name, Expression? Target) PlaceOf(Expression part) => part switch
        {
            MemberAccessExpression access => (access.MemberName.Span, access.Target),
            IndexExpression index => (index.OpenBracket.Span, index.Target),
            _ => (part.Span, null),
        };
    }

    /// <summary>
    /// Reports the use at <paramref name="span"/> of a member <paramref name="name"/> on <paramref name="receiver"/>, a value of
    /// <paramref name="type"/>, if there are any <paramref name="found"/>, the members of its interfaces that it can mean. The first
    /// tells whether they are methods.
    /// </summary>
    /// <returns>Whether there are any.</returns>
    private bool ReportOnlyInInterfaces(
        List<MemberOfInterface> found, NamedTypeSymbol type, string name, bool isSuper, BoundExpression? receiver, TextSpan span, BindingContext context)
    {
        if (found is not [var first, ..])
            return false;

        if (isSuper && first.IsSettled)
        {
            ReportUnsupported(span, "Using a member on 'super' that a .NET type implements explicitly");
            return true;
        }

        var meant = found.FindAll(other => other.Member is FunctionSymbol == first.Member is FunctionSymbol && !(isSuper && other.IsSettled));
        ImmutableArray<NamedTypeSymbol> usable = [.. meant.Select(FindUsable).OfType<NamedTypeSymbol>().Distinct()];
        meant = [.. meant.DistinctBy(static other => other.Interface)];
        var advice = isSuper && receiver is { Type: DeclaredTypeSymbol self } && !meant.TrueForAll(other => IsRunThrough(self, other))
            ? ", so 'super' cannot reach it"
            : AdviceToUseThrough(usable, receiver, meant.Exists(static other => other.ChangesStruct), context);
        var names = new TypeNames(meant.Select(static other => other.Interface));
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.ExplicitMemberUsedOnType, span, [.. meant.SelectMany(static other => other.Notes)],
            meant.TrueForAll(other => other.Owner == first.Owner) ? first.Owner : type.Name,
            meant.Count == 1 ? first.Name : name,
            meant.Count == 1 ? $"'{first.InterfaceName}'" : ListOf([.. meant.Select(other => $"'{names.Of(other.Interface)}'")], "and"),
            advice);
        return true;

        // One without a setter does not help where the code changes the property. The one that adds the setter does.
        NamedTypeSymbol? FindUsable(MemberOfInterface other)
            => !ChangesProperty(other.Member, span) || PublicMembersOf(other.Interface).Any(own => own.Name == other.Member.Name && HasSetter(own)) ? other.Interface
                : HasSetter(other.Member) ? other.Member.ContainingType : null;
    }

    /// <summary>
    /// Gets whether <paramref name="self"/>, whose code uses <paramref name="member"/> on <c>super</c>, runs the same implementation through
    /// the interface, and not one of its own, which would call itself.
    /// </summary>
    private bool IsRunThrough(DeclaredTypeSymbol self, MemberOfInterface member)
        => !(self is InterfaceSymbol && PublicMembersOf(self).Any(own => ImplementedBy(own).Contains(member.Member)))
            && (member.IsInDotNetClass ? FindDotNetClassWithExplicit(self, member.Member) is not null : FindExplicitImplementation(self, member.Member) == member.Implementation);

    /// <summary>
    /// Gets what an error advises to do about <paramref name="receiver"/>, a value whose member can be used only through one of
    /// <paramref name="interfaces"/>: cast it, or convert it first if the use <paramref name="changesStruct"/>, because a cast would copy
    /// the struct again. The object that a value of a reference type holds is not copied. After a <c>?.</c> the value may be null, and a
    /// cast without <c>?</c> would throw.
    /// </summary>
    /// <returns>The advice with what comes before it, or an empty string if no code at <paramref name="context"/> would work.</returns>
    private string AdviceToUseThrough(ImmutableArray<NamedTypeSymbol> interfaces, BoundExpression? receiver, bool changesStruct, BindingContext context)
    {
        var value = receiver is null ? null : WithoutSmartCast(receiver);
        var optional = receiver is not null && FindCopy(receiver) is not null ? "?" : "";
        List<string> types = [.. interfaces.Select(@interface => FindNameIn(@interface, context.Scope)).OfType<string>().Select(name => TokenSpelling.InCode(name) + optional)];
        if (types is [] || value is BoundSelfExpression { CanBeCast: false })
            return "";

        var listed = ListOf([.. types.Select(static type => $"'{type}'")], "or");
        if (!changesStruct || value is { Type.IsValueType: false })
        {
            return FindShortText(value, isOperand: true) is { } operand
                ? $"; use it on {ListOf([.. types.Select(type => $"'({operand} as {type})'")], "or")}"
                : $"; convert the value to {listed} first";
        }

        if (!context.CanDeclareLocal)
            return "";
        var example = FindShortText(value, isOperand: false) is { } text ? $", as in 'let {UnusedNameFor(interfaces[0], value!.Syntax!.Span, context)}: {types[0]} = {text}'" : "";
        return $"; convert it to {listed} first and use that value{example}";
    }

    /// <summary>
    /// Gets a name for a local of <paramref name="type"/> in an example at <paramref name="span"/>: its first letter, with a number if
    /// that is taken in <paramref name="context"/>, also by an inherited member, or by a local that a block around it declares later.
    /// </summary>
    private string UnusedNameFor(NamedTypeSymbol type, TextSpan span, BindingContext context)
    {
        HashSet<string> declared = [];
        for (SyntaxNode? node = _unit; node is not null; node = node.Children.FirstOrDefault(child => child.Span.Start <= span.Start && child.Span.End >= span.End))
            declared.UnionWith(node.Children.OfType<LocalDeclarationStatement>().Select(static local => local.Name.Value).OfType<string>());

        var letter = char.IsLetter(type.Name[0]) ? char.ToLowerInvariant(type.Name[0]) : 'x';
        var name = $"{letter}";
        for (var number = 2; IsTaken(); number++)
            name = string.Create(CultureInfo.InvariantCulture, $"{letter}{number}");
        return name;

        bool IsTaken() => declared.Contains(name)
            || !context.Scope.LookupValueCandidates(name).IsEmpty
            || context.EnclosingType is { } enclosing && HasVisibleMember(NamedTypeOf(enclosing), name, new UseSite(context.Scope, enclosing));
    }

    /// <summary>
    /// Gets how the program writes <paramref name="value"/> if that is short enough to repeat in an example, and <c>self</c> for a member
    /// used by its name alone or on <c>super</c>, or <see langword="null"/>. Names separated by dots always are. The text has the
    /// parentheses that it needs before an <c>as</c> if it <paramref name="isOperand"/> of one.
    /// </summary>
    private string? FindShortText(BoundExpression? value, bool isOperand)
    {
        const int LongestText = 30;
        if (value is BoundSelfExpression self)
            return self.Syntax is SelfExpression written ? TextOf(written) : "self";
        if (value?.Syntax is not Expression expression)
            return null;

        expression = WithoutParentheses(expression);
        var text = TextOf(expression);
        if (IsNamed(expression))
            return text;
        if (text.Length > LongestText || IsOnSeveralLines(expression))
            return null;
        return !isOperand || expression is MemberAccessExpression or CallExpression or IndexExpression or LiteralExpression or UnaryExpression { Kind: UnaryOperatorKind.NotNull }
            ? text
            : $"({text})";
    }

    /// <summary>
    /// Gets <paramref name="parts"/> as a list in a message, with <paramref name="conjunction"/> before the last one.
    /// </summary>
    private static string ListOf(ImmutableArray<string> parts, string conjunction)
        => parts is [var only] ? only : $"{string.Join(", ", parts[..^1])} {conjunction} {parts[^1]}";

    private static bool IsNamed(Expression syntax) => syntax switch
    {
        IdentifierExpression or SelfExpression => true,
        MemberAccessExpression { IsSafeNavigation: false, Target: var target } => IsNamed(target),
        _ => false,
    };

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
            .Select(other => FindExplicitImplementation(type, other))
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
        return !shared.Any(other => type.Interfaces.Any(listed => _core.IsSubtype(listed, OwnerOf(other))))
            && FindInterfaceToList(type, missing, []) is not null
            && MembersLike(type, missing).FirstOrDefault() is { } own
            && own.ContainingType == type
            // An override of nothing has failed only because of the interface.
            && (_overridesOfNothing.ContainsKey(own) || !MayMeanFailedMember(type, own.Name))
            && VisibilityOf(own) == Visibility.Public
            && shared.All(other => CanImplement(own, other))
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
        var header = BodyScopeOf(type.DeclaringType);
        return missing.Where(shared.Contains).Concat(shared).Select(other => FindNameIn(other.ContainingType!, header)).FirstOrDefault(static name => name is not null);
    }

    /// <summary>
    /// Finds what .NET would not match with <paramref name="implementation"/>, the explicit implementation of
    /// <paramref name="member"/> that the objects of the class or struct <paramref name="type"/> run.
    /// An override in an interface is called through what it overrides, which is matched itself.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="member">The interface member.</param>
    /// <param name="implementation">Its implementation, in the type, a base class or an interface.</param>
    /// <param name="forwarders">The methods that call the <c>private</c> implementations from other types, to which one can be added.</param>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesToExplicit(
        DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol implementation, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
    {
        // What a class of C# runs for an interface of its own comes before a default, whatever members classes of Silk below it have.
        var outside = implementation.ContainingType is { IsInterface: true } ? (type as ClassSymbol)?.DotNetBaseClass?.ClosestOutsideSilk : null;
        foreach (var (slot, running) in MethodsToMatch(member, implementation).Where(static pair => pair.Member.CalledThrough.IsEmpty))
        {
            if (slot is MetadataMethod ofDotNet && outside?.Implements(ofDotNet) is true)
                continue;

            if (running.EnclosingType == type)
            {
                // It has a 'MethodImpl' for the first one itself.
                if (running.ExplicitlyImplemented[0] != slot)
                    yield return (slot, running);
            }
            else if (!running.ExplicitlyImplemented.Contains(slot) || HasVirtualMethodLike(type, slot, DeclaringTypeOfMember(implementation))
                || HasVirtualMethodInDotNet(type, slot, implementation.ContainingType)
                || IsBridgedInBase(slot))
            {
                // .NET would find nothing in a base class that lacks the interface which joins the two members, would take the
                // public method of the class for the interface member, or would keep the bridge of an abstract base class to a
                // member that fits only this one of the members.
                yield return (slot, ForwarderTo(running, forwarders));
            }
        }

        bool IsBridgedInBase(FunctionSymbol slot) => implementation.ContainingType is { IsInterface: true } && SilkBaseClassOf(type) switch
        {
            DeclaredTypeSymbol baseClass => baseClass.IsOrImplements(slot.ContainingType!)
                && FindExplicitImplementation(baseClass, member) is null
                && FindImplementation(baseClass, member) is not null,
            MetadataTypeSymbol library => slot is MetadataMethod dotNet && library.Implements(dotNet),
            _ => false,
        };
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
        => type is not ClassSymbol { HasAbstractBaseClass: true, DotNetBaseClass: var dotNetBase }
            ? []
            : type.AllInterfaces.Where(inherited => PublicMembersOf(inherited).Any(member => !ImplementedBy(member).Any()
                && FindExplicitImplementation(type, member) is { } implementation
                && implementation.ContainingType is { IsInterface: true }
                && MethodsToMatch(member, implementation).Any(pair => HasVirtualMethodLike(type, pair.Member, until: null)
                    && !(pair.Member is MetadataMethod slot && dotNetBase?.HasBodyFor(slot) is true))));

    /// <summary>
    /// Gets the bridges that <paramref name="type"/>, a class, needs because .NET would take its public methods for members of
    /// interfaces that only its .NET base class has. They do not implement them, but if the base class is
    /// <c>abstract</c>, .NET looks again for each member that no class implements. The bridge runs the default of the interfaces.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesToDefaultsOfDotNetBase(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase, HasAbstractBaseClass: true })
            return [];

        ImmutableArray<NamedTypeSymbol> interfaces = [.. InterfacesOfDotNetBase(type)];
        return interfaces.Except(type.AllInterfaces)
            .SelectMany(PublicMembersOf)
            .Where(member => !ImplementedBy(member).Any() && DeclarationObstacleOf(member) is null)
            .SelectMany(member => FindDefaultApart(interfaces, member) is { } running ? MethodsToMatch(member, running) : [])
            .Where(pair => pair.Implementation is { IsAbstract: false }
                && pair.Member is MetadataMethod slot
                && HasVirtualMethodLike(type, slot, until: null)
                && !dotNetBase.HasBodyFor(slot)
                // No program can name the other body that an interface of C# gives it.
                && !interfaces.Any(other => UnnamedOverridesOf(type, other).Any(own => own.Overridden == slot) && other is MetadataTypeSymbol { IsSilkInterface: false }));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> or one of its base classes before <paramref name="until"/> declares a virtual method
    /// that .NET takes for <paramref name="function"/>.
    /// </summary>
    private bool HasVirtualMethodLike(DeclaredTypeSymbol type, FunctionSymbol function, TypeSymbol? until)
    {
        for (var current = type; current is not null && current != until; current = BaseClassOf(current))
        {
            if (FunctionsNamed(current, function.Name).Any(own => own.IsVirtual && MemberSignatures.HaveSameSlot(own, function)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether a base class of <paramref name="type"/> in another assembly, one before <paramref name="implementing"/>,
    /// declares a virtual method that .NET takes for <paramref name="slot"/>, and that is unrelated to it as in one program. If
    /// the class with an abstract one that stands for members which it leaves out lists the interface again, it has the bridge.
    /// </summary>
    private bool HasVirtualMethodInDotNet(DeclaredTypeSymbol type, FunctionSymbol slot, NamedTypeSymbol? implementing)
    {
        return type is ClassSymbol { DotNetBaseClass: { } dotNetBase }
            && implementing is not DeclaredTypeSymbol { IsInterface: false }
            && dotNetBase.LookupLevels.Types
                .SelectMany(static level => level)
                .TakeWhile(declaring => declaring != implementing && !HasBridgeToSame(declaring))
                .SelectMany(static declaring => declaring.Methods)
                .Any(own => own.IsVirtual && MemberSignatures.HaveSameSlot(own, slot, dotNetBase?.LookupLevels)
                    && !(own.IsLeftOut && own.DeclaringType.ListedInterfaces.Contains(slot.ContainingType)));

        // .NET prefers the bridge of a class of Silk to its public method, also for a subclass that lists the interface again. It
        // leads to an interface that the class has, not to one that only the subclass has.
        bool HasBridgeToSame(MetadataTypeSymbol declaring)
            => declaring.Assembly.IsSilk && slot is MetadataMethod method && declaring.FindBodyOf(method) is not null && HasDotNetInterface(type, implementing);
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
                || FindExplicitImplementation(type, member) is not { } running
                || running.ContainingType is not { IsInterface: true } declaring
                || declaring == type
                || IsInConflict(type, member)
                || IsKeptByDotNet(type, member)
                || OnlyLacksOverride(type, member))
            {
                continue;
            }

            DeclareConflict(type, member);
            if (!IsReportedInBaseClass(type, member))
                ReportSeveralImplementations(type, member, first, second);
        }
    }

    /// <summary>
    /// The name of a member that implements one of an interface explicitly, and the interface, or <see langword="null"/> after
    /// an error.
    /// </summary>
    private readonly record struct ExplicitTarget(ExplicitName Name, NamedTypeSymbol? Interface);
}
