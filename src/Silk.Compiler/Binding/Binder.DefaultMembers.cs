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
/// The interface members with a body, which other types inherit, those that an interface overrides, and what a type cannot
/// inherit together because of them. The default values of interface methods are here too.
/// </summary>
internal sealed partial class Binder
{
    // The parameters that a call left to the default value of an interface method while a type was being inferred, with where
    // the call ends, the function that it calls, that method, and the type that the call is made on, which has the interface.
    private readonly List<(TextSpan Close, FunctionSymbol Function, ParameterSymbol Omitted, FunctionSymbol Defaults, NamedType Type)> _assumedDefaults = [];

    /// <summary>
    /// Gets the members <paramref name="name"/> that <paramref name="type"/> inherits from its interfaces, without those that
    /// another interface among them overrides, whatever path they come through. The overrides that an interface
    /// declares itself take the place of what they override too, except on a <c>super</c> in its own code, which means only
    /// what it inherits.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="isSuper">Whether they are used on <c>super</c>. They are then those that can run (see <see cref="NamedOnSuper"/>).</param>
    /// <param name="site">The use. An override that the code there cannot use does not hide what it overrides.</param>
    private List<ValueSymbol> EffectiveMembersOf(NamedTypeSymbol type, string name, bool isSuper, UseSite site)
    {
        var includesOwn = !(isSuper && type is DeclaredTypeSymbol declared && site.Scope.IsIn(declared));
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
    /// that says the most, whose type the code can use.
    /// </summary>
    private ValueSymbol NamedOnSuper(ValueSymbol member, UseSite site)
        => IsVisible(member, site)
            ? member
            : ImplementedBy(member).Where(overridden => IsVisible(overridden, site)).Aggregate((most, other) => HasMoreAccessorsOrMoreSpecificType(other, most) ? other : most);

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
            => ((MetadataTypeSymbol)other.ContainingType!).ExtendedInterfaces.Contains(hidden) && MemberSignatures.AreSameMember(other, member)));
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
            => !_unknownMembers.IsInConflict(type, first) && (first.HasOtherDefaultsThan(second) || HaveNoMostSpecific(first));

        bool HaveNoMostSpecific(FunctionSymbol method)
            => FindMostSpecific(members.FindAll(member => MemberSignatures.AreSame(member, method))) is null;

        bool CanRunOnSuper(FunctionSymbol method)
            => !method.IsAbstract
                || members.FindAll(member => member == method || MemberSignatures.AreSame(member, method)) is var same && same[0] == method && same.TrueForAll(static member => member.IsAbstract);

        bool IsImplementedByType(FunctionSymbol method)
            => isSuper && type is DeclaredTypeSymbol declared
                ? InheritedMethodsOf(declared, name).Any(inherited => MemberSignatures.AreSame(inherited, method, LookupLevels.Of(declared)))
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
            var same = methods.FindAll(other => other == method || MemberSignatures.AreSame(other, method) && !areDistinct(other, method));
            return (FindMostSpecific(same) ?? same[0]) == method;
        });

    /// <summary>
    /// Finds the one of <paramref name="declarations"/> of a method or indexer in several interfaces that a use of it means: the
    /// first whose type fits all the others. An indexer must also have the accessors of the others.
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
    /// Gets <paramref name="candidates"/>, the methods or indexers of a value whose type is a .NET one, with those that several
    /// interfaces declare as one, as <see cref="InterfaceMethodsOf"/> gives them for a type of the program. One that another
    /// hides still counts for itself where that one does not fit the call.
    /// </summary>
    private Candidates WithOneForSeveralInterfaces(Candidates candidates)
    {
        ImmutableArray<FunctionSymbol> members = [.. candidates.Levels
            .SelectMany(static level => level)
            .Where(static member => member is MetadataFunction { DeclaringType.IsInterface: true, Hiders.IsEmpty: true } && !member.IsStatic)];
        return members.Length < 2 ? candidates : candidates with
        {
            Levels = [.. candidates.Levels.Select(level => WithoutRepeated([.. level], AreDistinct).ToImmutableArray())],
            InterfaceMembers = members,
        };

        bool AreDistinct(FunctionSymbol first, FunctionSymbol second)
            => !members.Contains(first)
                || !members.Contains(second)
                || first.HasOtherDefaultsThan(second)
                || FindMostSpecific([.. members.Where(member => MemberSignatures.AreSame(member, first))]) is null;
    }

    /// <summary>
    /// Finds the methods <paramref name="name"/> without default values that <paramref name="type"/>, a class or struct,
    /// inherits from its base classes or that the compiler generates for it, and that implement an interface method with
    /// some in it, each with that method. One that names a hidden override on <c>super</c> (see
    /// <see cref="NamedOnSuper"/>) has the values of that too.
    /// </summary>
    /// <returns>The methods, or <see langword="null"/> if there are none.</returns>
    private Dictionary<FunctionSymbol, FunctionSymbol>? FindInheritedDefaults(NamedType type, string name, UseSite site)
    {
        if (type.InheritingType is not { IsInterface: false } inheriting)
            return null;

        Dictionary<FunctionSymbol, FunctionSymbol>? found = null;
        foreach (var declared in DefaultsInInterfacesOf(type, name))
        {
            // On 'super', the type's own method does not count.
            var member = type.PlainSuperOf is not { } user
                ? FindMemberLike(inheriting, declared) as FunctionSymbol
                : InheritedMethodsOf(user, name).FirstOrDefault(inherited => MemberSignatures.AreSame(inherited, declared, LookupLevels.Of(user)));
            if (member is null
                && type.IsSuper
                && RunningOnSuper(inheriting, name, site).Find(running => MemberSignatures.AreSame(running, declared, LookupLevels.Of(inheriting)) && running.DefaultsDeclarations.Contains(declared)) is { } running)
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
            return type.InheritingType is { } inheriting ? DefaultsOnClass(inheriting, name) : [];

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
        return methods.Contains(false) && type.ExtendedClass is { } baseClass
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
            || MetadataTypeSymbol.FindOutsideSilk(type)?.HasSupertype(method.ContainingType) is true)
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
            ? fits is null && inherited is FunctionSymbol own && !FindMembersToOverrideAgain(own).IsEmpty
            : fits is not false && IsPublicInstanceMember(inherited);
    }

    /// <summary>
    /// Gets whether <paramref name="member"/> is reported because its type does not fit what it overrides, as far as the types are known.
    /// </summary>
    private bool IsReportedOverride(ValueSymbol member)
        => OverriddenBy(member) is { } overridden
            && _inference.CanCompare([member, overridden])
            && (MisfitsOf(member, overridden) & (Misfits.AnyType | Misfits.Unknown)) != Misfits.None;

    /// <summary>
    /// Gets whether <paramref name="member"/> can implement <paramref name="method"/>, one of an interface of
    /// <paramref name="type"/>, and those that .NET cannot implement apart from it, or <see langword="null"/> if a type that
    /// tells is not known yet.
    /// </summary>
    private bool? FitsShared(ValueSymbol member, FunctionSymbol method, NamedTypeSymbol type)
    {
        var shared = FindSharedMembers(method, type);
        return _inference.CanCompare(shared.Append(member)) ? shared.All(other => CanImplement(member, other)) : null;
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
            && member.DeclarationObstacle is null
            && MembersLike(type, member).FirstOrDefault() is { } closest
            && (FindMemberLikeThatIsNotPublic(type, member) is not null || _inference.CanCompare([closest, member]) && FindFittingMember(type, member) is null)
            && type.CreatableLibraryClass?.AllInterfaces.Contains(member.ContainingType) is not true
            && (type.CreatableBaseClass is not { } checkedBase
                || !checkedBase.AllInterfaces.Contains(member.ContainingType)
                || IsReportedForMember(checkedBase, member))
            && !IsImplementedByDotNet(type, member);

    /// <summary>
    /// Gets what <see cref="IsReportedForMember"/> does, except that what a class that is not from Silk runs for its own interfaces
    /// is not compared.
    /// </summary>
    private bool LacksImplementation(DeclaredTypeSymbol type, FunctionSymbol method)
        => MetadataTypeSymbol.FindOutsideSilk(type)?.HasSupertype(method.ContainingType) is not true && IsReportedForMember(type, method);

    /// <summary>
    /// Gets whether a base class of <paramref name="type"/> in the program leaves out <paramref name="member"/>, one of an
    /// interface, or has a member that cannot implement it, and is reported for that. Once the class implements it, the type
    /// has that implementation, whatever its own interfaces do.
    /// </summary>
    private bool IsReportedInBaseClass(DeclaredTypeSymbol type, ValueSymbol member)
    {
        for (var baseClass = type.CreatableBaseClass; baseClass is not null; baseClass = baseClass.CreatableBaseClass)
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
    /// not to implement, because its type does not fit. The types were not known when the call was bound, and neither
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
                && !_unknownMembers.MayMeanFailed(type, function.Name)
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
        return methods.FindAll(method => !method.IsAbstract || !methods.Exists(other => !other.IsAbstract && MemberSignatures.AreSame(method, other)));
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
    /// interface member and <paramref name="receiver"/> is a struct, or reports that it may: it runs on a copy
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
    /// <paramref name="start"/> may call: a <c>mutating</c> implementation of a member of that interface, of one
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
    /// as <paramref name="isSuper"/> says, a call means none of several with a body.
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
        => methods.All(method => method.ContainingType is { IsInterface: true } && !method.IsStatic && MemberSignatures.AreSame(method, methods[0]));

    /// <summary>
    /// Finds <paramref name="property"/>, used on <c>super</c>, whose members are those of <paramref name="type"/>, unless it is a
    /// default property and the type inherits another one. It is unknown which is meant if the type may inherit one that settles it
    /// (see <see cref="UnknownMembers.IsUnchecked"/>).
    /// </summary>
    private MemberLookup UnlessAmbiguousOnSuper(NamedType type, ValueMemberSymbol property, UseSite site)
    {
        if (property.ContainingType is not { IsInterface: true } || type.InheritingType is not { } inheriting)
            return new MemberLookup.Found(property);

        ImmutableArray<ValueSymbol> defaults = [.. EffectiveMembersOf(inheriting, property.Name, isSuper: true, site)
            .Where(static member => member is ValueMemberSymbol { IsAbstract: false })
            .Select(member => NamedOnSuper(member, site))
            .Distinct()];
        return defaults.Length < 2 ? new MemberLookup.Found(property)
            : inheriting is DeclaredTypeSymbol declared && _unknownMembers.IsUnchecked(declared, property.Name) ? new MemberLookup.Unknown()
            : new MemberLookup.Ambiguous(defaults);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> has a member like <paramref name="member"/>, one of a .NET interface, that comes
    /// before the bodies which its interfaces give that one, or is reported because it does not fit. Beside an
    /// explicit body, a member that does not fit is unrelated. So is one that the type inherits if Silk cannot declare
    /// <paramref name="member"/> and .NET does not match the two, or not every accessor.
    /// </summary>
    private bool HasMemberInstead(DeclaredTypeSymbol type, ValueSymbol member)
    {
        return HasMemberLike(type, member)
            && !IsOnlyInInterface(type, member)
            && (member.DeclarationObstacle is null
                || IsReportedItself()
                || IsImplementedByDotNet(type, member)
                || MethodsOf(member).All(IsMatched) && (!type.HasDotNetInterface(member.ContainingType) || IsMatchedAgain()));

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
                && MethodsOf(own).Any(method => method.IsVirtual && method.Visibility == Visibility.Public && MemberSignatures.HaveSameSlot(method, slot)));

        // The runtime keeps what it found for an interface of the .NET base class. It only looks again at the members that a class
        // with an abstract base class declares itself.
        bool IsMatchedAgain()
        {
            for (var current = type as ClassSymbol; current is not null; current = current.BaseClass)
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
    /// it. That comes before every body in an interface, whatever members the classes of Silk below it have.
    /// </summary>
    private bool IsKeptByDotNet(DeclaredTypeSymbol type, ValueSymbol member)
        => type.HasDotNetInterface(member.ContainingType)
            && SlotsOf(member).All(slot => slot is MetadataMethod method && IsImplementedByDotNet(type, method));

    /// <summary>
    /// Gets whether <paramref name="type"/> declares a member like <paramref name="member"/>, one of its interfaces, or has
    /// one apart from its interfaces, which wins over it, whether it fits or not. No program can name every one of
    /// a .NET base class.
    /// </summary>
    private bool HasMemberLike(NamedTypeSymbol type, ValueSymbol member)
    {
        if (type is not DeclaredTypeSymbol declared)
            return FindMemberLike(type, member) is not null;

        return (member is FunctionSymbol method
                ? declared.Methods.Any(own => own.Name == method.Name && MemberSignatures.AreSame(own, method))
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
            ? type.FindGeneratedMethods(method.Name).Concat(InheritedMethodsOf(type, method.Name)).Any(inherited => CanBeLike(inherited, method, type))
            : PropertiesToInheritOf(type, member.Name).Any();
}
