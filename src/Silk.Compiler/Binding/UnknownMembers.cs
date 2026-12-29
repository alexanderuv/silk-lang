using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members that are not known because of an error that has been reported: those that failed themselves, by their names, those that a
/// type may inherit from a supertype that is unknown, and those of which a type inherits several and must choose. A use that may mean one of
/// them reports nothing.
/// </summary>
/// <remarks>
/// The checks that compare the members of a type with those that it inherits work by name, so they stop by name: whether they would find
/// an error once the member is corrected is not known. A conflict is known more exactly, by the name and the parameters.
/// </remarks>
/// <param name="types">The types of the program.</param>
/// <param name="core">The .NET types of the program's references.</param>
internal sealed class UnknownMembers(ProgramTypes types, CoreTypes core)
{
    // The names of the members of each type that have an error in their declarations, or that have been reported for what they
    // override, implement or hide. Of a member that is not supported, only the name is known. An error in a default
    // value does not count, because those are bound only with the bodies.
    private readonly HashSet<(DeclaredTypeSymbol Type, string Name)> _failed = [];

    // The names of the members that each type has been reported for because it leaves them out, or because it inherits several
    // and must choose. What it declares once that is corrected is what 'super' means in its subtypes.
    private readonly HashSet<(DeclaredTypeSymbol Type, string Name)> _undecided = [];

    // One of the interface members that cannot be inherited together, by the type that inherits them and has been reported.
    // It stands for all those with its name and parameters.
    private readonly Dictionary<DeclaredTypeSymbol, List<ValueSymbol>> _conflicting = [];

    // The same for the members of .NET interfaces that no program can name, by the interface that declares each and its name.
    private readonly HashSet<(DeclaredTypeSymbol Type, MetadataTypeSymbol Declaring, string Name)> _conflictingUnnamed = [];

    // The members used on 'super' so far, with where the errors about each use are, or null once '_undecided' is complete.
    // A body that is bound to infer a type can come before.
    private List<(NamedType Type, string Name, TextSpan Span)>? _earlyUsesOnSuper = [];

    /// <summary>
    /// Adds the member <paramref name="name"/> of <paramref name="type"/>, which has been reported, here or by the parser, so that the uses
    /// of the name report nothing more, and neither do the checks of the type and its subtypes (see <see cref="IsUnchecked"/>).
    /// </summary>
    public void Add(DeclaredTypeSymbol type, string name)
    {
        if (_failed.Add((type, name)))
            types.MembersOf(type).AddValueCandidate(VariableSymbol.OfFailedDeclaration(name));
    }

    /// <summary>
    /// Adds the member <paramref name="name"/>, which <paramref name="type"/> has been reported for because it leaves it out or must choose
    /// one of several.
    /// </summary>
    public void AddUndecided(DeclaredTypeSymbol type, string name) => _undecided.Add((type, name));

    /// <summary>
    /// Adds that <paramref name="type"/> has been reported for inheriting several members like <paramref name="member"/>,
    /// one of an interface, so that which of them it has is not known (see <see cref="IsInConflict(NamedTypeSymbol, ValueSymbol)"/>).
    /// </summary>
    public void AddConflict(DeclaredTypeSymbol type, ValueSymbol member)
    {
        if (!_conflicting.TryGetValue(type, out var conflicting))
            _conflicting.Add(type, conflicting = []);
        conflicting.Add(member);
        AddUndecided(type, member.Name);
    }

    /// <summary>
    /// Adds that <paramref name="type"/> has been reported for <paramref name="unnamed"/>, a member of a .NET interface that no program can
    /// name, because several interfaces give it a body (see <see cref="IsInConflict(DeclaredTypeSymbol, AbstractMember)"/>). It is not added
    /// to the undecided ones, because what cannot be named is not used on <c>super</c> either.
    /// </summary>
    public void AddConflict(DeclaredTypeSymbol type, AbstractMember unnamed) => _conflictingUnnamed.Add((type, unnamed.DeclaringType, unnamed.Name));

    /// <summary>
    /// Gets whether <paramref name="member"/> is one of an interface, and <paramref name="type"/> or one that it inherits from has been
    /// reported for inheriting several with its name and parameters: no member can implement them all, or the type must override them.
    /// </summary>
    public bool IsInConflict(NamedTypeSymbol type, ValueSymbol member)
        => _conflicting.Count > 0
            && type is DeclaredTypeSymbol declared
            && member.ContainingType is { IsInterface: true }
            && types.SelfAndSupertypesOf(declared).Any(inherited
                => _conflicting.GetValueOrDefault(inherited)?.Exists(other => other.Name == member.Name && MemberSignatures.AreSameMember(other, member)) is true);

    /// <summary>
    /// Gets whether <paramref name="type"/> or one that it inherits from has been reported for <paramref name="unnamed"/>, a
    /// member of a .NET interface that no program can name, because several interfaces give it a body.
    /// </summary>
    public bool IsInConflict(DeclaredTypeSymbol type, AbstractMember unnamed)
        => types.SelfAndSupertypesOf(type).Any(inherited => _conflictingUnnamed.Contains((inherited, unnamed.DeclaringType, unnamed.Name)));

    /// <summary>
    /// Gets whether <paramref name="type"/> itself has a member <paramref name="name"/> that has been reported (see <see cref="Add"/>).
    /// A use of the name may mean that one, whatever other members have it.
    /// </summary>
    public bool HasFailed(DeclaredTypeSymbol type, string name) => _failed.Contains((type, name));

    /// <summary>
    /// Gets whether <paramref name="type"/> or one of its supertypes has a failed member <paramref name="name"/> (see
    /// <see cref="HasFailed"/>), so that what a use of the name on the type means is not known.
    /// </summary>
    public bool MayMeanFailed(DeclaredTypeSymbol type, string name)
        => _failed.Count > 0 && types.SelfAndSupertypesOf(type).Any(declaring => HasFailed(declaring, name));

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of a value or before a dot, may have a failed member <paramref name="name"/>.
    /// On <c>super</c>, one of the code's own type counts too.
    /// </summary>
    public bool MayMeanFailed(NamedType type, string name)
        => type.InheritingType is DeclaredTypeSymbol inheriting && MayMeanFailed(inheriting, name);

    /// <summary>
    /// Gets whether the member <paramref name="name"/>, used on <paramref name="type"/>, may be a failed one, or on <c>super</c> one that a
    /// type above leaves out or must choose, so that nothing is reported about the use. What is undecided on <c>super</c> is complete only
    /// once every type is checked, so a use there is also to be added with <see cref="AddUseOnSuper"/>.
    /// </summary>
    public bool MayMeanFailedOrUndecided(NamedType type, string name)
        => MayMeanFailed(type, name) || type.IsSuper && IsUndecidedOnSuper(type, name);

    /// <summary>
    /// Adds a use of the member <paramref name="name"/> on <paramref name="type"/> to those that <see cref="DecideUsesOnSuper"/> decides, if it
    /// is one on <c>super</c> that comes before every type is checked.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="span">The name in the program, or the whole call, whose arguments are compared with the parameters.</param>
    public void AddUseOnSuper(NamedType type, string name, TextSpan span)
    {
        if (type.IsSuper)
            _earlyUsesOnSuper?.Add((type, name, span));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of <c>super</c>, or one of its supertypes has been reported for the member
    /// <paramref name="name"/> because it leaves it out or must choose one. The type that the code is in does not count.
    /// </summary>
    private bool IsUndecidedOnSuper(NamedType type, string name)
    {
        if (_undecided.Count == 0)
            return false;

        var above = type.PlainSuperOf is { } user ? types.SelfAndSupertypesOf(user).Skip(1)
            : type.Type is DeclaredTypeSymbol listed ? types.SelfAndSupertypesOf(listed)
            : [];
        return above.Any(inherited => _undecided.Contains((inherited, name)));
    }

    /// <summary>
    /// Gets where the uses on <c>super</c> are that came before every type was checked and that turn out to be undecided (see
    /// <see cref="IsUndecidedOnSuper"/>), so that nothing should have been reported about them. From now on, all undecided members are known.
    /// </summary>
    public IReadOnlyList<TextSpan> DecideUsesOnSuper()
    {
        TextSpan[] undecided = [.. (_earlyUsesOnSuper ?? []).Where(use => IsUndecidedOnSuper(use.Type, use.Name)).Select(static use => use.Span)];
        _earlyUsesOnSuper = null;
        return undecided;
    }

    /// <summary>
    /// Gets whether nothing is reported about how the members <paramref name="name"/> of <paramref name="type"/> go with each
    /// other and with what the type inherits: one of them has failed, there or in a supertype, or the header of the type or of a
    /// supertype has an error, so that the type may inherit anything.
    /// </summary>
    public bool IsUnchecked(DeclaredTypeSymbol type, string name) => type.HasUnknownSupertypes || MayMeanFailed(type, name);

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit a member <paramref name="name"/> that is not known,
    /// from a type that is an error, or one that is an error itself. A struct does not
    /// inherit static ones unless it <see cref="ProgramTypes.ListsClass"/>, but an interface may have those of a .NET one.
    /// </summary>
    public bool MayInherit(DeclaredTypeSymbol type, string name, bool isStatic)
        => type.HasUnknownSupertypes && (!isStatic || type is not StructSymbol || types.ListsClass(type))
            || types.MayMeanTypeInInterface(type, name)
            || _failed.Count > 0 && types.SelfAndSupertypesOf(type).Any(inherited => inherited != type && HasFailed(inherited, name));

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit a member <paramref name="name"/> that is not known, and that no type which
    /// <paramref name="hides"/> it has from there. A class does not inherit the static members of an interface, so only a base class
    /// that is not known may have one for it.
    /// </summary>
    public bool MayInherit(DeclaredTypeSymbol type, string name, bool isStatic, Func<DeclaredTypeSymbol, bool> hides)
        => MayInherit(type, name, isStatic: false)
            && MayInheritFrom(type, hides, source => source is ClassSymbol @class
                ? @class.HasUnknownBaseClass || !isStatic && source.ListsUnknownTypes || source != type && HasFailed(source, name)
                : (!isStatic || type is InterfaceSymbol) && (source.ListsUnknownTypes || source != type && HasFailed(source, name)));

    /// <summary>
    /// Gets whether the simple name <paramref name="name"/> at <paramref name="context"/> may mean a
    /// member that the type around it inherits and that is not known, or a type (see
    /// <see cref="ProgramTypes.MayInheritUnknownType(string, Scope)"/>). Where there is no <c>self</c> yet, the name can mean only a static one.
    /// </summary>
    public bool MayInherit(string name, BindingContext context)
        => context.EnclosingType is { } type && MayInherit(type, name, isStatic: context.RunsBeforeObject)
            || types.MayInheritUnknownType(name, context.Scope);

    /// <summary>
    /// Gets whether one of the types that <paramref name="type"/> is nested in has or inherits a failed member <paramref name="name"/>.
    /// </summary>
    public bool HasFailedAround(DeclaredTypeSymbol? type, string name)
    {
        for (var outer = type?.DeclaringType; outer is not null; outer = outer.DeclaringType)
        {
            if (MayMeanFailed(outer, name))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether a call of <paramref name="name"/> on <paramref name="type"/>, or on a value of it, may mean a method that
    /// <paramref name="type"/> inherits and that is not known, whatever else has the name.
    /// </summary>
    public bool MayCall(DeclaredTypeSymbol type, string name, bool isStatic)
        => MayInherit(type, name, isStatic, hiding => HidesInheritedMethods(hiding, name));

    /// <summary>
    /// Gets whether a call of <paramref name="name"/> on <paramref name="type"/>, that of a value or before a dot, may mean a method that is
    /// inherited and not known.
    /// </summary>
    public bool MayCall(NamedType type, string name, bool isStatic)
        => type.InheritingType is DeclaredTypeSymbol inheriting && MayCall(inheriting, name, isStatic);

    /// <summary>
    /// Gets whether the simple name <paramref name="name"/> at <paramref name="context"/> may mean something that is not known instead of what
    /// is known to have the name: a member that the type around it inherits, which hides what is further out and, if it is a method, may
    /// also fit a call better than one that the type declares, or a type that a class or interface around it inherits.
    /// </summary>
    public bool MayHide(string name, BindingContext context)
    {
        if (context.EnclosingType is { } type && MayCall(type, name, isStatic: context.RunsBeforeObject))
            return true;

        // The names of nested types take long to look up, and nearly every program knows all its base classes.
        if (!context.Scope.TypesWithNestedAround.Any(around => types.HierarchyOf(NamedType.Of(around, core)).Any(static declaring => ExtendsUnknownClass(declaring.Type))))
            return false;

        foreach (var around in context.Scope.TypesWithNestedAround)
        {
            // A nested type that is known hides those of the name further out.
            if (types.HierarchyOf(NamedType.Of(around, core)).Any(declaring => types.FindOwnNestedType(declaring, name, context.Scope) is not null))
                return false;
            if (MayInheritFrom(around, hiding => HidesInheritedMethods(hiding, name), ExtendsUnknownClass))
                return true;
        }

        return false;

        static bool ExtendsUnknownClass(TypeSymbol type) => type is ClassSymbol { HasUnknownBaseClass: true };
    }

    /// <summary>
    /// Gets whether a call on <paramref name="type"/>, or on a value of it, may mean a method that is not known instead of
    /// <paramref name="chosen"/>, because an unknown supertype may have one that fits better or returns a closer type. A constructor is not
    /// inherited, and a method that the type does not have was found further out if the call is one of a name alone, so these are known. On
    /// <c>super</c>, what the code's own type lists beside the base class counts only if that does not have the method.
    /// </summary>
    public bool MayCallInsteadOf(FunctionSymbol chosen, NamedType type)
    {
        if (!chosen.IsMethod)
            return false;

        var declaring = NamedType.Of(chosen.ContainingType!, core).Type;
        var calledOn = type.PlainSuperOf is { } user && !core.IsSubtype(type.Type, declaring) ? user : type.Type as DeclaredTypeSymbol;
        return calledOn is not null
            && (type.Receiver is not null || core.IsSubtype(calledOn, declaring))
            && MayInherit(calledOn, chosen.Name, chosen.IsStatic, hiding => hiding == declaring);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit a member from it or a supertype of the program that
    /// <paramref name="mayGive"/> accepts, because no type that also has it from there <paramref name="hides"/> it.
    /// </summary>
    private bool MayInheritFrom(DeclaredTypeSymbol type, Func<DeclaredTypeSymbol, bool> hides, Func<DeclaredTypeSymbol, bool> mayGive)
    {
        DeclaredTypeSymbol[] hierarchy = [.. types.SelfAndSupertypesOf(type)];
        return hierarchy.Any(source => mayGive(source) && !hierarchy.Any(hiding => hides(hiding) && types.SelfAndSupertypesOf(hiding).Contains(source)));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> itself declares a property or a nested type <paramref name="name"/>, with which it
    /// would be an error if it inherited a method of the name. An <c>override</c> hides none in an interface, nor in a
    /// class where it overrides a property of a base class, or may override one of a base class that is not known.
    /// </summary>
    private bool HidesInheritedMethods(DeclaredTypeSymbol type, string name)
    {
        if (HasFailed(type, name))
            return false;
        if (type.FindProperty(name) is not { } property)
            return types.BodyOf(type).LookupLocalType(name) is DeclaredTypeSymbol;

        return !property.IsOverride
            || type is not InterfaceSymbol
                && property.Overridden is null
                && !types.SelfAndSupertypesOf(type).Any(static inherited => inherited is ClassSymbol { HasUnknownBaseClass: true });
    }
}
