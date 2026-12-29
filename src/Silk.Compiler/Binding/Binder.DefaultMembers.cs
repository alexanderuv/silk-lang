using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The interface members with a body, which other types inherit, those that an interface overrides, and what a type cannot
/// inherit together because of them (rules 4.10.3, 4.10.4 and 4.11). The default values of interface methods are here too
/// (rule 4.9.3).
/// </summary>
internal sealed partial class Binder
{
    // The parameters that a call left to the default value of an interface method while a type was being inferred, with where
    // the call ends, the function that it calls, that method, and the type that the call is made on, which has the interface.
    private readonly List<(TextSpan Close, FunctionSymbol Function, ParameterSymbol Omitted, FunctionSymbol Defaults, NamedType Type)> _assumedDefaults = [];

    /// <summary>
    /// Gets whether <paramref name="method"/> is one of an interface that overrides one of an extended interface. A call finds
    /// it at the level of that one (rule 4.17.6).
    /// </summary>
    private static bool IsOverrideInInterface(FunctionSymbol method) => method is MethodSymbol { DeclaringType: InterfaceSymbol, Implemented.IsEmpty: false };

    /// <summary>
    /// Gets the members <paramref name="name"/> that <paramref name="type"/> inherits from its interfaces, without those that
    /// another interface among them overrides, whatever path they come through (rule 4.11). The overrides that an interface
    /// declares itself take the place of what they override too, except on a <c>super</c> in its own code, which means only
    /// what it inherits.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="isSuper">Whether they are used on <c>super</c>. They are then those that can run (see <see cref="NamedOnSuper"/>).</param>
    /// <param name="site">The use. An override that the code there cannot use does not hide what it overrides.</param>
    private List<ValueSymbol> EffectiveMembersOf(NamedTypeSymbol type, string name, bool isSuper, UseSite site)
    {
        var includesOwn = !(isSuper && type is DeclaredTypeSymbol declared && IsIn(declared, site.Scope));
        var members = InheritedFromInterfaces(type, name, includesOwn).Where(member => isSuper || !IsHiddenInDotNet(type, member));
        if (type is InterfaceSymbol self && includesOwn)
            members = PublicMembersOf(self).Where(own => own.Name == name && ImplementedBy(own).Any()).Concat(members);
        return isSuper
            ? WithoutOverridden(members).FindAll(member => IsNamedOnSuper(member, site))
            : WithoutOverridden(members.Where(member => IsVisible(member, site)));
    }

    /// <summary>
    /// Gets whether the code at <paramref name="site"/> can use <paramref name="member"/>, one of an interface, on
    /// <c>super</c>: it can use the member itself, or one that it overrides.
    /// </summary>
    private static bool IsNamedOnSuper(ValueSymbol member, UseSite site)
        => IsVisible(member, site) || ImplementedBy(member).Any(overridden => IsVisible(overridden, site));

    /// <summary>
    /// Gets the member that the code at <paramref name="site"/> names on <c>super</c> to run <paramref name="member"/>, for
    /// which <see cref="IsNamedOnSuper"/> holds: the member itself if the code can use it, and otherwise the one it overrides
    /// that says the most, whose type the code can use (rule 4.5.1).
    /// </summary>
    private ValueSymbol NamedOnSuper(ValueSymbol member, UseSite site)
        => IsVisible(member, site)
            ? member
            : ImplementedBy(member).Where(overridden => IsVisible(overridden, site)).Aggregate((most, other) => HasMoreAccessorsOrMoreSpecificType(other, most) ? other : most);

    private static bool IsVisible(ValueSymbol member, UseSite site) => member switch
    {
        MethodSymbol method => IsVisible(method, site),
        PropertySymbol property => IsVisible(property, site),
        // Those of .NET interfaces are all public, but a class can list a 'protected' one that is nested in it.
        MetadataMethod or MetadataProperty => IsVisible((MetadataTypeSymbol)member.ContainingType!, site.Scope),
        _ => throw new UnreachableException($"'{member.Name}' is a member of an interface."),
    };

    /// <summary>
    /// Gets those of <paramref name="members"/>, which are members of interfaces, that no other one of them overrides, or
    /// hides, as a <c>new</c> member of C# does.
    /// </summary>
    private List<ValueSymbol> WithoutOverridden(IEnumerable<ValueSymbol> members)
    {
        List<ValueSymbol> all = [.. members];
        HashSet<ValueSymbol> overridden = [.. all.SelectMany(ImplementedBy)];
        all.RemoveAll(overridden.Contains);

        var dotNet = all.Where(static member => member.ContainingType is MetadataTypeSymbol).ToLookup(static member => member.Name);
        all.RemoveAll(member => member.ContainingType is MetadataTypeSymbol hidden && dotNet[member.Name].Any(other
            => ((MetadataTypeSymbol)other.ContainingType!).ExtendedInterfaces.Contains(hidden) && AreSameMember(other, member)));
        return all;
    }

    /// <summary>
    /// Gets the methods <paramref name="name"/> that <paramref name="type"/> inherits from the interfaces that it has, without
    /// those that it, or one of its base classes, implements. Of several with the same parameters it is the one with the
    /// most specific return type, or all of them if there is none (see <see cref="FindMostSpecific"/>) or if their default
    /// values differ. Those that have been reported count as one, so that a call is not reported too.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="isSuper">
    /// Whether they are used on <c>super</c>. Of several with the same parameters it is then all those with a body, or one
    /// without if none has any, and the methods that <paramref name="type"/> declares itself do not count.
    /// </param>
    /// <param name="site">
    /// The use. In an interface with a <c>private</c> method of the name, it can mean that one too. If it is through the type
    /// itself, it cannot mean any of them, and those that the type implements or that are repeated are there as well.
    /// </param>
    private ImmutableArray<FunctionSymbol> InterfaceMethodsOf(NamedTypeSymbol type, string name, bool isSuper, UseSite site)
    {
        List<FunctionSymbol> members = [.. EffectiveMembersOf(type, name, isSuper, site).OfType<FunctionSymbol>()];
        // These go first, because the types of the others are compared, and one of them may be being inferred from this use.
        // A use through the type itself means none of the methods, so it takes no types to find out which of them there are.
        if (type is not InterfaceSymbol && !site.IsThroughType)
            members.RemoveAll(IsImplementedByType);
        var found = isSuper ? members.FindAll(CanRunOnSuper) : site.IsThroughType ? members : WithoutRepeated(members, AreDistinct);
        found.AddRange(type.AllInterfaces.OfType<InterfaceSymbol>()
            .SelectMany(static inherited => inherited.Methods)
            .Where(method => method.Visibility == Visibility.Private && method.Name == name && IsVisible(method, site)));
        return isSuper ? [.. found.Select(method => (FunctionSymbol)NamedOnSuper(method, site)).Distinct()] : [.. found];

        bool AreDistinct(FunctionSymbol first, FunctionSymbol second)
            => !IsInConflict(type, first) && (HaveOtherDefaults(first, second) || HaveNoMostSpecific(first));

        bool HaveNoMostSpecific(FunctionSymbol method)
            => FindMostSpecific(members.FindAll(member => AreOneMethod(member, method))) is null;

        bool CanRunOnSuper(FunctionSymbol method)
            => !method.IsAbstract
                || members.FindAll(member => member == method || AreOneMethod(member, method)) is var same && same[0] == method && same.TrueForAll(static member => member.IsAbstract);

        bool IsImplementedByType(FunctionSymbol method)
            => isSuper && type is DeclaredTypeSymbol declared
                ? InheritedMethodsOf(declared, name).Any(inherited => HasParametersOf(inherited, method, declared))
                : HasPublicMemberLike(type, method);
    }

    /// <summary>
    /// Gets <paramref name="methods"/>, members of interfaces, with only one of several that have the same parameters: that of
    /// <see cref="FindMostSpecific"/>, or the first of them if there is none. All those that <paramref name="areDistinct"/>
    /// are kept.
    /// </summary>
    private List<FunctionSymbol> WithoutRepeated(List<FunctionSymbol> methods, Func<FunctionSymbol, FunctionSymbol, bool> areDistinct)
        => methods.FindAll(method =>
        {
            var same = methods.FindAll(other => other == method || AreOneMethod(other, method) && !areDistinct(other, method));
            return (FindMostSpecific(same) ?? same[0]) == method;
        });

    /// <summary>
    /// Gets whether <paramref name="first"/> and <paramref name="second"/>, which have the same name and are of different
    /// interfaces, declare the same method or indexer: they have the same parameters. A <c>ref</c> parameter is not the same
    /// as an <c>out</c> one, though .NET does not tell them apart, since a call assigns only the variable of the second.
    /// </summary>
    private bool AreOneMethod(FunctionSymbol first, FunctionSymbol second)
        => HaveSameParameters(first, second)
            && first.Parameters.Zip(second.Parameters).All(static pair => pair.First.ReferenceKind == pair.Second.ReferenceKind);

    /// <summary>
    /// Finds the one of <paramref name="declarations"/> of a method or indexer in several interfaces that a use of it means: the
    /// first whose type fits all the others (rule 4.9.1). An indexer must also have the accessors of the others.
    /// </summary>
    /// <returns>The declaration, or <see langword="null"/> if none fits all the others, so that they are not one member.</returns>
    private FunctionSymbol? FindMostSpecific(IReadOnlyCollection<FunctionSymbol> declarations)
        => declarations.FirstOrDefault(declaration => FitsAll(declaration, declarations));

    /// <summary>
    /// Gets whether a use of <paramref name="declarations"/> can mean <paramref name="declaration"/>, one of them, because it
    /// fits all the others (see <see cref="FindMostSpecific"/>). Several with the same type do.
    /// </summary>
    private bool FitsAll(FunctionSymbol declaration, IReadOnlyCollection<FunctionSymbol> declarations)
        => declarations.All(other => other == declaration
            || !HaveAmbiguousTypes(declaration, other) && HasAccessorsOf(declaration, other) && !HasMoreAccessorsOrMoreSpecificType(other, declaration));

    /// <summary>
    /// Gets whether <paramref name="first"/> has default values that <paramref name="second"/> does not have from the same
    /// declarations, or the reverse.
    /// </summary>
    private static bool HaveOtherDefaults(FunctionSymbol first, FunctionSymbol second)
        => !first.DefaultsDeclarations.SequenceEqual(second.DefaultsDeclarations);

    /// <summary>
    /// Gets <paramref name="candidates"/>, the methods or indexers of a value whose type is a .NET one, with those that several
    /// interfaces declare as one, as <see cref="InterfaceMethodsOf"/> gives them for a type of the program. One that another
    /// hides still counts for itself where that one does not fit the call (rule 4.17.6).
    /// </summary>
    private Candidates WithOneForSeveralInterfaces(Candidates candidates)
    {
        ImmutableArray<FunctionSymbol> members = [.. candidates.Levels
            .SelectMany(static level => level)
            .Where(static member => member is MetadataFunction { DeclaringType.IsInterface: true, Hiders.IsEmpty: true } && !IsStatic(member))];
        return members.Length < 2 ? candidates : candidates with
        {
            Levels = [.. candidates.Levels.Select(level => WithoutRepeated([.. level], AreDistinct).ToImmutableArray())],
            InterfaceMembers = members,
        };

        bool AreDistinct(FunctionSymbol first, FunctionSymbol second)
            => !members.Contains(first)
                || !members.Contains(second)
                || HaveOtherDefaults(first, second)
                || FindMostSpecific([.. members.Where(member => AreOneMethod(member, first))]) is null;
    }

    /// <summary>
    /// Finds the methods <paramref name="name"/> without default values that <paramref name="type"/>, a class or struct,
    /// inherits from its base classes or that the compiler generates for it, and that implement an interface method with
    /// some in it, each with that method (rule 4.9.3).
    /// One that names a hidden override on <c>super</c> (see <see cref="NamedOnSuper"/>) has the values of that too.
    /// </summary>
    /// <returns>The methods, or <see langword="null"/> if there are none.</returns>
    private Dictionary<FunctionSymbol, FunctionSymbol>? FindInheritedDefaults(NamedType type, string name, UseSite site)
    {
        if (InheritingTypeOf(type) is not { IsInterface: false } inheriting)
            return null;

        Dictionary<FunctionSymbol, FunctionSymbol>? found = null;
        foreach (var declared in DefaultsInInterfacesOf(type, name))
        {
            // On 'super', the type's own method does not count.
            var member = type.PlainSuperOf is not { } user
                ? FindMemberLike(inheriting, declared) as FunctionSymbol
                : InheritedMethodsOf(user, name).FirstOrDefault(inherited => HasParametersOf(inherited, declared, user));
            if (member is null
                && type.IsSuper
                && RunningOnSuper(inheriting, name, site).Find(running => HasParametersOf(running, declared, inheriting) && running.DefaultsDeclarations.Contains(declared)) is { } running)
            {
                member = (FunctionSymbol)NamedOnSuper(running, site);
            }

            if (member is { HasDefaults: false } && !IsUnrelatedInDotNet(inheriting, declared, member))
                (found ??= []).TryAdd(member, declared);
        }

        return found;
    }

    /// <summary>
    /// Gets the methods whose default values a member <paramref name="name"/> of <paramref name="type"/>, a class or struct, has
    /// from its interfaces (see <see cref="DefaultsOnClass"/>). On a plain <c>super</c>, they are those that it has on the base
    /// class, and those of what it implements in the code's type (see <see cref="IsImplementedWithoutOwn"/>).
    /// </summary>
    private IEnumerable<FunctionSymbol> DefaultsInInterfacesOf(NamedType type, string name)
    {
        if (type.PlainSuperOf is not { } user)
            return InheritingTypeOf(type) is { } inheriting ? DefaultsOnClass(inheriting, name) : [];

        return DefaultsInInterfacesOf(type with { PlainSuperOf = null }, name)
            .Where(declared => MembersLike(user, declared, includesOwn: false).Take(1).All(IsPublicInstanceMember))
            .Concat(InterfaceMembersOf(user, name).OfType<FunctionSymbol>()
                .Where(method => IsImplementedWithoutOwn(user, method))
                .SelectMany(static method => method.DefaultsDeclarations));
    }

    /// <summary>
    /// Gets the methods whose default values the interface members <paramref name="name"/> of <paramref name="type"/>, a class
    /// or struct, have. An abstract class can inherit a member that does not fit one of them. That member then has only the
    /// default values that it has on the base class.
    /// </summary>
    private IEnumerable<FunctionSymbol> DefaultsOnClass(NamedTypeSymbol type, string name)
    {
        var methods = InterfaceMembersOf(type, name).OfType<FunctionSymbol>().ToLookup(method => MayHaveFittingMember(type, method));
        var fitting = methods[true].SelectMany(static method => method.DefaultsDeclarations);
        return methods.Contains(false) && SilkBaseClassOf(type) is { } baseClass
            ? fitting.Concat(methods[false].SelectMany(static method => method.DefaultsDeclarations).Intersect(DefaultsOnClass(baseClass, name)))
            : fitting;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class or struct, has no member that does not fit <paramref name="method"/>, one of
    /// its interfaces, or is reported for it. Only an abstract class is not. What a class that is not from Silk runs for its own
    /// interfaces is not compared (see <see cref="IsUnrelatedInDotNet"/>).
    /// </summary>
    private bool MayHaveFittingMember(NamedTypeSymbol type, FunctionSymbol method)
    {
        if (type is not (ClassSymbol { IsAbstract: true } or MetadataTypeSymbol { Assembly.IsSilk: true })
            || ClosestOutsideSilk(type)?.Supertypes.Types.Contains(method.ContainingType) is true)
        {
            return true;
        }

        var declared = type as DeclaredTypeSymbol;
        var member = declared is null ? FindMemberLike(type, method) : MembersLike(declared, method).FirstOrDefault();
        return member is null
            || member.ContainingType == type
            || IsReportedOverride(member)
            || FitsShared(member, method, type) is not false;
    }

    /// <summary>
    /// Gets whether <paramref name="method"/>, one of an interface of <paramref name="type"/>, would be a member of the type
    /// without what the type declares itself: no base class or interface implements it explicitly, and the member that the type
    /// inherits, if there is one, is public and fits. That one also counts if it is reported because of what it overrides, and
    /// until the types are known (see <see cref="CheckAssumedDefaults"/>).
    /// </summary>
    private bool IsImplementedWithoutOwn(DeclaredTypeSymbol type, FunctionSymbol method)
    {
        var isOnlyInInterface = IsOnlyInInterface(type, method, includesOwn: false);
        if (MembersLike(type, method, includesOwn: false).FirstOrDefault() is not { } inherited)
            return !isOnlyInInterface;

        if (IsReportedOverride(inherited))
            return true;

        var fits = FitsShared(inherited, method, type);
        return isOnlyInInterface
            ? fits is null && _membersBesideExplicit.Exists(beside => beside.Member == inherited) && !IsMarkedOverride(inherited)
            : fits is not false && IsPublicInstanceMember(inherited);
    }

    /// <summary>
    /// Gets whether <paramref name="member"/> is reported because its type does not fit what it overrides, as far as the types are known.
    /// </summary>
    private bool IsReportedOverride(ValueSymbol member)
        => OverriddenBy(member) is { } overridden
            && CanCompareTypes([member, overridden])
            && TypeOf(member) != TypeOf(overridden)
            && !IsSubtypeForOverride(TypeOf(member), TypeOf(overridden));

    /// <summary>
    /// Gets whether <paramref name="member"/> can implement <paramref name="method"/>, one of an interface of
    /// <paramref name="type"/>, and those that .NET cannot implement apart from it, or <see langword="null"/> if a type that
    /// tells is not known yet.
    /// </summary>
    private bool? FitsShared(ValueSymbol member, FunctionSymbol method, NamedTypeSymbol type)
    {
        var shared = FindSharedMembers(method, type);
        return CanCompareTypes(shared.Append(member)) ? shared.All(other => CanImplement(member, other)) : null;
    }

    /// <summary>
    /// Gets whether <paramref name="calledOn"/>, the type that a method <paramref name="name"/> is called on, is reported because
    /// its member of the name cannot implement a method of its interfaces (see <see cref="LacksImplementation"/>). Whether that
    /// member has the default values of the method, or is the one that the call means, is then not known. A call on <c>super</c>
    /// can depend on an error of the base class or of the type that the code is in.
    /// </summary>
    private bool HasUnfittingMember(NamedType calledOn, string name)
        => new[] { calledOn.Type, calledOn.PlainSuperOf }.OfType<DeclaredTypeSymbol>()
            .Where(static type => !type.IsInterface)
            .Any(type => InterfaceMembersOf(type, name).OfType<FunctionSymbol>().Any(method => LacksImplementation(type, method)));

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class or struct, has a member like <paramref name="member"/>, one of its
    /// interfaces, that cannot implement it, because of its type or because it is not <c>public</c>. That is reported (see
    /// <see cref="FindMissingInterfaceMembers"/>), so it is never the case in an abstract class, or if a base class that can be
    /// created has the interface and is not reported itself. While a type that tells is not known yet, the member counts as one
    /// that can.
    /// </summary>
    /// <remarks>Whether a class that is not from Silk has the interface makes no difference (see <see cref="LacksImplementation"/>).</remarks>
    private bool IsReportedForMember(DeclaredTypeSymbol type, ValueSymbol member)
        => type is not ClassSymbol { IsAbstract: true }
            && DeclarationObstacleOf(member) is null
            && MembersLike(type, member).FirstOrDefault() is { } closest
            && (FindMemberLikeThatIsNotPublic(type, member) is not null || CanCompareTypes([closest, member]) && FindFittingMember(type, member) is null)
            && CheckedLibraryClassOf(type)?.AllInterfaces.Contains(member.ContainingType) is not true
            && (CheckedBaseClassOf(type) is not { } checkedBase
                || !checkedBase.AllInterfaces.Contains(member.ContainingType)
                || IsReportedForMember(checkedBase, member))
            && !IsImplementedByDotNet(type, member);

    /// <summary>
    /// Gets what <see cref="IsReportedForMember"/> does, except that what a class that is not from Silk runs for its own interfaces
    /// is not compared.
    /// </summary>
    private bool LacksImplementation(DeclaredTypeSymbol type, FunctionSymbol method)
        => ClosestOutsideSilk(type)?.Supertypes.Types.Contains(method.ContainingType) is not true && IsReportedForMember(type, method);

    /// <summary>
    /// Gets whether a base class of <paramref name="type"/> in the program leaves out <paramref name="member"/>, one of an
    /// interface, or has a member that cannot implement it, and is reported for that. Once the class implements it, the type
    /// has that implementation, whatever its own interfaces do.
    /// </summary>
    private bool IsReportedInBaseClass(DeclaredTypeSymbol type, ValueSymbol member)
    {
        for (var baseClass = CheckedBaseClassOf(type); baseClass is not null; baseClass = CheckedBaseClassOf(baseClass))
        {
            if (baseClass.AllInterfaces.Contains(member.ContainingType)
                && !IsOnlyInInterface(baseClass, member)
                && (HasMemberLike(baseClass, member) ? IsReportedForMember(baseClass, member) : FindRunningDefault(baseClass, member) is null))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Reports each argument that a call left out for the default value of an interface method which the called one turns out
    /// not to implement, because its type does not fit (rule 4.11). The types were not known when the call was bound, and neither
    /// were the errors because of which nothing is reported about a call (see <see cref="BindArguments"/>).
    /// </summary>
    /// <remarks>
    /// A known limit: another overload that fits without the argument is not tried again. The call is then reported here or as
    /// ambiguous. As part of an argument, it can also make the call around it mean another overload than it does when the types
    /// are written. This is rare, and writing the return types avoids it.
    /// </remarks>
    private void CheckAssumedDefaults()
    {
        foreach (var (close, function, omitted, defaults, type) in _assumedDefaults)
        {
            if (!HasErrorInDeclaration(function)
                && !MayMeanFailedMember(type, function.Name)
                && !HasUnfittingMember(type, function.Name)
                && !DefaultsInInterfacesOf(type, function.Name).Contains(defaults))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.MissingArgument, close, omitted.Name, function.DisplayName);
            }
        }
    }

    /// <summary>
    /// Gets the interface methods <paramref name="name"/> that <paramref name="type"/> has and that can run on <c>super</c>.
    /// One without a body does not count beside one that has a body and the same parameters.
    /// </summary>
    private List<FunctionSymbol> RunningOnSuper(NamedTypeSymbol type, string name, UseSite site)
    {
        List<FunctionSymbol> methods = [.. EffectiveMembersOf(type, name, isSuper: true, site).OfType<FunctionSymbol>()];
        return methods.FindAll(method => !method.IsAbstract || !methods.Exists(other => !other.IsAbstract && HaveSameParameters(method, other)));
    }

    /// <summary>
    /// Finds the override that runs where the code at <paramref name="site"/> names <paramref name="function"/> on
    /// <paramref name="super"/> because it cannot see the interface of the override (see <see cref="NamedOnSuper"/>).
    /// </summary>
    /// <returns>The override, or <see langword="null"/> if <paramref name="function"/> itself runs.</returns>
    private FunctionSymbol? FindHiddenOverride(FunctionSymbol function, BoundSelfExpression super, UseSite site)
        => function.ContainingType is { IsInterface: true } && InterfacesOnSuperOf(super) is { } type
            ? RunningOnSuper(type, function.Name, site).Find(running => running != function && NamedOnSuper(running, site) == function)
            : null;

    /// <summary>
    /// Gets the type whose interfaces the members of <paramref name="super"/> come from (see
    /// <see cref="BoundSelfExpression.InheritingType"/>), also if it is a class of a library.
    /// </summary>
    private static NamedTypeSymbol? InterfacesOnSuperOf(BoundSelfExpression super)
        => super.InheritingType ?? (NamedTypeSymbol?)(super.SuperType as MetadataTypeSymbol);

    /// <summary>
    /// Checks that <paramref name="member"/>, used at <paramref name="name"/>, does not lose a change if it is a default
    /// interface member and <paramref name="receiver"/> is a struct, or reports that it may (rule 4.4.1.2): it runs on a copy
    /// of the struct, and can call a <c>mutating</c> member of it (see <see cref="FindChangeFrom"/>).
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="receiver">The value that it is used on, or <see langword="null"/> if there is none.</param>
    /// <param name="name">Where the program names the member.</param>
    /// <param name="context">The context of the use.</param>
    private bool CheckDefaultOnStruct(ValueSymbol member, BoundExpression? receiver, TextSpan name, BindingContext context)
    {
        if (receiver?.Type is not NamedTypeSymbol { IsValueType: true } type || member.ContainingType is not { IsInterface: true } named)
            return true;

        // On 'super' the member itself runs, because a struct sees every interface that it lists. An abstract one is no default,
        // which is reported where its accessors or the method are checked.
        var isOnSuper = receiver is BoundSelfExpression { SuperType: not null };
        if (isOnSuper && IsAbstract(member))
            return true;

        var ofInterface = FindRunningDefault(type, member);
        if ((isOnSuper ? member : ofInterface) is not { } running
            || FindChangeFrom(type, running.ContainingType!) is not { } mutating)
        {
            return true;
        }

        // For a default that 'super' reaches, a call through the interface may run a member of the struct or of another interface.
        var isSameThroughInterface = running == ofInterface && !HasMemberLike(type, member);
        var names = new TypeNames([named, type]);
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.DefaultChangesCopy,
            name,
            NotesAt(DeclaredAtOf(mutating), names.Of(type), mutating.Name),
            names.Of(named),
            member.Name,
            names.Of(type),
            mutating.Name,
            isSameThroughInterface ? AdviceToUseThrough([named], receiver, changesStruct: true, context) : "");
        return false;
    }

    /// <summary>
    /// Finds the default that a call of <paramref name="member"/>, one of an interface, through that interface runs on
    /// <paramref name="type"/> if the struct does not implement the member itself. It can be in an interface that the code
    /// cannot see.
    /// </summary>
    /// <returns>The default, or <see langword="null"/> if there is none, so that the struct has to implement the member.</returns>
    private ValueSymbol? FindRunningDefault(NamedTypeSymbol type, ValueSymbol member)
        => WithoutOverridden(InterfaceMembersToRun(type, member.Name).Where(other => other == member || ImplementedBy(other).Contains(member)))
            .Find(candidate => !IsAbstractIn(type, candidate));

    /// <summary>
    /// Finds what a call of <paramref name="member"/>, one of an interface, runs on an object that holds the struct
    /// <paramref name="type"/>: the implementation that the struct declares, or a default, either of which can be explicit.
    /// </summary>
    /// <returns>The method or property, or <see langword="null"/> if it is not one that the program declares.</returns>
    private ValueSymbol? FindRunningMember(NamedTypeSymbol type, ValueSymbol member)
        => FindExplicitImplementation(type, member)
            ?? (FindSettlingInterface(type, member) is not null ? member
                : HasMemberLike(type, member) ? MembersOf(type).FirstOrDefault(own => ImplementedIn(type, own).Contains(member)) : FindRunningDefault(type, member));

    /// <summary>
    /// Finds the first member of <paramref name="type"/> that changes the struct and that a default in
    /// <paramref name="start"/> may call (rule 4.4.1.2): a <c>mutating</c> implementation of a member of that interface, of one
    /// that it extends, or of one with a default that overrides a member of these and runs on the struct.
    /// </summary>
    /// <returns>The method or property, or <see langword="null"/> if there is none.</returns>
    private ValueSymbol? FindChangeFrom(NamedTypeSymbol type, NamedTypeSymbol start)
    {
        List<ValueSymbol> changing = [.. ChangingImplementationsOf(type)];
        if (changing.Count == 0)
            return null;

        HashSet<NamedTypeSymbol> reached = [];
        Stack<NamedTypeSymbol> pending = new([start]);
        while (pending.TryPop(out var next))
        {
            if (!reached.Add(next))
                continue;

            foreach (var extended in next.AllInterfaces)
                pending.Push(extended);
            foreach (var member in PublicMembersOf(next))
            {
                if (FindRunningMember(type, member) is not { ContainingType: { IsInterface: true } declaring })
                    continue;

                pending.Push(declaring);
                foreach (var method in MethodsOf(member).OfType<MetadataMethod>())
                {
                    foreach (var (overriding, _) in OverridesInInterfacesOf(type, method))
                        pending.Push(overriding);
                }
            }
        }

        return changing.Find(member => ImplementedIn(type, member)
            .Any(implemented => implemented is not ValueMemberSymbol { HasSetter: false } && reached.Contains(implemented.ContainingType!)));
    }

    /// <summary>
    /// Gets the one of <paramref name="methods"/> that a call which gives every argument means, if they are members of
    /// extended interfaces that one member can implement together, or <see langword="null"/> if they are not. On <c>super</c>,
    /// as <paramref name="isSuper"/> says, a call means none of several with a body (rule 5.5.9).
    /// </summary>
    private FunctionSymbol? FindOneForAll(ImmutableArray<FunctionSymbol> methods, bool isSuper)
        => AreOfSeveralInterfaces(methods)
            && !(isSuper && methods.Any(static method => !method.IsAbstract))
                ? FindMostSpecific(methods)
                : null;

    /// <summary>
    /// Gets whether <paramref name="methods"/> are declarations of one method in interfaces, or of one indexer. The static
    /// methods of interfaces are separate ones.
    /// </summary>
    private bool AreOfSeveralInterfaces(ImmutableArray<FunctionSymbol> methods)
        => methods.All(method => method.ContainingType is { IsInterface: true } && !IsStatic(method) && AreOneMethod(method, methods[0]));

    /// <summary>
    /// Reports the use at <paramref name="span"/> of <paramref name="property"/> on <c>super</c>, whose members are those of
    /// <paramref name="type"/>, if it is a default property and the type inherits another one (rule 5.5.9). Nothing is reported if
    /// the type may inherit one that settles which is meant (see <see cref="IsUnchecked"/>).
    /// </summary>
    /// <returns>Whether there is another one.</returns>
    private bool ReportAmbiguousSuperProperty(NamedType type, ValueMemberSymbol property, TextSpan span, UseSite site)
    {
        if (property.ContainingType is not { IsInterface: true } || InheritingTypeOf(type) is not { } inheriting)
            return false;

        ValueSymbol[] defaults = [.. EffectiveMembersOf(inheriting, property.Name, isSuper: true, site)
            .Where(static member => member is ValueMemberSymbol { IsAbstract: false })
            .Select(member => NamedOnSuper(member, site))
            .Distinct()];
        if (defaults.Length < 2)
            return false;

        if (inheriting is not DeclaredTypeSymbol declared || !IsUnchecked(declared, property.Name))
            ReportAmbiguousSuper(type, property.Name, defaults, span, site);
        return true;
    }

    /// <summary>
    /// Checks <paramref name="member"/>, one of the interface <paramref name="type"/>, against those of the interfaces that
    /// it extends which it overrides, and links it to them, or reports why it does not fit (rules 4.9 to 4.9.5 and 4.10.4).
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="overridden">What it overrides.</param>
    /// <param name="type">Its interface.</param>
    /// <returns>Whether nothing is reported.</returns>
    private bool BindOverrideInInterface(ValueSymbol member, ImmutableArray<ValueSymbol> overridden, InterfaceSymbol type)
    {
        // One without 'override', which is an error, is linked too, so that nothing more is reported about the two.
        var (isOverride, span, modifiers) = member is PropertySymbol property
            ? (property.IsOverride, property.DeclaredAt, property.Modifiers)
            : (((MethodSymbol)member).IsOverride, DeclarationOf((MethodSymbol)member).Name.Span, DeclarationOf((MethodSymbol)member).Modifiers);
        if (ReportUndeclarableDefault(member, overridden, span, type))
            return false;
        if (member is PropertySymbol overriding)
            overriding.Implement([.. overridden.Cast<ValueMemberSymbol>()]);
        else
            Implement((MethodSymbol)member, type, overridden, compared: null);

        if (!isOverride)
        {
            ReportMissingOverride(member, overridden[0], type);
            return false;
        }

        var hasDefaults = member is MethodSymbol method && ReportDefaultValues(DeclarationOf(method), overridden[0], type);
        if (member is MethodSymbol withDefaults)
            CheckDefaultValues(withDefaults);
        var hasRightVisibility = CheckOverrideVisibility(modifiers, overridden[0], Visibility.Public, type);
        return CheckTypeAgainst(overridden, member) && hasRightVisibility && !hasDefaults;
    }

    /// <summary>
    /// Makes <paramref name="method"/>, one of <paramref name="type"/>, an implementation or override of
    /// <paramref name="implemented"/>, methods of interfaces, and gives it their default values (see
    /// <see cref="DefaultsOf"/>).
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="type">Its type.</param>
    /// <param name="implemented">What it implements.</param>
    /// <param name="compared">The method of the base class that it overrides, or <see langword="null"/>.</param>
    private void Implement(MethodSymbol method, DeclaredTypeSymbol type, IEnumerable<ValueSymbol> implemented, FunctionSymbol? compared)
    {
        ImmutableArray<FunctionSymbol> methods = [.. implemented.Cast<FunctionSymbol>()];
        method.Implement(methods, [.. DefaultsOf(type, methods, compared).Distinct()]);
    }

    /// <summary>
    /// Finds the methods whose default values the member of <paramref name="type"/> that implements
    /// <paramref name="implemented"/> has from them, without those that a method of the .NET base class repeats which
    /// <paramref name="ofClass"/> has its default values from (rule 4.9.3). That member is <paramref name="ofClass"/> or
    /// overrides it.
    /// </summary>
    private IEnumerable<FunctionSymbol> DefaultsOf(DeclaredTypeSymbol type, IEnumerable<FunctionSymbol> implemented, FunctionSymbol? ofClass)
    {
        ImmutableArray<MetadataMethod> ofDotNet = [.. ofClass?.DefaultsDeclarations.OfType<MetadataMethod>().Where(static method => !method.DeclaringType.IsInterface) ?? []];
        return implemented.SelectMany(static method => method.DefaultsDeclarations)
            .Where(declared => !ofDotNet.Any(method => RepeatsDefaultsOf(declared, method, type)));
    }

    /// <summary>
    /// Gets whether <paramref name="method"/>, one with default values that <paramref name="type"/> inherits from its .NET base
    /// class, stands for those of <paramref name="declared"/>, an interface method, too. One of a Silk class does if it has them
    /// from there. C# declares them in both places, so one of a C# class does if the class has the interface.
    /// </summary>
    private bool RepeatsDefaultsOf(FunctionSymbol declared, MetadataMethod method, DeclaredTypeSymbol type)
    {
        var first = FindFirstWithDefaults(method);
        if (first.DeclaringType.Assembly.IsSilk)
            return DefaultsRepeatedBy(first).Contains(declared);

        // A Silk class below the C# one can have the interface too, but does not repeat its default values.
        return declared.ContainingType is MetadataTypeSymbol @interface
            && (type as ClassSymbol)?.DotNetBaseClass?.ClosestOutsideSilk?.Supertypes.Types.Contains(@interface) is true;
    }

    /// <summary>
    /// Checks that at most one of the methods that <paramref name="method"/> overrides and implements declares default values,
    /// or reports two that do (rule 4.9.3). Those that a base class or an interface also has together are reported there.
    /// </summary>
    private void CheckDefaultValues(MethodSymbol method)
    {
        if (method.DefaultsDeclarations.Take(2).ToArray() is not [var first, var second]
            || method.Overridden is { } overridden && overridden.DefaultsDeclarations.Skip(1).Any()
            || method.Implemented.Any(static implemented => implemented.DefaultsDeclarations.Skip(1).Any())
            || HasSeveralDefaultsInBaseClass(method.DeclaringType, method))
        {
            return;
        }

        ReportSeveralDefaults(method.DeclaringType, method.Name, first, second, DeclarationOf(method).Name.Span);
    }

    /// <summary>
    /// Finds the methods whose default values the member of <paramref name="type"/> that is like <paramref name="method"/>
    /// has: its own, and those of the interface methods that it implements there.
    /// </summary>
    /// <returns>The methods, or none if <paramref name="type"/> has no such member.</returns>
    private FunctionSymbol[] FindDefaultsTogether(DeclaredTypeSymbol type, FunctionSymbol method)
    {
        if (FindMemberLike(type, method) is not FunctionSymbol member)
            return [];

        var ofInterfaces = DefaultsOf(type, InterfaceMembersLike(method, type).OfType<FunctionSymbol>(), member);
        return [.. member.DefaultsDeclarations.Concat(ofInterfaces.Where(declared => !IsUnrelatedInDotNet(type, declared, member))).Distinct()];
    }

    /// <summary>
    /// Gets whether the member like <paramref name="method"/> that the base class of <paramref name="type"/> in the program has
    /// takes default values from several declarations, which has been reported there.
    /// </summary>
    private bool HasSeveralDefaultsInBaseClass(DeclaredTypeSymbol type, FunctionSymbol method)
        => BaseClassOf(type) is { } baseClass && FindDefaultsTogether(baseClass, method).Length > 1;

    /// <summary>
    /// Finds the method that a message names as the one that declares the default values of <paramref name="method"/>, which
    /// <paramref name="type"/> has. In metadata, a method of a Silk class repeats those of what it overrides or implements, which
    /// is where they are declared (rule 4.9.3). If that is in an interface that the type cannot use, the method stands for it.
    /// </summary>
    private FunctionSymbol FindDeclarationOfDefaults(DeclaredTypeSymbol type, FunctionSymbol method)
    {
        if (method is not MetadataMethod { DeclaringType.IsInterface: false } ofClass)
            return method;

        // The class of the method says what it implements. A class below may implement the same member with another one.
        var first = FindFirstWithDefaults(ofClass);
        return first.DeclaringType.Assembly.IsSilk
            ? DefaultsRepeatedBy(first).FirstOrDefault(declared => CanUse(type, declared.ContainingType), first)
            : first;
    }

    /// <summary>
    /// Finds the method that <paramref name="method"/>, one of a class of another assembly with default values, has them from:
    /// the first one with any among those that it overrides, or itself. A method of C# declares its own, whatever it overrides.
    /// </summary>
    private static MetadataMethod FindFirstWithDefaults(MetadataMethod method)
    {
        var first = method;
        foreach (var overridden in method.DeclaringType.WithOverridden(method).TakeWhile(static overridden => overridden.HasDefaults))
        {
            first = overridden;
            if (!first.DeclaringType.Assembly.IsSilk)
                break;
        }

        return first;
    }

    /// <summary>
    /// Gets the interface methods whose default values <paramref name="method"/> repeats in metadata because it implements them,
    /// or none if it declares its own. It is one of a Silk class that overrides none with default values.
    /// </summary>
    private IEnumerable<FunctionSymbol> DefaultsRepeatedBy(MetadataMethod method)
        => InterfaceMembersLike(method, method.DeclaringType).OfType<FunctionSymbol>().SelectMany(static implemented => implemented.DefaultsDeclarations);

    /// <summary>
    /// Reports at <paramref name="span"/> that the member <paramref name="name"/> of <paramref name="type"/> has the default values
    /// of both <paramref name="first"/> and <paramref name="second"/> (rule 4.9.3).
    /// </summary>
    private void ReportSeveralDefaults(DeclaredTypeSymbol type, string name, FunctionSymbol first, FunctionSymbol second, TextSpan span)
    {
        (first, second) = (FindDeclarationOfDefaults(type, first), FindDeclarationOfDefaults(type, second));
        var names = new TypeNames([OwnerOf(first), OwnerOf(second)]);
        var (one, other) = (names.Of(OwnerOf(first)), names.Of(OwnerOf(second)));
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.SeveralDefaultValues,
            span,
            [.. NotesAt(DeclaredAtOf(first), one, name), .. NotesAt(DeclaredAtOf(second), other, name)],
            name,
            $"{one}.{name}",
            $"{other}.{name}");
    }

    /// <summary>
    /// Infers the types that tell whether a member of a class or struct implements a method with default values which another
    /// type implements explicitly, or is unrelated to it (rule 4.11). A call that is bound to infer another type then has the
    /// right default values, unless the types depend on one another (see <see cref="CheckAssumedDefaults"/>).
    /// </summary>
    private void InferMembersBesideExplicit()
    {
        foreach (var type in _typesInOrder.Where(static type => type is not InterfaceSymbol && !type.HasUnknownSupertypes))
        {
            foreach (var method in type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => member is FunctionSymbol { HasDefaults: true } && HasExplicitMember(type, member.Name)))
            {
                // An override comes after what it overrides (see 'InferOverriddenTypes').
                foreach (var member in MembersLike(type, method).Reverse().Concat(FindSharedMembers(method, type)))
                    _ = TypeOf(member);
            }
        }
    }

    /// <summary>
    /// Checks what every class and interface inherits from its interfaces, once every declaration is known, so that the
    /// types of members can be inferred. A type comes after those that it inherits from, which are not reported again.
    /// </summary>
    private void CheckInheritedDefaults()
    {
        HashSet<DeclaredTypeSymbol> seen = [];
        Stack<(DeclaredTypeSymbol Type, bool AreSupertypesChecked)> pending = new(_typesInOrder.AsEnumerable().Reverse().Select(static type => (type, false)));
        while (pending.TryPop(out var next))
        {
            var (type, areSupertypesChecked) = next;
            if (areSupertypesChecked)
            {
                if (!type.HasUnknownSupertypes)
                    CheckInheritedDefaults(type);
            }
            else if (seen.Add(type))
            {
                pending.Push((type, true));
                foreach (var listed in type.Interfaces.OfType<InterfaceSymbol>())
                    pending.Push((listed, false));
                if (BaseClassOf(type) is { } baseClass)
                    pending.Push((baseClass, false));
            }
        }
    }

    /// <summary>
    /// Reports the members that <paramref name="type"/> inherits from several interfaces and must override, because one of
    /// them has a body (rule 4.11), and the default values that an inherited or generated member would have from several
    /// declarations (rule 4.9.3).
    /// </summary>
    private void CheckInheritedDefaults(DeclaredTypeSymbol type)
    {
        CheckInheritedExplicitMembers(type);
        CheckBodiesOfDotNet(type);
        CheckUnmatchedByDotNet(type);
        HashSet<ValueSymbol> ofBaseClass = [.. InterfacesOfBaseClass(type).SelectMany(PublicMembersOf)];

        // One that a base class or an interface implements explicitly conflicts with no other. If the type implements it again,
        // only the type of that member is wrong.
        var inherited = WithoutOverridden(InterfaceMembersOf(type)
                .Where(member => !IsOnlyInInterface(type, member, includesOwn: false) && !IsApartInDotNet(type, member, includesOwn: false)))
            .OrderByDescending(ofBaseClass.Contains)
            .ThenByDescending(member => HasDotNetInterface(type, member.ContainingType));
        foreach (var named in inherited.GroupBy(static member => member.Name).Where(named => !MayMeanFailedMember(type, named.Key)))
        {
            List<ValueSymbol> remaining = [.. named];
            while (remaining is [var first, ..])
            {
                var same = remaining.FindAll(other => AreSameMember(first, other));
                remaining.RemoveAll(same.Contains);

                // The members of the base class come first, so the last one is new if any is.
                if (ofBaseClass.Contains(same[^1]) || IsInConflict(type, first))
                    continue;

                CheckInheritedTogether(type, same);
                if (type is not InterfaceSymbol
                    && first is FunctionSymbol method
                    && FindMemberLike(type, method) is FunctionSymbol member
                    && !type.Methods.Contains(member)
                    && FindDefaultsTogether(type, method) is [var one, var other, ..]
                    && !HasSeveralDefaultsInBaseClass(type, method))
                {
                    ReportSeveralDefaults(type, first.Name, one, other, SpanOfListed(type, OwnerOf(same[^1])));
                }
            }
        }
    }

    /// <summary>
    /// Reports the members of .NET interfaces that have a body and that a member of the .NET base class of
    /// <paramref name="type"/> implements (rule 4.11), but for which the runtime would run the body, or a member of the base
    /// class that another hides, if Silk cannot declare the bridge to the right one (rule 10.5.4).
    /// Those without a body have been reported (see <see cref="CheckRequiredDotNetMembers"/>), and so have those with several
    /// (see <see cref="CheckBodiesOfDotNet"/>) and those of the base class.
    /// </summary>
    private void CheckUnmatchedByDotNet(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase })
            return;

        foreach (var inherited in type.AllInterfaces.Except(InterfacesOfBaseClass(type)).OfType<MetadataTypeSymbol>())
        {
            var unmatched = SlotsOf(inherited)
                .Where(dotNetBase.HasUnmatchedMethodFor)
                .Where(method => !PublicMembersOf(inherited).Any(member => IsOrHasAccessor(member, method) && IsInConflict(type, member)))
                .Select(inherited.DescribeMemberOf)
                .Where(member => member is { Obstacle: not null } or { IsAccessible: false } && !HasSeveralBodies(type, member))
                .DistinctBy(static member => member.Name);
            foreach (var member in unmatched)
                ReportUndeclarableMember(type, inherited, member.Name, member.Obstacle ?? "it is not accessible", SpanOfListed(type, inherited));
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> or one that it inherits from has been reported for <paramref name="unnamed"/>, a
    /// member of a .NET interface that no program can name, because several interfaces give it a body.
    /// </summary>
    private bool HasSeveralBodies(DeclaredTypeSymbol type, AbstractMember unnamed)
        => SelfAndSupertypesOf(type).Any(inherited => _conflictingUnnamed.Contains((inherited, (unnamed.DeclaringType, unnamed.Name))));

    /// <summary>
    /// Reports the members of .NET interfaces that <paramref name="type"/> must override, because several of its interfaces give
    /// them a body, at least one as a .NET interface does in a member that no program can name (see
    /// <see cref="OverridesInInterfacesOf"/>), also where no program can override them. Those that the base class
    /// inherits like this have been reported.
    /// </summary>
    private void CheckBodiesOfDotNet(DeclaredTypeSymbol type)
    {
        ImmutableArray<NamedTypeSymbol> ofBase = [.. InterfacesOfDotNetBase(type), .. InterfacesOfBaseClass(type)];
        var overridden = ofBase.Union(type.AllInterfaces).OfType<MetadataTypeSymbol>()
            .SelectMany(inherited => UnnamedOverridesOf(type, inherited))
            .Select(static other => other.Overridden)
            .Distinct();
        foreach (var method in overridden)
        {
            // Those of the base class come first, so the last one is new if any is.
            var overrides = OverridesInInterfacesOf(type, method).OrderByDescending(other => ofBase.Contains(other.Interface)).ToList();
            if (overrides is not [var (first, _), .., var (second, _)]
                || overrides.TrueForAll(static other => other.IsAbstract)
                || !overrides.Exists(other => HasUnnamedOverrides(type, other.Interface)))
            {
                continue;
            }

            // Those that no program can name, such as an event, have accessors that are reported together.
            if (PublicMembersOf(method.DeclaringType).FirstOrDefault(member => IsOrHasAccessor(member, method)) is not { } member)
            {
                var unnamed = method.DeclaringType.DescribeMemberOf(method);
                if (!IsImplementedByDotNet(type, unnamed, method)
                    && !HasSeveralBodies(type, unnamed)
                    && _conflictingUnnamed.Add((type, (unnamed.DeclaringType, unnamed.Name))))
                {
                    ReportUndeclarableMember(type, unnamed.DeclaringType, unnamed.Name, unnamed.Obstacle ?? "it is not accessible", SpanOfListed(type, second));
                }

                continue;
            }

            if (HasMemberInstead(type, member)
                || IsInConflict(type, member)
                || IsKeptByDotNet(type, member)
                || FindExplicitImplementation(type, member)?.ContainingType is { } implementing && (implementing == type || !implementing.IsInterface)
                || OnlyLacksOverride(type, member))
            {
                continue;
            }

            DeclareConflict(type, member);
            if (IsUnchecked(type, member.Name) || IsReportedInBaseClass(type, member) || ReportUndeclarableDefault(member, [member], SpanOfListed(type, second), type))
                continue;

            var names = new TypeNames([type, first, second]);
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.SeveralDefaults, SpanOfListed(type, second), names.Of(type), member.Name, names.Of(first), names.Of(second), AdviceToChooseOne(type, member, member));
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> has a member like <paramref name="member"/>, one of a .NET interface, that comes
    /// before the bodies which its interfaces give that one, or is reported because it does not fit (rule 4.11). Beside an
    /// explicit body, a member that does not fit is unrelated. So is one that the type inherits if Silk cannot declare
    /// <paramref name="member"/> and .NET does not match the two, or not every accessor.
    /// </summary>
    private bool HasMemberInstead(DeclaredTypeSymbol type, ValueSymbol member)
    {
        return HasMemberLike(type, member)
            && !IsOnlyInInterface(type, member)
            && (DeclarationObstacleOf(member) is null
                || IsReportedItself()
                || IsImplementedByDotNet(type, member)
                || MethodsOf(member).All(IsMatched) && (!HasDotNetInterface(type, member.ContainingType) || IsMatchedAgain()));

        // One that the type declares is reported because it looks like an implementation, except for a property that overrides one
        // which is not public.
        bool IsReportedItself()
            => MembersLike(type, member).FirstOrDefault() is { } own
                && own.ContainingType == type
                && !(own is PropertySymbol && OverriddenBy(own) is { } overridden && VisibilityOf(overridden) != Visibility.Public);

        // The runtime matches each accessor of a property for itself.
        bool IsMatched(FunctionSymbol slot)
            => MembersLike(type, member).Any(own => own.ContainingType != type
                && IsPublicInstanceMember(own)
                && MethodsOf(own).Any(method => method.IsVirtual && method.Visibility == Visibility.Public && method.Name == slot.Name && HasRuntimeSignatureOf(method, slot)));

        // The runtime keeps what it found for an interface of the .NET base class. It only looks again at the members that a class
        // with an abstract base class declares itself.
        bool IsMatchedAgain()
        {
            for (var current = type as ClassSymbol; current is not null; current = BaseClassOf(current))
            {
                if (current.HasAbstractBaseClass
                    && MembersLike(current, member).FirstOrDefault() is { } own
                    && own.ContainingType == current
                    && IsPublicInstanceMember(own))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Gets whether the .NET base class of <paramref name="type"/> has the interface of <paramref name="member"/> and implements
    /// it. That comes before every body in an interface, whatever members the classes of Silk below it have (rule 4.11).
    /// </summary>
    private bool IsKeptByDotNet(DeclaredTypeSymbol type, ValueSymbol member)
        => HasDotNetInterface(type, member.ContainingType)
            && SlotsOf(member).All(slot => slot is MetadataMethod method && IsImplementedByDotNet(type, method));

    /// <summary>
    /// Reports <paramref name="members"/>, which <paramref name="type"/> inherits from its interfaces and which have the same
    /// name and parameters, if it must override them, also where no program can (rule 10.5.4), or cannot inherit them together.
    /// An interface may inherit those that no one member can override, and the uses of its members say which one is meant (rule
    /// 4.9.1).
    /// </summary>
    private void CheckInheritedTogether(DeclaredTypeSymbol type, List<ValueSymbol> members)
    {
        if (members.Count < 2)
            return;

        // Without an inferred type, what no one member can implement in a class or struct has been reported (see
        // CheckInheritedInterfaceMembers).
        foreach (var (i, member) in members.Index())
        {
            if (members.Take(i).FirstOrDefault(other => !CanHaveOneImplementation(other, member) && !AreOfDotNetBase(type, other, member)) is not { } other)
                continue;

            if (type is not InterfaceSymbol)
            {
                ReportConflict(type, other, member, SpanOfListed(type, OwnerOf(members[^1])));
                DeclareConflict(type, members[0]);
            }

            return;
        }

        // Each is checked, because the .NET base class can implement one for an interface of its own and not the others.
        var unimplemented = members.FindAll(member => !HasMemberLike(type, member));
        if (unimplemented.Count < 2 || unimplemented.Find(member => !IsAbstractIn(type, member)) is not { } @default)
            return;

        // One that is named like an accessor is reported, or an accessor that is named like it.
        if (type is not InterfaceSymbol && unimplemented.Exists(member => FindMatchOfOtherKind(type, member) is not null))
            return;

        var (first, second) = @default == unimplemented[0] ? (@default, unimplemented[1]) : (unimplemented[0], @default);
        if (!ReportUndeclarableDefault(first, unimplemented, SpanOfListed(type, OwnerOf(second)), type))
            ReportSeveralImplementations(type, first, first, second);
        DeclareConflict(type, members[0]);
    }

    /// <summary>
    /// Reports that <paramref name="type"/> inherits <paramref name="member"/>, one of an interface, with both
    /// <paramref name="first"/> and <paramref name="second"/>, which two of its interfaces declare, and must override it (rule 4.11).
    /// </summary>
    private void ReportSeveralImplementations(DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol first, ValueSymbol second)
    {
        if (IsUnchecked(type, member.Name))
            return;

        var names = new TypeNames([type, OwnerOf(first), OwnerOf(second)]);
        var (one, other) = (names.Of(OwnerOf(first)), names.Of(OwnerOf(second)));
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.SeveralDefaults,
            SpanOfListed(type, OwnerOf(second)),
            [.. NotesAt(DeclaredAtOf(first), one, first.Name), .. NotesAt(DeclaredAtOf(second), other, second.Name)],
            names.Of(type),
            member.Name,
            one,
            other,
            AdviceToChooseOne(type, member, member == first ? second : member));
    }

    /// <summary>
    /// Gets what a message advises to do about <paramref name="member"/>, which <paramref name="type"/> has from several
    /// interfaces, together with <paramref name="other"/>, unless both are the same one. An interface cannot override one that another
    /// member hides, except explicitly (rule 4.10.3), and neither can a type that has something unrelated with its name, or that would
    /// need one member with two types.
    /// </summary>
    /// <returns>The advice with what comes before it, or an empty string if the type cannot use the interface that it would name.</returns>
    private string AdviceToChooseOne(DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol other)
    {
        var isTaken = HasMemberLike(type, member)
            || (member is FunctionSymbol ? type.FindProperty(member.Name) is not null : type.Methods.Any(own => own.Name == member.Name))
            || _bodyScopes[type].LookupLocalType(member.Name) is not null
            || FindMemberHiddenBy(type, member) is not null
            || InterfaceMembersLike(member, type).Any(inherited => IsHiddenInDotNet(type, inherited) || !CanHaveOneImplementation(inherited, member));
        if (!isTaken)
            return "; override it to choose one";

        // One that both override settles it. Otherwise, one without a body is still missing if the other is implemented.
        var declared = DeclaredFor(member).Intersect(DeclaredFor(other)).FirstOrDefault() ?? DeclaredFor(IsAbstractIn(type, other) ? other : member).First();
        return AdviceToImplementExplicitly(type, declared, "it") is { } advice ? $"; {advice}" : "";

        // An interface that only overrides a member does not declare it.
        static IEnumerable<ValueSymbol> DeclaredFor(ValueSymbol inherited) => ImplementedBy(inherited).Any() ? ImplementedBy(inherited).SelectMany(DeclaredFor) : [inherited];
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> declares a member that would implement <paramref name="member"/>, one of an
    /// interface, but is not marked <c>override</c>. That is reported, and says all that is left to do.
    /// </summary>
    private bool OnlyLacksOverride(DeclaredTypeSymbol type, ValueSymbol member)
        => MembersLike(type, member).FirstOrDefault() is { } own && own.ContainingType == type && LacksOverride(own, member);

    private static bool IsAbstract(ValueSymbol member) => member is FunctionSymbol { IsAbstract: true } or ValueMemberSymbol { IsAbstract: true };

    /// <summary>
    /// Gets whether <paramref name="type"/> declares a member like <paramref name="member"/>, one of its interfaces, or has
    /// one apart from its interfaces, which wins over it (rule 4.11), whether it fits or not. No program can name every one of
    /// a .NET base class.
    /// </summary>
    private bool HasMemberLike(NamedTypeSymbol type, ValueSymbol member)
    {
        if (type is not DeclaredTypeSymbol declared)
            return FindMemberLike(type, member) is not null;

        return (member is FunctionSymbol method
                ? declared.Methods.Any(own => own.Name == method.Name && HaveSameParameters(own, method))
                : declared.FindProperty(member.Name) is not null)
            || InheritsMemberLike(declared, member)
            || IsImplementedByDotNet(declared, member);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> has a member like <paramref name="member"/>, one of an interface, that it does not
    /// declare itself, whether it fits or not: it inherits one from its base classes, or the compiler generates one. An
    /// interface never does.
    /// </summary>
    private bool InheritsMemberLike(DeclaredTypeSymbol type, ValueSymbol member)
        => member is FunctionSymbol method
            ? GeneratedMethodsOf(type, method.Name).Concat(InheritedMethodsOf(type, method.Name)).Any(inherited => CanBeLike(inherited, method, type))
            : PropertiesToInheritOf(type, member.Name).Any();

    /// <summary>
    /// Gets where the header of <paramref name="type"/> lists <paramref name="inherited"/>, an interface, or one that extends
    /// it, or the name of the type if only its base class has it.
    /// </summary>
    private TextSpan SpanOfListed(DeclaredTypeSymbol type, TypeSymbol inherited)
        => type.Interfaces.LastOrDefault(listed => _core.IsSubtype(listed, inherited)) is { } listed
            ? _listedInterfaces[(type, listed)]
            : type.Declaration.Name.Span;
}
