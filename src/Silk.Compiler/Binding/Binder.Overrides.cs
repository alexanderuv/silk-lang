using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The methods that those of a class or struct override, the types of the overriding methods and properties, and the abstract
/// members that a class or struct leaves out (rules 4.8 to 4.9.6 and 4.24). The other rules for properties are in
/// <c>Binder.PropertyOverrides.cs</c>.
/// </summary>
internal sealed partial class Binder
{
    // Why a member or class of Silk, also one of a library, cannot be overridden or extended.
    private const string NotOpen = "it is not 'open'";
    private const string MarkedFinal = "it is marked 'final'";

    // The methods of each class and struct in source order, with whether their names are free. What they override is
    // known only once every base class and interface has its methods.
    private readonly Dictionary<DeclaredTypeSymbol, List<(MethodSymbol Method, bool IsNameFree)>> _methodsToAdd = [];
    // The methods and properties whose types are inferred, each with the member it overrides.
    private readonly Dictionary<ValueSymbol, ValueSymbol> _overrides = [];
    // The overrides of a member whose own type is inferred, and those further down that override them, base
    // classes first. The types are compared as soon as all of them are known, at the latest once every body is bound,
    // because the body or initializer of either member may use the other.
    private readonly OrderedDictionary<ValueSymbol, ValueSymbol> _overridesOfInferred = [];
    // Those of them that have been compared.
    private readonly HashSet<ValueSymbol> _checkedOverridesOfInferred = [];
    // The methods and properties that have been reported for their names or for what they override or hide, and the overrides
    // that only such a one could be compared with. Their names have failed too (see DeclareFailedMember), so
    // nothing below them is compared with them.
    private readonly HashSet<ValueSymbol> _failedOverrides = [];
    // The members marked 'override' that override nothing, with the errors that say so. These are reported only once it is known
    // which of the members their class could use to implement what it leaves out. The error for that then replaces them.
    private readonly OrderedDictionary<ValueSymbol, DiagnosticBag> _overridesOfNothing = [];

    /// <summary>
    /// Finds what the properties and methods of every class and struct override, and adds the methods to their types, once
    /// the members of all types are declared. A base class comes before its subclasses, because an override can have its
    /// visibility from there (rule 4.9.2), and because nothing is compared with a member that has been reported there.
    /// </summary>
    private void BindOverrides()
    {
        HashSet<DeclaredTypeSymbol> bound = [];
        foreach (var type in _typesInOrder.Where(static type => type is not InterfaceSymbol))
        {
            Stack<DeclaredTypeSymbol> pending = [];
            for (var current = type; current is not null && bound.Add(current); current = BaseClassOf(current))
                pending.Push(current);

            foreach (var current in pending)
            {
                BindExplicitMembers(current);
                CheckInheritedInterfaceMembers(current);

                // Another overload is still checked, so the names fail only at the end.
                HashSet<string> failed = [];
                foreach (var property in current.Properties)
                    Check(property, () => BindPropertyOverride(property, current));
                foreach (var (method, isNameFree) in _methodsToAdd.GetValueOrDefault(current, []))
                    Check(method, () => current is ClassSymbol @class ? BindOverride(method, isNameFree, @class) : BindOverrideInStruct(method, isNameFree, current));

                CheckHidingMembers(current, failed);
                foreach (var name in failed)
                    DeclareFailedMember(current, name);
                DeclareMethodsOfAny(current);

                void Check(ValueSymbol member, Func<bool> check)
                {
                    if (!CheckAgainstInherited(current, member, check))
                        failed.Add(member.Name);
                }
            }
        }
    }

    /// <summary>
    /// Finds what <paramref name="method"/> overrides, and adds it to <paramref name="type"/>, its class.
    /// </summary>
    /// <returns>Whether nothing is reported about that. An inferred type is checked when it is inferred.</returns>
    private bool BindOverride(MethodSymbol method, bool isNameFree, ClassSymbol type)
    {
        var (closest, compared) = FindOverridden(method, type);

        // One that inherits another visibility from its base class implements nothing (rule 4.9.2).
        ImmutableArray<ValueSymbol> toImplement = compared is null or { Visibility: Visibility.Public } ? FindMembersToImplement(method, type, closest) : [];
        Implement(method, type, toImplement.Where(static other => DeclarationObstacleOf(other) is null), compared);

        var isValid = isNameFree
            && !ReportUndeclarableDefault(method, InterfaceMembersLike(method, type).Concat(toImplement), DeclarationOf(method).Name.Span, type)
            && CheckOverride(method, type, closest, compared);
        if (!isValid)
            _failedOverrides.Add(method);
        CheckDefaultValues(method);

        // One whose name is taken still links the methods below it to the first one.
        if (!isNameFree && closest is not null && compared is not null && CanBeOverriddenNow(compared))
            method.Override(closest);
        if (method.IsOverride)
            CheckShownTypes(method, DeclarationOf(method));

        // Whether a call means this method or the one that every class has is not known.
        if (!HidesMethodOfAny(method) && !HasSignatureOfAny(method) || isValid && !IsUnchecked(type, method.Name))
            type.AddMethod(method, replaced: null);
        return isValid;
    }

    /// <summary>
    /// Finds what <paramref name="method"/> implements or replaces, and adds it to <paramref name="type"/>, its struct.
    /// </summary>
    /// <returns><inheritdoc cref="BindOverride" path="/returns"/></returns>
    private bool BindOverrideInStruct(MethodSymbol method, bool isNameFree, DeclaredTypeSymbol type)
    {
        var toImplement = FindMembersToImplement(method, type);
        Implement(method, type, toImplement.Where(static other => DeclarationObstacleOf(other) is null), compared: null);
        var replaced = type.CommonMethods.FirstOrDefault(common => common.Name == method.Name && HaveSameSignature(common, method));
        var isValid = isNameFree
            && !ReportUndeclarableDefault(method, InterfaceMembersLike(method, type).Concat(toImplement), DeclarationOf(method).Name.Span, type)
            && CheckOverrideInStruct(method, DeclarationOf(method), replaced);
        if (!isValid)
            _failedOverrides.Add(method);
        CheckDefaultValues(method);

        // Whether a call means this method or the one that every type of the kind has is not known.
        if (!HidesMethodOfAny(method) && replaced is null || isValid && !IsUnchecked(type, method.Name))
            type.AddMethod(method, replaced);
        return isValid;
    }

    /// <summary>
    /// Gets the methods <paramref name="name"/> that the compiler generates for <paramref name="type"/>. Only a struct has
    /// any.
    /// </summary>
    private static IEnumerable<MethodSymbol> GeneratedMethodsOf(DeclaredTypeSymbol type, string name)
        => type.CommonMethods.OfType<MethodSymbol>().Where(method => method.Name == name);

    /// <summary>
    /// Checks that <paramref name="method"/>, one of the class <paramref name="type"/>, is marked <c>override</c>
    /// exactly when a base class or an interface has a method that it overrides or implements, and that it can and fits, or
    /// reports why not.
    /// </summary>
    /// <param name="method">The method, which has what it implements already.</param>
    /// <param name="type">Its class.</param>
    /// <param name="closest">The closest method of a base class that it overrides, if there is one.</param>
    /// <param name="overridden">The one that it is compared with (see <see cref="FindOverridden"/>), if there is one.</param>
    /// <returns>
    /// Whether nothing is reported, and an <c>override</c> could be compared with what it overrides or implements. An
    /// inferred return type is checked when it is inferred.
    /// </returns>
    private bool CheckOverride(MethodSymbol method, ClassSymbol type, FunctionSymbol? closest, FunctionSymbol? overridden)
    {
        var declaration = DeclarationOf(method);
        var span = declaration.Name.Span;
        if (!method.IsOverride)
        {
            if (HidesMethodOfAny(method))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, method.Name, "method", TypeSymbol.Any.Name);
                return false;
            }

            if (overridden is null && method.Implemented is [var implemented, ..])
            {
                ReportMissingOverride(method, implemented, type);
                if (closest is not null)
                    method.Override(closest);
                return false;
            }

            if (overridden is null || FindReasonNotToOverride(overridden) is not null)
                overridden = closest;
            if (overridden is null || FindReasonNotToOverride(overridden) is not null)
                return !ReportHidingMember(type, method, span);

            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingOverride, span, NotesAt(overridden, type), method.Name, OwnerNameOf(overridden, type));
            if (closest is not null && CanOverrideNow(overridden))
                method.Override(closest);
            return false;
        }

        if (overridden is null && !method.Implemented.IsEmpty)
        {
            if (closest is not null)
                method.Override(closest);
            // What the closest one hides has been reported there.
            return CheckImplementation(method, declaration, type, mayHideMember: closest is null);
        }

        if (method.Parameters.Any(static parameter => parameter.Type == TypeSymbol.Error)
            || closest is null or MetadataMethod && MayInheritUnknownMember(type, method.Name, isStatic: false) && !HasSignatureOfOverridableMethodOfAny(method))
        {
            return true;
        }

        if (closest is null)
        {
            ReportOverrideOfNothing(method, span);
            return false;
        }

        // The error at the closest one also explains why there is nothing that this one can override.
        if (overridden is null || overridden != closest && !CanBeOverriddenNow(overridden))
        {
            method.Override(closest);
            return false;
        }

        if (overridden is not MethodSymbol { MayBeAbstract: true } && FindReasonNotToOverride(overridden) is { } reason)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotOverride, span, NotesAt(overridden, type), OwnerNameOf(overridden, type), method.Name, reason);
            return false;
        }

        // The defaults are those of the overridden method, whatever the static type of the receiver is.
        var hasDefaults = ReportDefaultValues(declaration, overridden, type);

        if (!CanOverrideNow(overridden))
        {
            if (!hasDefaults)
                ReportUnsupported(span, "Overriding 'Equals'");
            return false;
        }

        // A call finds the override through each method between it and the first one (see 'MethodsOf').
        method.Override(closest);
        var hasRightVisibility = !method.IsVisibilityKnown || CheckOverrideVisibility(declaration.Modifiers, overridden, overridden.Visibility, type);
        return CheckOverrideTypeOnceKnown(method, overridden)
            && CheckTypeAgainst(method.Implemented, method)
            && hasRightVisibility
            && !hasDefaults;
    }

    /// <summary>
    /// Checks <paramref name="method"/>, an <c>override</c> of the class or struct <paramref name="type"/> that only
    /// implements interface methods, or reports what is wrong with it.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="declaration">Its declaration.</param>
    /// <param name="type">Its type.</param>
    /// <param name="mayHideMember">Whether it is reported if it would hide another inherited member.</param>
    /// <returns>Whether nothing is reported. An inferred type is checked when it is inferred.</returns>
    private bool CheckImplementation(MethodSymbol method, FunctionDeclaration declaration, DeclaredTypeSymbol type, bool mayHideMember)
    {
        var hidesMember = mayHideMember && ReportHidingMember(type, method, declaration.Name.Span);
        return CheckImplementation(method, declaration.Modifiers, type) & !ReportDefaultValues(declaration, method.Implemented[0], type) && !hidesMember;
    }

    /// <summary>
    /// Reports the default values that <paramref name="declaration"/>, an override in <paramref name="type"/>, declares
    /// instead of leaving them to <paramref name="overridden"/>, what it overrides or implements (rule 4.9.3).
    /// </summary>
    /// <returns>Whether it declares any.</returns>
    private bool ReportDefaultValues(FunctionDeclaration declaration, ValueSymbol overridden, DeclaredTypeSymbol type)
    {
        var hasDefaults = false;
        foreach (var parameter in declaration.Parameters)
        {
            if (parameter.DefaultValue is not { } value)
                continue;

            hasDefaults = true;
            _diagnostics.Report(DiagnosticDescriptors.Binder.DefaultValueInOverride, value.Span, NotesAt(overridden, type), parameter.Name.Value as string ?? "");
        }

        return hasDefaults;
    }

    /// <summary>
    /// Finds the member that a declaration overrides among <paramref name="inherited"/>, the methods or properties that it
    /// may override, from the closest base class out.
    /// </summary>
    /// <returns>
    /// The closest one, and the closest one that has not failed (see <see cref="_failedOverrides"/>), which the declaration
    /// is compared with. Each is <see langword="null"/> if there is none.
    /// </returns>
    private (T? Closest, T? Compared) FindOverridden<T>(IEnumerable<T> inherited)
        where T : ValueSymbol
    {
        T? closest = null;
        foreach (var member in inherited)
        {
            closest ??= member;
            if (!_failedOverrides.Contains(member))
                return (closest, member);
        }

        return (closest, null);
    }

    private (FunctionSymbol? Closest, FunctionSymbol? Compared) FindOverridden(MethodSymbol method, ClassSymbol type)
        => FindOverridden(InheritedMethodsOf(type, method.Name).Where(inherited => HasParametersOf(inherited, method, type)));

    /// <summary>
    /// Gets whether <paramref name="inherited"/>, a method that <paramref name="type"/> inherits, has the parameter types
    /// of <paramref name="method"/>, one of that type. Those of a .NET method are compared as the runtime does, since Silk
    /// has no type for some of them, such as one of a generic base class or a <c>Nullable</c>.
    /// </summary>
    private bool HasParametersOf(FunctionSymbol inherited, FunctionSymbol method, NamedTypeSymbol type)
        => HaveSameParameters(inherited, method, type as MetadataTypeSymbol ?? (type as ClassSymbol)?.DotNetBaseClass);

    /// <summary>
    /// Gets whether <paramref name="first"/> and <paramref name="second"/>, two methods of the same name, have the same
    /// parameter types, as <see cref="HasParametersOf"/> compares them.
    /// </summary>
    /// <param name="first">A method.</param>
    /// <param name="second">Another one.</param>
    /// <param name="extended">
    /// The .NET class whose type arguments for its base classes are those of the methods that are theirs, if there is one.
    /// </param>
    private bool HaveSameParameters(FunctionSymbol first, FunctionSymbol second, MetadataTypeSymbol? extended = null)
    {
        if (first is not MetadataFunction && second is not MetadataFunction)
            return HaveSameSignature(first, second);
        if (first.Parameters.Count != second.Parameters.Count || IsGeneric(first) || IsGeneric(second))
            return false;

        // The runtime does not tell methods apart by 'vararg' or 'params', so a virtual method would take the place of the other.
        if ((first is not MetadataFunction || second is not MetadataFunction)
            && !first.Parameters.Zip(second.Parameters).All(static pair => pair.First.ReferenceKind == pair.Second.ReferenceKind))
        {
            return false;
        }

        return IdentitiesOf(first).Zip(IdentitiesOf(second)).All(static pair => pair.First is not null && pair.First == pair.Second);

        IEnumerable<string?> IdentitiesOf(FunctionSymbol method)
            => method is MetadataFunction dotNet
                ? dotNet.IdentifyParameters(extended?.LookupLevels.TypeArgumentsOf(dotNet.DeclaringType) ?? [])
                : method.Parameters.Select(IdentityOf);

        string? IdentityOf(ParameterSymbol parameter)
            => this.IdentityOf(parameter.Type) is { } type
                ? $"{type}{(parameter.IsVararg ? "[]" : "")}{(parameter.ReferenceKind == ReferenceKind.Ref ? "&" : "")}"
                : null;
    }

    /// <summary>
    /// Gets <paramref name="type"/> as <see cref="TypeIdentityProvider"/> writes it, or <see langword="null"/> if the program
    /// declares it, since it is not the type of a .NET member then.
    /// </summary>
    private string? IdentityOf(TypeSymbol type) => type switch
    {
        ArrayTypeSymbol array => IdentityOf(array.ElementType) is { } element ? $"{element}[]" : null,
        PrimitiveTypeSymbol or MetadataTypeSymbol when NamedTypeOf(type).Definition is { } definition => TypeIdentityProvider.IdentityOf(definition),
        _ => null,
    };

    /// <summary>
    /// Gets the methods <paramref name="name"/> that <paramref name="type"/> inherits, from the closest base class out,
    /// without those that it cannot use (see <see cref="IsInherited(MethodSymbol, DeclaredTypeSymbol)"/>). The .NET ones that a subclass in another
    /// assembly cannot use are not among them either.
    /// </summary>
    private IEnumerable<FunctionSymbol> InheritedMethodsOf(DeclaredTypeSymbol type, string name)
    {
        var bases = HierarchyOf(NamedTypeOf(type)).Skip(1);
        // A .NET class is there with those that it extends itself.
        if (type is not ClassSymbol { DotNetBaseClass: not null })
            bases = bases.Append(NamedTypeOf(TypeSymbol.Any));

        return bases.SelectMany(declaring => declaring.Type is DeclaredTypeSymbol declared
            ? declared.Methods.Where(method => method.Name == name && IsInherited(method, type))
            : declaring.Levels
                .SelectMany(static level => level)
                .SelectMany(static owner => owner.Methods.Concat(owner.ProtectedMethods))
                .Where(method => IsNamed(method, name) && IsInheritedIfLeftOut(declaring, method))
                .AsEnumerable<FunctionSymbol>());
    }

    /// <summary>
    /// Gets why no class can override <paramref name="inherited"/> (rules 4.8, 4.9.6 and 10.5.4), or <see langword="null"/>
    /// if one can.
    /// </summary>
    private static string? FindReasonNotToOverride(FunctionSymbol inherited) => inherited switch
    {
        MethodSymbol { CanBeOverridden: true } => null,
        MethodSymbol { IsFinal: true } => MarkedFinal,
        MethodSymbol => NotOpen,
        MetadataMethod { Name: "Finalize", Parameters: [], IsVirtual: true } => "Silk does not support finalizers",
        // A null other object is not the reason that 'Equals' of 'Any' cannot be overridden yet (see 'CanOverrideNow').
        MetadataMethod { Name: "Equals", IsVirtual: true, IsFinal: false, Parameters: [{ Type: var only }] } when only == TypeSymbol.Any => null,
        MetadataMethod { IsVirtual: true, IsFinal: false } method => method.DeclarationObstacle,
        // A Silk compiler marks only overrides as final in a class that can be extended, and .NET knows one that only implements
        // a member of an interface as no override.
        MetadataMethod { IsFinal: true } method when method.IsOverride || method.DeclaringType.Assembly.IsSilk => MarkedFinal,
        MetadataMethod { DeclaringType.Assembly.IsSilk: true } => NotOpen,
        _ => UndeclarableMember.NotVirtual,
    };

    /// <summary>
    /// Gets whether overriding <paramref name="inherited"/>, which rule 4.8 allows, is supported already: any method but
    /// <c>Equals</c> of <c>Any</c>, also where a .NET base class overrides that.
    /// </summary>
    private bool CanOverrideNow(FunctionSymbol inherited) => inherited is not MetadataMethod { Name: "Equals" } || !HasSignatureOfAny(inherited);

    /// <summary>
    /// Gets whether an override of <paramref name="inherited"/> can be compared with it: it can be overridden, or may be
    /// meant to be, and that is supported.
    /// </summary>
    private bool CanBeOverriddenNow(FunctionSymbol inherited)
        => inherited is MethodSymbol { MayBeAbstract: true } || FindReasonNotToOverride(inherited) is null && CanOverrideNow(inherited);

    /// <summary>
    /// Gets whether <c>Any</c> has a public method with the name and parameters of <paramref name="method"/>.
    /// </summary>
    private bool HasSignatureOfAny(FunctionSymbol method)
        => _core.MethodsOfAny.Any(ofAny => ofAny.Name == method.Name && HaveSameSignature(ofAny, method));

    private bool HasSignatureOfOverridableMethodOfAny(FunctionSymbol method)
        => _core.MethodsOfAny.Any(ofAny => ofAny.IsVirtual && ofAny.Name == method.Name && HaveSameSignature(ofAny, method));

    /// <summary>
    /// Reports that <paramref name="method"/>, an <c>override</c> named at <paramref name="span"/>, overrides nothing,
    /// because its type inherits no method with its name and parameters: only one with other parameters, only
    /// another kind of member, only one that it cannot use, or nothing of the name at all.
    /// </summary>
    private void ReportOverrideOfNothing(MethodSymbol method, TextSpan span)
    {
        // It may be meant to be only 'open', which has been reported.
        if (method.IsOpen)
            return;

        var type = method.DeclaringType;
        ImmutableArray<FunctionSymbol> inherited = [.. InheritedMethodsOf(type, method.Name), .. InterfaceMembersOf(type, method.Name).OfType<FunctionSymbol>()];

        // One with a parameter type that has been reported may be the one that this is meant to override.
        if (inherited.Any(static other => other is MethodSymbol && other.Parameters.Any(static parameter => parameter.Type == TypeSymbol.Error)))
            return;

        // So may a 'private' one that is 'open' or 'abstract', which has been reported.
        if (HierarchyOf(NamedTypeOf(type)).Skip(1)
            .Select(static declaring => declaring.Type)
            .OfType<ClassSymbol>()
            .SelectMany(static declaring => declaring.Methods)
            .Any(hidden => hidden.Name == method.Name && hidden.Visibility == Visibility.Private && (hidden.IsOpen || hidden.IsAbstract)))
        {
            return;
        }

        // It cannot be declared like a .NET one with a 'ref' parameter, a type parameter or the like.
        var alike = inherited.Where(other => other.Parameters.Count == method.Parameters.Count).ToLookup(static other => DeclarationObstacleOf(other) is null);
        if (!alike[true].Any()
            && alike[false].FirstOrDefault(static other => other is MetadataMethod { IsVirtual: true, IsFinal: false, IsStatic: false }) is { } undeclarable)
        {
            HeldErrorsOf(method).Report(DiagnosticDescriptors.Binder.CannotOverride, span, OwnerNameOf(undeclarable, type), method.Name, DeclarationObstacleOf(undeclarable)!);
            return;
        }

        var overridable = inherited.Where(static other => FindReasonNotToOverride(other) is null);
        if ((overridable.FirstOrDefault(HasSilkSignature) ?? overridable.FirstOrDefault() ?? inherited.FirstOrDefault()) is { } closest)
        {
            var signature = SignatureInItsType(method);
            var owner = OwnerNameOf(closest, type);
            if (HasSilkSignature(closest))
                HeldErrorsOf(method).Report(DiagnosticDescriptors.Binder.OverridesNoSignature, span, NotesAt(closest, type), signature, owner, SignatureInItsType(closest));
            else
                HeldErrorsOf(method).Report(DiagnosticDescriptors.Binder.OverridesOtherParameters, span, signature, owner, method.Name);
        }
        else
        {
            ReportNothingToOverride(method, type, span);
        }

        static bool HasSilkSignature(FunctionSymbol inherited) => inherited is not MetadataMethod { HasParameterWithoutSilkType: true };
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, an <c>override</c> of <paramref name="type"/> named at
    /// <paramref name="span"/>, overrides nothing, because the type inherits only another kind of member of the name,
    /// only one that it cannot use, or none at all.
    /// </summary>
    private void ReportNothingToOverride(ValueSymbol member, DeclaredTypeSymbol type, TextSpan span)
    {
        // A .NET event cannot be overridden yet, by any kind of member (rule 10.5.4).
        if (FindMemberHiddenBy(type, member) is { Kind: EventKindName, Declaring: var declaring })
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotOverride, span, TypeNames.Of(type, declaring).Second, member.Name, UndeclarableMember.Event);
            DeclareFailedMember(type, member.Name);
            return;
        }

        if (ReportHidingMember(type, member, span))
            return;

        // No type inherits the static members of an interface, and an implementation of one would be static too.
        var name = member.Name;
        if (type.AllInterfaces.OfType<MetadataTypeSymbol>().FirstOrDefault(
            inherited => inherited.Methods.Any(method => method is { IsStatic: true, IsVirtual: true } && method.Name == name)) is { } @static)
        {
            HeldErrorsOf(member).Report(DiagnosticDescriptors.Binder.CannotOverride, span, TypeNames.Of(type, @static).Second, name, UndeclarableMember.StaticAbstract);
            return;
        }

        // The closest one with the same parameter types is the one that is meant, or else the closest of all.
        var site = new UseSite(_memberScopes[type], type);
        if (HierarchyOf(NamedTypeOf(type)).Skip(1).SelectMany(declaring => FindHiddenMembers(declaring, name, site)).Concat(FindHiddenInInterfaces(type, name, site))
            .MinBy(hidden => hidden.Member is FunctionSymbol method && member is FunctionSymbol overriding && HaveSameSignature(method, overriding) ? 0 : 1) is { } inaccessible)
        {
            var notes = NotesAt(inaccessible.DeclaredAt, TypeNames.Of(type, inaccessible.Declaring).Second, name);
            HeldErrorsOf(member).Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, notes, name, inaccessible.Visibility);
        }
        else if (InterfacesOfDotNetBase(type)
            .FirstOrDefault(inherited => inherited is MetadataTypeSymbol { IsPublicType: true }
                && PublicMembersOf(inherited).Any(other => other.Name == name && (!type.IsOrImplements(inherited) || IsKeptFromLibrary(type, other)))) is { } unlisted)
        {
            // Only a class that lists the interface itself implements its members (rule 4.10.3). It can list no hidden one.
            var (implementing, owner) = TypeNames.Of(type, unlisted);
            HeldErrorsOf(member).Report(DiagnosticDescriptors.Binder.InterfaceNotListed, span, implementing, owner, $"{owner}.{name}");
        }
        else if (!ReportOverrideOfExplicit(member, type, span))
        {
            HeldErrorsOf(member).Report(DiagnosticDescriptors.Binder.OverridesNoMember, span, name, type.Name);
        }
    }

    /// <summary>
    /// Gets the errors for <paramref name="member"/>, which is marked <c>override</c> and overrides nothing, to report later
    /// (see <see cref="_overridesOfNothing"/>).
    /// </summary>
    private DiagnosticBag HeldErrorsOf(ValueSymbol member)
    {
        if (!_overridesOfNothing.TryGetValue(member, out var errors))
            _overridesOfNothing.Add(member, errors = []);
        return errors;
    }

    /// <summary>
    /// Checks that a visibility that <paramref name="modifiers"/>, those of a method or property of
    /// <paramref name="type"/>, give it is <paramref name="expected"/>, that of <paramref name="overridden"/>, or reports
    /// that it is not (rule 4.9.2). Several modifiers, and <c>protected</c> in a struct, have been reported.
    /// </summary>
    private bool CheckOverrideVisibility(IReadOnlyList<Modifier> modifiers, ValueSymbol overridden, Visibility expected, DeclaredTypeSymbol type)
    {
        if (Visibility.FindModifier(modifiers, type) is not { } modifier || modifier.Kind.Visibility == expected)
            return true;

        _diagnostics.Report(
            DiagnosticDescriptors.Binder.OverrideVisibilityMismatch,
            modifier.Span,
            NotesAt(overridden, type),
            overridden.Name,
            expected.Keyword,
            OwnerNameOf(overridden, type));
        return false;
    }

    /// <summary>
    /// Checks the type of <paramref name="member"/> against that of <paramref name="overridden"/> as
    /// <see cref="CheckOverrideType"/> does, now if both are written, and otherwise as soon as both are known. Nothing is
    /// checked where the class inherits members that no type fits, which has been reported.
    /// </summary>
    /// <returns>Whether nothing is reported now.</returns>
    private bool CheckOverrideTypeOnceKnown(ValueSymbol member, ValueSymbol overridden)
    {
        // No type fits the member and those of the interfaces, so the one that is chosen cannot be right.
        if (DeclaringTypeOfMember(member) is { } type && ImplementedBy(member).Any(implemented => IsInConflict(type, implemented)))
            return true;

        var isInferred = IsTypeInferred(member);
        if (isInferred)
            _overrides.Add(member, overridden);
        if (!IsTypeInferred(overridden) && !_overridesOfInferred.ContainsKey(overridden))
            return isInferred || CheckOverrideType(member, TypeOf(member), overridden, _diagnostics);

        _overridesOfInferred.Add(member, overridden);
        return true;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, just inferred for <paramref name="member"/>, fits what the member
    /// overrides, or reports that it does not. It counts as fitting while the type of the overridden member is not known.
    /// </summary>
    private bool FitsOverridden(ValueSymbol member, TypeSymbol type)
        => (!_overrides.TryGetValue(member, out var overridden)
                || !TryCheckOverridesUpTo(overridden)
                || CheckOverrideType(member, type, overridden, _programDiagnostics))
            && (!_inferredImplementations.Contains(member) || FitsImplemented(member, type, _programDiagnostics));

    /// <summary>
    /// Gets the return type of a method, or the type of a property.
    /// </summary>
    private static TypeSymbol TypeOf(ValueSymbol member) => member switch
    {
        FunctionSymbol function => function.ReturnType,
        ValueMemberSymbol property => property.Type,
        _ => throw new UnreachableException($"'{member.Name}' is neither a method nor a property."),
    };

    /// <summary>
    /// Gets the type that declares <paramref name="member"/>, a method or a property.
    /// </summary>
    private static TypeSymbol OwnerOf(ValueSymbol member) => member switch
    {
        PropertySymbol { DeclaringType: { } type } => type,
        MetadataProperty property => property.DeclaringType.SilkType,
        FunctionSymbol method => DeclaringTypeOf(method).Single(),
        _ => throw new UnreachableException($"No type declares '{member.Name}'."),
    };

    private static bool IsTypeInferred(ValueSymbol member) => member is FunctionSymbol { IsReturnTypeInferred: true } or PropertySymbol { IsTypeInferred: true };

    private static bool IsTypeKnown(ValueSymbol member) => member is not (FunctionSymbol { IsReturnTypeKnown: false } or PropertySymbol { IsTypeKnown: false });

    private static ValueSymbol? OverriddenBy(ValueSymbol member) => member switch
    {
        FunctionSymbol function => function.Overridden,
        PropertySymbol property => property.Overridden,
        _ => null,
    };

    /// <summary>
    /// Checks that <paramref name="actual"/>, written in the declaration of <paramref name="member"/> or inferred
    /// from its body or initializer, is that of <paramref name="overridden"/> or a reference type that is a subtype of it
    /// (rule 4.9.1), or reports to <paramref name="diagnostics"/> that it is not. Where a property has a setter, only the
    /// same type fits. If <paramref name="overridden"/> has failed itself, the closest one that has not counts, if there is one.
    /// </summary>
    private bool CheckOverrideType(ValueSymbol member, TypeSymbol actual, ValueSymbol overridden, DiagnosticBag diagnostics)
    {
        if (DeclaringTypeOfMember(member) is { } declaring && IsUnchecked(declaring, NameOf(member)))
            return true;

        while (_failedOverrides.Contains(overridden))
        {
            if (OverriddenBy(overridden) is not { } next)
                return true;
            overridden = next;
        }

        var expected = TypeOf(overridden);
        var property = member as PropertySymbol;
        var isSetterKnown = property is not { IsSetterUnknown: true } && overridden is not PropertySymbol { IsSetterUnknown: true };
        var hasSetter = isSetterKnown && (property is { HasSetter: true } || HasSetter(overridden));
        if (actual == expected
            || actual == TypeSymbol.Error
            || expected == TypeSymbol.Error
            || !hasSetter && IsSubtypeForOverride(actual, expected))
        {
            return true;
        }

        // The annotation helps only where it makes the value of the body fit. The message is about a return type, so a
        // property gets the general one.
        var fitsWithAnnotation = member is FunctionSymbol { IsReturnTypeInferred: true } method
            && _boundFunctions.GetValueOrDefault(method) is { } inferred
            && ReturnedValueOf(inferred) is { } value
            && CanConvert(value, expected);

        _failedOverrides.Add(member);
        var (type, declaredAt, syntax) = member switch
        {
            FunctionSymbol function => (function.EnclosingType, function.DeclaredAt, function.Declaration?.ReturnType),
            _ => (property?.DeclaringType, property?.DeclaredAt, property?.TypeSyntax),
        };
        if (type is null || (syntax?.Span ?? declaredAt) is not { } span)
            throw new UnreachableException($"'{member.Name}' overrides nothing.");

        // Before that, the other checks of the type go on (see BindOverrides).
        if (_areAllDeclared)
            DeclareFailedMember(type, NameOf(member));
        var owner = NamedOwnerOf(overridden);
        var names = new TypeNames([actual, expected, owner]);
        var notes = NotesAt(DeclaredAtOf(overridden), names.Of(owner), overridden.Name);
        if (hasSetter)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.OverridePropertyTypeMismatch, span, notes, overridden.Name, names.Of(expected), names.Of(owner));
            return false;
        }

        diagnostics.Report(
            fitsWithAnnotation ? DiagnosticDescriptors.Binder.OverrideInferredReturnTypeMismatch : DiagnosticDescriptors.Binder.OverrideReturnTypeMismatch,
            span,
            notes,
            overridden.Name,
            names.Of(actual),
            names.Of(owner),
            names.Of(expected),
            // Only the first message shows the annotation to write.
            TokenSpelling.InCode(expected is NamedTypeSymbol named ? NameIn(named, BodyScopeOf(type)) : names.Of(expected)));
        return false;
    }

    /// <summary>
    /// Gets whether a member of type <paramref name="actual"/> can override one of the supertype <paramref name="expected"/>
    /// (rule 4.9.1): a value of it is already one of the other, without boxing.
    /// </summary>
    private bool IsSubtypeForOverride(TypeSymbol actual, TypeSymbol expected)
        => actual is { HasValue: true, IsValueType: false } && (_core.IsSubtype(actual, expected) || MayDeriveFrom(actual, expected));

    /// <summary>
    /// Infers the types of the overridden members before those of their overrides, so that an override that does
    /// not fit is reported before its type is used, unless the body or initializer of the one uses the other.
    /// </summary>
    private void InferOverriddenTypes()
    {
        foreach (var (member, overridden) in _overridesOfInferred)
            _ = (TypeOf(overridden), TypeOf(member));
    }

    /// <summary>
    /// Compares the types of the overrides that could not be compared before every body was bound.
    /// </summary>
    private void CheckOverridesOfInferred()
    {
        foreach (var member in _overridesOfInferred.Keys)
            TryCheckOverridesUpTo(member);
        CheckImplementationsOfInferred();
        CheckMembersBesideExplicit();
    }

    /// <summary>
    /// Compares the type of <paramref name="member"/> with that of the member it overrides, if that was put off
    /// until now, and before that the types of those in its base classes, so that it is known which of them fit.
    /// </summary>
    /// <returns>Whether every type that this needs is known.</returns>
    private bool TryCheckOverridesUpTo(ValueSymbol member)
    {
        Stack<(ValueSymbol Member, ValueSymbol Overridden)> pending = [];
        for (var current = member; ;)
        {
            if (!IsTypeKnown(current))
                return false;
            if (_checkedOverridesOfInferred.Contains(current) || !_overridesOfInferred.TryGetValue(current, out var overridden))
                break;

            pending.Push((current, overridden));
            current = overridden;
        }

        // Each is compared only once, so it is reported for good even from a trial.
        foreach (var (current, overridden) in pending)
        {
            _checkedOverridesOfInferred.Add(current);
            CheckOverrideType(current, TypeOf(current), overridden, _programDiagnostics);
        }

        return true;
    }

    /// <summary>
    /// Checks that <paramref name="type"/>, unless it is <c>abstract</c>, overrides every abstract member that it
    /// inherits from its base classes and interfaces, or reports those that it leaves out (rules 4.10 and 4.24). A base
    /// class that is not <c>abstract</c> itself has been checked, and so have the .NET members that Silk cannot declare
    /// (see <see cref="CheckRequiredDotNetMembers"/>). A member with an error in its own types is not mentioned.
    /// </summary>
    private void CheckAbstractMembers(DeclaredTypeSymbol type)
    {
        if (type is ClassSymbol { IsAbstract: true } or { HasUnknownSupertypes: true })
            return;

        var ofInterfaces = FindMissingInterfaceMembers(type);
        // Those that a member of the type would implement if the type listed an interface, with that member and the interface.
        Dictionary<ValueSymbol, (ValueSymbol Own, string Interface)> unlisted = [];
        foreach (var member in ofInterfaces)
        {
            if (FindImplementationIfListed(type, member) is { } own)
                unlisted.Add(member, (own, FindInterfaceToList(type, member, ofInterfaces)!));
        }

        HashSet<ValueSymbol> overridden = [.. MembersOverriddenBy(type)];
        List<DeclaredTypeSymbol> subclasses = [type];
        Stack<IEnumerable<ValueSymbol>> missing = [];
        var outermost = type as ClassSymbol;
        for (var current = BaseClassOf(type); current is { IsAbstract: true }; current = current.BaseType as ClassSymbol)
        {
            missing.Push([.. KnownAbstractMembersOf(current).Where(member => !IsOverridden(member) && !IsFailed(member))]);
            overridden.UnionWith(MembersOverriddenBy(current));
            subclasses.Add(current);
            outermost = current;
        }

        if (outermost?.BaseType is MetadataTypeSymbol dotNet)
        {
            // An override may be one of another override of a property, which has only one of the accessors.
            foreach (var property in overridden.OfType<MetadataProperty>().ToList())
            {
                for (var next = property.Overridden; next is not null; next = next.Overridden)
                    overridden.Add(next);
            }

            var ofDotNet = dotNet.AbstractMembers.Select(static member => member.Symbol).OfType<ValueSymbol>();
            // What overrides the member that a library's class adds for an interface also overrides the one that this replaces.
            missing.Push([.. ofDotNet.Where(member => !overridden.Contains(member) && !IsFailed(member) && LacksDotNetMember(type, member)
                && (IsLeftOut(member) || !overridden.Any(other => IsLeftOut(other) && IsLike(other, member))))]);
        }

        // One of an interface that the class cannot use is there only if no member with an error can be meant for it.
        ValueSymbol[] symbols =
        [
            .. missing.SelectMany(static level => level),
            .. FindMissingLikeLeftOut(type).Where(member => !IsFailed(member)),
            .. ReportNotPublic(type, [.. ofInterfaces.Where(member => unlisted.ContainsKey(member) || !IsFailed(member) || !type.IsOrImplements(member.ContainingType!) || !type.CanUse(member.ContainingType!))]),
        ];
        foreach (var together in symbols.ToLookup(member => unlisted.GetValueOrDefault(member).Interface))
            ReportNotImplemented(type, [.. together], together.Key, [.. unlisted.Where(other => together.Contains(other.Key)).Select(static other => other.Value.Own).Distinct()]);

        bool IsFailed(ValueSymbol member) => MayMeanFailedMember(type, member.Name) || subclasses.Exists(subclass => HasFailedOverride(subclass, member.Name));

        // An override below a property that failed is not linked to it, but a property of its name overrides it or is reported.
        bool IsOverridden(ValueSymbol member)
            => overridden.Contains(member)
                || member is PropertySymbol && _failedOverrides.Contains(member) && subclasses.Exists(subclass => subclass.FindProperty(member.Name) is not null);

        // Whether a member of the class was meant to override one of the name, or hides it, which has been reported.
        bool HasFailedOverride(DeclaredTypeSymbol declaring, string name)
            => HasFailedMember(declaring, name)
                || declaring.Methods.Any(method => method is { IsOverride: true, Overridden: null, Implemented.IsEmpty: true } && method.Name == name && !IsUnlisted(method))
                || declaring.Properties.Any(property => property is { IsOverride: true, Overridden: null, Implemented.IsEmpty: true } && property.Name == name && !IsUnlisted(property))
                || HasParameterMeantAsOverride(declaring, name);

        bool IsUnlisted(ValueSymbol own) => unlisted.Values.Any(other => other.Own == own);

        static IEnumerable<ValueSymbol> MembersOverriddenBy(DeclaredTypeSymbol declaring)
            => declaring.Methods.Concat<ValueSymbol>(declaring.Properties).Select(OverriddenBy).OfType<ValueSymbol>();
    }

    /// <summary>
    /// Gets whether the primary constructor of <paramref name="type"/> has a parameter <paramref name="name"/> that is marked
    /// <c>override</c> but is no property, because it lacks <c>let</c> or <c>var</c>, which has been reported.
    /// </summary>
    private static bool HasParameterMeantAsOverride(DeclaredTypeSymbol type, string name)
        => type.Declaration.PrimaryConstructor?.Parameters.Any(parameter => !parameter.IsProperty
            && parameter.Name.Value as string == name
            && parameter.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Override)) is true;

    /// <summary>
    /// Reports that <paramref name="type"/> does not implement <paramref name="missing"/>, and if <paramref name="toList"/> is
    /// not <see langword="null"/>, that <paramref name="implementing"/>, members of the type, would do so if it listed that
    /// interface. That these override nothing is not reported apart then.
    /// </summary>
    private void ReportNotImplemented(DeclaredTypeSymbol type, ValueSymbol[] missing, string? toList, ValueSymbol[] implementing)
    {
        var names = new TypeNames(
            [type, .. missing.SelectMany(static member => member is FunctionSymbol method ? TypesIn(method) : [OwnerOf(member)]), .. missing.Select(TypeOf)]);
        var advice = "";
        if (toList is not null)
        {
            var own = implementing.Select(member => $"{names.Of(type)}.{member.Name}").Distinct();
            advice = $"; list '{TokenSpelling.InCode(toList)}' to implement {(missing.Length == 1 ? "it" : "them")} with {Enumerate(own)}";
        }

        _diagnostics.Report(
            DiagnosticDescriptors.Binder.MembersNotImplemented,
            type.Declaration.Name.Span,
            type.Name,
            Enumerate(missing.Select(member => $"{SignatureOf(member)}{(TypeOf(member) == TypeSymbol.Unit ? "" : $": {names.Of(TypeOf(member))}")}")),
            advice);
        foreach (var member in implementing)
            _overridesOfNothing.Remove(member);

        string SignatureOf(ValueSymbol member)
            => $"{names.Of(OwnerOf(member))}.{member.Name}{(member is FunctionSymbol method ? ParameterTypes(method, names) : "")}";

        static string Enumerate(IEnumerable<string> parts)
        {
            string[] quoted = [.. parts.Select(static part => $"'{part}'")];
            return quoted is [.. { Length: > 0 } others, var last] ? $"{string.Join(", ", others)} and {last}" : quoted[0];
        }
    }

    /// <summary>
    /// Gets the abstract members of <paramref name="type"/> that its subtypes can and must supply, in source order. One with
    /// an error in its own types is not among them.
    /// </summary>
    private static IEnumerable<ValueSymbol> KnownAbstractMembersOf(ClassSymbol type)
        => KnownMembersOf(type).Where(static member => IsAbstract(member) && !IsTypeInferred(member));

    /// <summary>
    /// Gets the methods and properties of <paramref name="type"/> that its subtypes inherit, in source order, without those
    /// that have an error in their own types. Those of a .NET interface are in metadata order.
    /// </summary>
    private static IEnumerable<ValueSymbol> KnownMembersOf(NamedTypeSymbol type)
        => type is not DeclaredTypeSymbol declared ? PublicMembersOf(type) : declared.Methods
            .Where(static method => method.Visibility != Visibility.Private && method.Parameters.All(static parameter => parameter.Type != TypeSymbol.Error))
            .Concat<ValueSymbol>(declared.Properties.Where(static property => property.Visibility != Visibility.Private))
            .Where(static member => IsTypeInferred(member) || TypeOf(member) != TypeSymbol.Error)
            .OrderBy(static member => DeclaredAtOf(member)?.Start);

    private static TextSpan? DeclaredAtOf(ValueSymbol member) => member is PropertySymbol property ? property.DeclaredAt : (member as FunctionSymbol)?.DeclaredAt;

    /// <summary>
    /// Gets a note at the declaration of <paramref name="member"/>, a method or property that <paramref name="type"/>
    /// inherits, or none if the program does not declare it.
    /// </summary>
    private static ImmutableArray<DiagnosticNote> NotesAt(ValueSymbol member, NamedTypeSymbol type)
        => NotesAt(DeclaredAtOf(member), OwnerNameOf(member, type), member.Name);

    private static ImmutableArray<DiagnosticNote> NotesAt(TextSpan? declaredAt, string owner, string name)
        => declaredAt is { } span ? [new DiagnosticNote(span, $"'{owner}.{name}' is declared here")] : [];

    /// <summary>
    /// Gets the name of the type that declares <paramref name="member"/>, in a message about <paramref name="type"/>, which inherits it.
    /// </summary>
    private static string OwnerNameOf(ValueSymbol member, NamedTypeSymbol type)
        => TypeNames.Of(type, NamedOwnerOf(member)).Second;

    /// <summary>
    /// Gets the type that a message names as the one that declares <paramref name="member"/>, which another one overrides:
    /// the generated methods of a struct stand for those of <c>Any</c> that they override.
    /// </summary>
    private static TypeSymbol NamedOwnerOf(ValueSymbol member) => member is MethodSymbol { IsGenerated: true, DeclaringType: StructSymbol } ? TypeSymbol.Any : OwnerOf(member);
}
