using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityChecks;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The methods that those of a class or struct override, the types of the overriding methods and properties, and the abstract
/// members that a class or struct leaves out. The other rules for properties are in
/// <c>MemberChecks.PropertyOverrides.cs</c>.
/// </summary>
internal sealed partial class MemberChecks
{
    // The overrides without a return type that have been reported because the overridden method has one.
    private readonly HashSet<FunctionSymbol> _overridesWithoutReturnType = [];

    // The classes that have been reported because they leave out members.
    private readonly HashSet<ClassSymbol> _classesThatLeaveOutMembers = [];

    // The methods of each class and struct in source order, with whether their names are free. What they override is
    // known only once every base class and interface has its methods.
    private readonly Dictionary<DeclaredTypeSymbol, List<MethodSymbol>> _methodsToAdd = [];
    // The methods and properties whose types are inferred, each with the member it overrides.
    private readonly Dictionary<MemberSymbol, MemberSymbol> _overrides = [];
    // The members that override or implement one whose own type is inferred, and those further down that override or implement
    // them, base types first. Each has the member of the base class that it is compared with, if there is one. The types are
    // compared as soon as all of them are known (see InferOverriddenTypes).
    private readonly OrderedDictionary<MemberSymbol, MemberSymbol?> _overridesOfInferred = [];
    // Those of them that have been compared.
    private readonly HashSet<MemberSymbol> _checkedOverridesOfInferred = [];
    // The members marked 'override' that override nothing, with the errors that say so. These are reported only once it is known
    // which of the members their class could use to implement what it leaves out. The error for that then replaces them.
    private readonly OrderedDictionary<MemberSymbol, DiagnosticBag> _overridesOfNothing = [];

    /// <summary>
    /// Gets the classes that have been reported because they leave out a member.
    /// </summary>
    public IReadOnlySet<ClassSymbol> ClassesThatLeaveOutMembers => _classesThatLeaveOutMembers;

    /// <summary>
    /// Adds <paramref name="method"/>, which a class or struct declares, to those that <see cref="BindOverrides"/> checks and adds to its type.
    /// </summary>
    public void AddMethod(MethodSymbol method)
    {
        if (!_methodsToAdd.TryGetValue(method.DeclaringType, out var methods))
            _methodsToAdd.Add(method.DeclaringType, methods = []);
        methods.Add(method);
    }

    /// <summary>
    /// Gets whether <paramref name="function"/> has been reported because it has no return type, unlike the method that it overrides.
    /// </summary>
    public bool IsReportedWithoutReturnType(FunctionSymbol function) => _overridesWithoutReturnType.Contains(function);

    /// <summary>
    /// Reports the members marked <c>override</c> that override nothing, as far as nothing else has been reported for them.
    /// </summary>
    public void ReportOverridesOfNothing()
    {
        foreach (var errors in _overridesOfNothing.Values)
            Diagnostics.AddRange(errors);
    }

    /// <summary>
    /// Finds what the properties and methods of every class and struct override, and adds the methods to their types, once
    /// the members of all types are declared. A base class comes before its subclasses, because an override can have its
    /// visibility from there, and because nothing is compared with a member that has been reported there.
    /// </summary>
    public void BindOverrides()
    {
        HashSet<DeclaredTypeSymbol> bound = [];
        foreach (var type in types.InOrder.Where(static type => type is not InterfaceSymbol))
        {
            Stack<DeclaredTypeSymbol> pending = [];
            for (var current = type; current is not null && bound.Add(current); current = current.BaseClass)
                pending.Push(current);

            foreach (var current in pending)
            {
                BindExplicitMembers(current);
                CheckInheritedInterfaceMembers(current);

                // Another overload is still checked, so the names fail only at the end.
                HashSet<string> failed = [];
                foreach (var property in current.Properties)
                    Check(property, () => BindPropertyOverride(property, current));
                foreach (var method in _methodsToAdd.GetValueOrDefault(current, []))
                    Check(method, () => current is ClassSymbol @class ? BindOverride(method, @class) : BindOverrideInStruct(method, current));

                CheckHidingMembers(current, failed);
                foreach (var name in failed)
                    unknown.Add(current, name);
                CheckHashCode(current);
                types.DeclareMethodsOfAny(current);

                void Check(MemberSymbol member, Func<bool> check)
                {
                    if (!CheckAgainstInherited(current, member, check))
                        failed.Add(member.Name);
                }
            }
        }
    }

    /// <summary>
    /// Checks that <paramref name="type"/> overrides <c>GetHashCode</c> itself if it overrides <c>Equals</c> of <c>Any</c>, or
    /// reports that it does not. One that has been reported counts, since it is there, and an abstract
    /// one that the type must implement is reported as such (see <see cref="CheckAbstractMembers"/>).
    /// </summary>
    private void CheckHashCode(DeclaredTypeSymbol type)
    {
        const string HashCode = "GetHashCode";
        if (type.Methods.FirstOrDefault(IsEqualsOfAny) is not { } equals
            || type.Methods.Any(method => method.Name == HashCode && core.HasSignatureOfAny(method))
            || type.FindProperty(HashCode) is not null
            || unknown.HasFailed(type, HashCode)
            || type is ClassSymbol { IsAbstract: false }
                && inheritedMembers.InheritedMethodsOf(type, HashCode).FirstOrDefault(static method => method.Parameters.Count == 0) is { IsAbstract: true })
        {
            return;
        }

        Diagnostics.Report(DiagnosticDescriptors.Binder.EqualsWithoutHashCode, DeclarationOf(equals).Name.Span, type.Name);

        // A .NET class can have another 'Equals', such as a virtual one with two parameters.
        bool IsEqualsOfAny(MethodSymbol method)
        {
            if (type is StructSymbol @struct)
                return method == @struct.ObjectEqualsMethod;

            FunctionSymbol? root = method;
            while (root is MethodSymbol { Overridden: var overridden })
                root = overridden;
            return root is MetadataMethod { Name: "Equals", Parameters: [{ Type: NullableTypeSymbol { UnderlyingType: var other } }] } && other == TypeSymbol.Any;
        }
    }

    /// <summary>
    /// Finds what <paramref name="method"/> overrides, and adds it to <paramref name="type"/>, its class.
    /// </summary>
    /// <returns>Whether nothing is reported about that. An inferred type is checked when it is inferred.</returns>
    private bool BindOverride(MethodSymbol method, ClassSymbol type)
    {
        var overridden = inheritedMembers.InheritedMethodsOf(type, method.Name).FirstOrDefault(other => MemberSignatures.AreSame(other, method, LookupLevels.Of(type)));

        // A .NET method can say something else about null than the one that it overrides. The closest one counts.
        var inherited = inheritedMembers.FindInheritedInDotNet(method, type);
        if (inherited is not null && MemberSignatures.DifferOnlyInNull(inherited, method, LookupLevels.Of(type)))
            overridden = null;

        // One that inherits another visibility from its base class implements nothing.
        ImmutableArray<MemberSymbol> toImplement = overridden is null or { Visibility: Visibility.Public } ? FindMembersToImplement(method, type, overridden) : [];
        // An 'Equals(Any)' is no implementation, because every class has an 'Equals(Any?)'.
        if (overridden is null && method.IsMarkedOverride && core.HasSignatureOfAny(method))
            toImplement = [];
        // For another language, the inherited method implements the member of the interface, so the override is one of that.
        if (overridden is null && inherited is not null && inherited.IsOfOtherLanguage && toImplement.All(static member => member.IsOfOtherLanguage))
            toImplement = [];

        Implement(method, type, toImplement.Where(static other => other.DeclarationObstacle is null), overridden);
        var isValid = !ReportUndeclarableDefault(method, inheritedMembers.InterfaceMembersLike(method, type).Concat(toImplement), DeclarationOf(method).Name.Span, type)
            && CheckOverride(method, type, overridden);
        CheckDefaultValues(method);
        if (method.IsMarkedOverride)
            CheckShownTypes(Diagnostics, unknown, method, DeclarationOf(method));

        // Whether a call means this method or the one that every class has is not known.
        if (!core.HidesMethodOfAny(method) && !core.HasSignatureOfAny(method) || isValid && !unknown.IsUnchecked(type, method.Name))
            type.AddMethod(method, replaced: null);
        return isValid;
    }

    /// <summary>
    /// Finds what <paramref name="method"/> implements or replaces, and adds it to <paramref name="type"/>, its struct.
    /// </summary>
    /// <returns><inheritdoc cref="BindOverride" path="/returns"/></returns>
    private bool BindOverrideInStruct(MethodSymbol method, DeclaredTypeSymbol type)
    {
        var toImplement = FindMembersToImplement(method, type);
        Implement(method, type, toImplement.Where(static other => other.DeclarationObstacle is null), compared: null);
        var replaced = type.CommonMethods.FirstOrDefault(common => common.Name == method.Name && MemberSignatures.HaveSameParameters(common, method));
        var isValid = !ReportUndeclarableDefault(method, inheritedMembers.InterfaceMembersLike(method, type).Concat(toImplement), DeclarationOf(method).Name.Span, type)
            && CheckOverrideInStruct(method, DeclarationOf(method), replaced);
        CheckDefaultValues(method);

        // Whether a call means this method or the one that every type of the kind has is not known.
        if (!core.HidesMethodOfAny(method) && replaced is null || isValid && !unknown.IsUnchecked(type, method.Name))
            type.AddMethod(method, replaced);
        return isValid;
    }

    /// <summary>
    /// Checks that <paramref name="method"/>, one of the class <paramref name="type"/>, is marked <c>override</c>
    /// exactly when a base class or an interface has a method that it overrides or implements, and that it can and fits, or
    /// reports why not.
    /// </summary>
    /// <param name="method">The method, which has what it implements already.</param>
    /// <param name="type">Its class.</param>
    /// <param name="overridden">The closest method of a base class with its name and parameters, if there is one.</param>
    /// <returns>Whether nothing is reported. An inferred return type is checked when it is inferred.</returns>
    private bool CheckOverride(MethodSymbol method, ClassSymbol type, FunctionSymbol? overridden)
    {
        var declaration = DeclarationOf(method);
        var span = declaration.Name.Span;
        if (!method.IsMarkedOverride)
        {
            if (core.HidesMethodOfAny(method))
            {
                Diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, method.Name, "method", TypeSymbol.Any.Name);
                return false;
            }

            if (overridden is null && core.HasSignatureOfAny(method))
            {
                // 'Equals(Any)', which .NET takes for 'Equals(Any?)', so it is no overload.
                ReportOverrideOfNothing(method, span);
                return false;
            }

            if (overridden is null && method.Implemented is [var implemented, ..])
            {
                ReportMissingOverride(method, implemented, type);
                return false;
            }

            if (overridden is null || FindReasonNotToOverride(overridden) is not null)
                return !ReportHidingMember(type, method, span);

            ReportMissingOverride(method, overridden, type);
            method.Override(overridden);
            return false;
        }

        if (overridden is null)
        {
            if (!method.Implemented.IsEmpty)
                return CheckImplementation(method, declaration, type);

            ReportOverrideOfNothing(method, span);
            return false;
        }

        if (FindReasonNotToOverride(overridden) is { } reason)
        {
            ImmutableArray<DiagnosticNote> notes = [.. NotesAt(overridden, type), .. NotesOnMemberLikeOfAny(method, overridden, span)];
            Diagnostics.Report(DiagnosticDescriptors.Binder.CannotOverride, span, notes, OwnerNameOf(overridden, type), method.Name, reason);
            return false;
        }

        // The defaults are those of the overridden method, whatever the static type of the receiver is.
        var hasDefaults = ReportDefaultValues(declaration, overridden, type);

        method.Override(overridden);
        var hasRightVisibility = CheckOverrideVisibility(declaration.Modifiers, overridden, overridden.Visibility, type);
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
    /// <returns>Whether nothing is reported. An inferred type is checked when it is inferred.</returns>
    private bool CheckImplementation(MethodSymbol method, FunctionDeclaration declaration, DeclaredTypeSymbol type)
    {
        var hidesMember = ReportHidingMember(type, method, declaration.Name.Span);
        return CheckImplementation(method, declaration.Modifiers, type) & !ReportDefaultValues(declaration, method.Implemented[0], type) && !hidesMember;
    }

    /// <summary>
    /// Reports the default values that <paramref name="declaration"/>, an override in <paramref name="type"/>, declares
    /// instead of leaving them to <paramref name="overridden"/>, what it overrides or implements.
    /// </summary>
    /// <returns>Whether it declares any.</returns>
    private bool ReportDefaultValues(FunctionDeclaration declaration, MemberSymbol overridden, DeclaredTypeSymbol type)
    {
        var hasDefaults = false;
        foreach (var parameter in declaration.Parameters)
        {
            if (parameter.DefaultValue is not { } value)
                continue;

            hasDefaults = true;
            Diagnostics.Report(DiagnosticDescriptors.Binder.DefaultValueInOverride, value.Span, NotesAt(overridden, type), parameter.Name.Value as string ?? "");
        }

        return hasDefaults;
    }

    /// <summary>
    /// Gets a note for the error that <paramref name="method"/>, an <c>override</c> named at <paramref name="span"/>, cannot override
    /// <paramref name="overridden"/>, if that is a method of <c>Any</c> and a listed interface has a member like it, which is meant then. Only
    /// an explicit implementation can be one of that.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnMemberLikeOfAny(MethodSymbol method, FunctionSymbol overridden, TextSpan span)
    {
        var type = method.DeclaringType;
        if (overridden.Owner != TypeSymbol.Any
            || inheritedMembers.InterfaceMembersLike(method, type).FirstOrDefault(CanImplement) is not { } member
            || FindNameIn(types, member.ContainingType!, types.BodyScopeOf(type)) is not { } @interface)
        {
            return [];
        }

        return [new(span, $"to implement '{OwnerNameOf(member, type)}.{member.Name}', write 'override func {TokenSpelling.InCode($"{@interface}.{member.Name}")}(...)'")];

        bool CanImplement(MemberSymbol other)
            => type.Interfaces.Any(listed => core.IsSubtype(listed, other.Owner)) && !type.ExplicitMembers.Any(own => ImplementedBy(own).Contains(other));
    }

    /// <summary>
    /// Reports that <paramref name="method"/>, an <c>override</c> named at <paramref name="span"/>, overrides nothing,
    /// because its type inherits no method with its name and parameters: only one with other parameters, only
    /// another kind of member, only one that it cannot use, or nothing of the name at all. Of several with other parameters,
    /// the error names the one that is most like the method: one that differs only in <c>?</c>, then one with as many
    /// parameters, then any other. Among equals, one that can be overridden comes first, and then the closest base class
    /// before the interfaces. A .NET one of which Silk cannot show the signature comes after those, and a static one last.
    /// </summary>
    private void ReportOverrideOfNothing(MethodSymbol method, TextSpan span)
    {
        var type = method.DeclaringType;
        ImmutableArray<FunctionSymbol> inherited = [.. inheritedMembers.InheritedMethodsOf(type, method.Name), .. inheritedMembers.InterfaceMembersOf(type, method.Name).OfType<FunctionSymbol>()];

        // It cannot be declared like a .NET one with a 'ref' parameter, a type parameter or the like.
        var alike = inherited.Where(other => other.Parameters.Count == method.Parameters.Count).ToLookup(static other => other.DeclarationObstacle is null);
        if (!alike[true].Any()
            && alike[false].FirstOrDefault(static other => other.CanBeOverridden) is { } undeclarable)
        {
            HeldErrorsOf(method).Report(DiagnosticDescriptors.Binder.CannotOverride, span, OwnerNameOf(undeclarable, type), method.Name, undeclarable.DeclarationObstacle!);
            return;
        }

        // The one that differs only in null is meant, also if it cannot be overridden.
        var meant = inheritedMembers.FindInheritedInDotNet(method, type);
        if (meant is MetadataFunction && MemberSignatures.TakesMoreNulls(meant, method) && FindReasonNotToOverride(meant) is { } reason)
        {
            HeldErrorsOf(method).Report(
                DiagnosticDescriptors.Binder.CannotOverride, span, NotesOnMemberLikeOfAny(method, meant, span), OwnerNameOf(meant, type), method.Name, reason);
            return;
        }

        var closest = inherited.FirstOrDefault(other => other == meant || HasSameTypesButForNull(other))
            ?? inherited.MinBy(other => (
                other.IsStatic ? 1 : 0,
                HasSilkSignature(other) ? 0 : 1,
                other.Parameters.Count == method.Parameters.Count ? 0 : 1,
                FindReasonNotToOverride(other) is null ? 0 : 1));
        if (closest is not null)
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

        // The '?' of a value type counts as well, though .NET can tell those methods apart.
        bool HasSameTypesButForNull(FunctionSymbol inherited)
            => !inherited.IsStatic && MemberSignatures.AreAlikeButForNull(inherited, method);

        static bool HasSilkSignature(FunctionSymbol inherited) => inherited is not MetadataMethod { HasParameterWithoutSilkType: true };
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, an <c>override</c> of <paramref name="type"/> named at
    /// <paramref name="span"/>, overrides nothing, because the type inherits only another kind of member of the name,
    /// only one that it cannot use, or none at all.
    /// </summary>
    private void ReportNothingToOverride(MemberSymbol member, DeclaredTypeSymbol type, TextSpan span)
    {
        // A .NET event cannot be overridden yet, by any kind of member.
        if (inheritedMembers.FindMemberHiddenBy(type, member) is { Kind: EventKindName, Declaring: var declaring })
        {
            Diagnostics.Report(DiagnosticDescriptors.Binder.CannotOverride, span, TypeNames.Of(type, declaring).Second, member.Name, UndeclarableMember.Event);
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
        var site = new UseSite(types.MembersOf(type), type);
        if (types.HierarchyOf(NamedType.Of(type, core)).Skip(1).SelectMany(declaring => membersOfTypes.FindHiddenMembers(declaring, name, site)).Concat(membersOfTypes.FindHiddenInInterfaces(type, name, site))
            .MinBy(hidden => hidden.Member is FunctionSymbol method && member is FunctionSymbol overriding && MemberSignatures.AreSame(method, overriding) ? 0 : 1) is { } inaccessible)
        {
            var notes = NotesAt(DeclaredAtOf(inaccessible.Member), TypeNames.Of(type, inaccessible.Declaring).Second, name);
            HeldErrorsOf(member).Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, notes, name, inaccessible.Visibility);
        }
        else if (type.InterfacesOfDotNetBase
            .FirstOrDefault(inherited => inherited is MetadataTypeSymbol { IsPublicType: true }
                && PublicMembersOf(inherited).Any(other => other.Name == name && (!type.IsOrImplements(inherited) || IsKeptFromLibrary(type, other)))) is { } unlisted)
        {
            // Only a class that lists the interface itself implements its members. It can list no hidden one.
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
    private DiagnosticBag HeldErrorsOf(MemberSymbol member)
    {
        if (!_overridesOfNothing.TryGetValue(member, out var errors))
            _overridesOfNothing.Add(member, errors = []);
        return errors;
    }

    /// <summary>
    /// Checks that a visibility that <paramref name="modifiers"/>, those of a method or property of
    /// <paramref name="type"/>, give it is <paramref name="expected"/>, that of <paramref name="overridden"/>, or reports
    /// that it is not. Several modifiers, and <c>protected</c> in a struct, have been reported.
    /// </summary>
    private bool CheckOverrideVisibility(IReadOnlyList<Modifier> modifiers, MemberSymbol overridden, Visibility expected, DeclaredTypeSymbol type)
    {
        if (Visibility.FindModifier(modifiers, type) is not { } modifier || modifier.Kind.Visibility == expected)
            return true;

        Diagnostics.Report(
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
    private bool CheckOverrideTypeOnceKnown(MemberSymbol member, MemberSymbol overridden)
    {
        // No type fits the member and those of the interfaces, so the one that is chosen cannot be right.
        if (member.ContainingType is DeclaredTypeSymbol type && ImplementedBy(member).Any(implemented => unknown.IsInConflict(type, implemented)))
            return true;

        var isInferred = IsTypeInferred(member);
        if (isInferred)
            _overrides.Add(member, overridden);
        if (!IsCheckedOnceInferred(overridden))
            return isInferred || CheckOverrideType(member, memberTypes.TypeOf(member), overridden, Diagnostics);

        _overridesOfInferred.Add(member, overridden);
        return true;
    }

    /// <summary>
    /// Gets whether the type of <paramref name="overridden"/> is inferred, or that of a member which it overrides or implements, so
    /// that whether it fits is not known at first.
    /// </summary>
    private bool IsCheckedOnceInferred(MemberSymbol overridden) => IsTypeInferred(overridden) || _overridesOfInferred.ContainsKey(overridden);

    /// <summary>
    /// Gets whether <paramref name="type"/>, just inferred for <paramref name="member"/>, fits what the member
    /// overrides, or reports to <paramref name="diagnostics"/> that it does not. It counts as fitting while the type of the overridden member is not known.
    /// </summary>
    public bool FitsOverridden(MemberSymbol member, TypeSymbol type, DiagnosticBag diagnostics)
        => (!_overrides.TryGetValue(member, out var overridden)
                || !TryCheckOverridesUpTo(overridden)
                || CheckOverrideType(member, type, overridden, diagnostics))
            && (!_inferredImplementations.Contains(member) || FitsImplemented(member, type, diagnostics));

    /// <summary>
    /// Checks that <paramref name="actual"/>, written in the declaration of <paramref name="member"/> or inferred
    /// from its body or initializer, is that of <paramref name="overridden"/> or a reference type that is a subtype of it,
    /// or reports to <paramref name="diagnostics"/> that it is not. Where a property has a setter, only the
    /// same type fits. If the name <see cref="UnknownMembers.IsUnchecked"/>, nothing is reported, but the name fails all the same, so that the
    /// uses of the member report nothing either.
    /// </summary>
    private bool CheckOverrideType(MemberSymbol member, TypeSymbol actual, MemberSymbol overridden, DiagnosticBag diagnostics)
    {
        if (member.ContainingType is not DeclaredTypeSymbol type)
            throw new UnreachableException($"'{member.Name}' overrides nothing.");

        // A setter that is missing or not visible enough is an error of its own.
        if ((comparison.MisfitsOf(member, actual, overridden) & Misfits.AnyType) == Misfits.None)
            return true;

        // Until all members are declared, the other checks of the type go on (see BindOverrides).
        var isUnchecked = unknown.IsUnchecked(type, member.SimpleName);
        if (memberTypes.CanInfer)
            unknown.Add(type, member.SimpleName);
        if (isUnchecked)
            return false;

        // The annotation helps only where it makes the value of the body or initializer fit. A body in braces needs one in any case.
        var withoutReturnType = member is FunctionSymbol declared && LacksReturnType(declared) ? declared : null;
        if (withoutReturnType is not null)
            _overridesWithoutReturnType.Add(withoutReturnType);

        var property = member as PropertySymbol;
        var syntax = member is FunctionSymbol function ? function.Declaration?.ReturnType : property?.TypeSyntax;
        if ((syntax?.Span ?? DeclaredAtOf(member)) is not { } span)
            throw new UnreachableException($"'{member.Name}' overrides nothing.");

        var (expected, owner) = (memberTypes.TypeOf(overridden), NamedOwnerOf(overridden));
        var names = new TypeNames([actual, expected, owner]);
        var notes = NotesAt(DeclaredAtOf(overridden), names.Of(owner), overridden.Name);
        if (HasSetter(member) || HasSetter(overridden))
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.OverridePropertyTypeMismatch, span, notes, overridden.Name, InCode(types, expected, types.BodyOf(type)), names.Of(owner));
            return false;
        }

        if ((withoutReturnType is not null || context.CanValueBe(member, expected)) && FindInCode(types, expected, types.BodyOf(type)) is { } written)
        {
            var found = withoutReturnType is not null ? "has no return type" : $"returns the inferred type '{names.Of(actual)}'";
            var lacking = property is null ? "return type" : "type";
            diagnostics.Report(DiagnosticDescriptors.Binder.OverrideNeedsType, span, notes, overridden.Name, found, names.Of(owner), names.Of(expected), lacking, written);
            return false;
        }

        diagnostics.Report(
            DiagnosticDescriptors.Binder.OverrideReturnTypeMismatch, span, notes, overridden.Name, names.Of(actual), names.Of(owner), names.Of(expected));
        return false;
    }

    /// <summary>
    /// Infers the types of the overridden and implemented members before those that override or implement them, and compares
    /// them, so that one that does not fit is reported before it is used, unless the body or initializer of the one uses the other.
    /// </summary>
    public void InferOverriddenTypes()
    {
        foreach (var (member, overridden) in _overridesOfInferred)
        {
            if (overridden is not null)
                _ = memberTypes.TypeOf(overridden);
            foreach (var implemented in ImplementedBy(member))
                _ = memberTypes.TypeOf(implemented);
            _ = memberTypes.TypeOf(member);
            TryCheckOverridesUpTo(member);
        }
    }

    /// <summary>
    /// Infers the types of the members that override or implement one with a written type, which compares them, so that the uses of one that
    /// does not fit report nothing. This comes after it is known which members <c>super</c> can't decide, because a type inferred from
    /// a use of one of them would not be compared rightly.
    /// </summary>
    public void InferOverridesOfWritten()
    {
        foreach (var member in _overrides.Keys.Concat(_inferredImplementations))
            _ = memberTypes.TypeOf(member);
    }

    /// <summary>
    /// Compares the type of <paramref name="member"/> with that of the member it overrides, if that was put off
    /// until now, and before that the types of those in its base classes, so that it is known which of them fit.
    /// </summary>
    /// <returns>Whether every type that this needs is known.</returns>
    private bool TryCheckOverridesUpTo(MemberSymbol member)
    {
        Stack<(MemberSymbol Member, MemberSymbol? Overridden)> pending = [];
        for (var current = member; current is not null;)
        {
            if (!IsTypeKnown(current) || !ImplementedBy(current).All(IsTypeKnown))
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
            if (overridden is null || CheckOverrideType(current, memberTypes.TypeOf(current), overridden, ofDeclarations))
                FitsImplemented(current, memberTypes.TypeOf(current), ofDeclarations);
        }

        return true;
    }

    /// <summary>
    /// Checks that <paramref name="type"/>, unless it is <c>abstract</c>, overrides every abstract member that it
    /// inherits from its base classes and interfaces, or reports those that it leaves out. A base
    /// class that is not <c>abstract</c> itself has been checked, and so have the .NET members that Silk cannot declare
    /// (see <see cref="CheckRequiredDotNetMembers"/>).
    /// </summary>
    public void CheckAbstractMembers(DeclaredTypeSymbol type)
    {
        if (type is ClassSymbol { MayBeAbstract: true } or { HasUnknownSupertypes: true })
            return;

        var ofInterfaces = FindMissingInterfaceMembers(type);
        // Those that a member of the type would implement if the type listed an interface, with that member and the interface.
        Dictionary<MemberSymbol, (MemberSymbol Own, string Interface)> unlisted = [];
        foreach (var member in ofInterfaces)
        {
            if (FindImplementationIfListed(type, member) is { } own)
                unlisted.Add(member, (own, FindInterfaceToList(type, member, ofInterfaces)!));
        }

        HashSet<MemberSymbol> overridden = [.. MembersOverriddenBy(type)];
        Stack<IEnumerable<MemberSymbol>> missing = [];
        var outermost = type as ClassSymbol;
        for (var current = type.BaseClass; current is { IsAbstract: true }; current = current.BaseClass)
        {
            missing.Push([.. AbstractMembersOf(current).Where(member => !overridden.Contains(member) && !unknown.MayMeanFailed(type, member.Name))]);
            overridden.UnionWith(MembersOverriddenBy(current));
            outermost = current;
        }

        if (outermost?.BaseType is MetadataTypeSymbol dotNet)
        {
            // An override may be one of another override of a property, which has only one of the accessors.
            foreach (var property in overridden.OfType<ValueMemberSymbol>().ToList())
            {
                for (var next = property.Overridden; next is not null; next = next.Overridden)
                    overridden.Add(next);
            }

            var ofDotNet = dotNet.AbstractMembers.Select(static member => member.Symbol).OfType<MemberSymbol>();
            // What overrides the member that a library's class adds for an interface also overrides the one that this replaces.
            missing.Push([.. ofDotNet.Where(member => !overridden.Contains(member) && !unknown.MayMeanFailed(type, member.Name) && inheritedMembers.LacksDotNetMember(type, member)
                && (member.IsLeftOut || !overridden.Any(other => other.IsLeftOut && MemberSignatures.AreLike(other, member))))]);
        }

        MemberSymbol[] symbols =
        [
            .. missing.SelectMany(static level => level),
            .. FindMissingLikeLeftOut(type).Where(member => !unknown.MayMeanFailed(type, member.Name)),
            .. ReportNotPublic(type, [.. ofInterfaces]),
        ];
        foreach (var together in symbols.ToLookup(member => unlisted.GetValueOrDefault(member).Interface))
            ReportNotImplemented(type, [.. together], together.Key, [.. unlisted.Where(other => together.Contains(other.Key)).Select(static other => other.Value.Own).Distinct()]);

        static IEnumerable<MemberSymbol> MembersOverriddenBy(DeclaredTypeSymbol declaring)
            => declaring.Methods.Concat<MemberSymbol>(declaring.Properties).Select(static member => member.Overridden).OfType<MemberSymbol>();
    }

    /// <summary>
    /// Reports that <paramref name="type"/> does not implement <paramref name="missing"/>, and if <paramref name="toList"/> is
    /// not <see langword="null"/>, that <paramref name="implementing"/>, members of the type, would do so if it listed that
    /// interface. That these override nothing is not reported apart then.
    /// </summary>
    private void ReportNotImplemented(DeclaredTypeSymbol type, MemberSymbol[] missing, string? toList, MemberSymbol[] implementing)
        => ReportNotImplemented(type, missing, type.Declaration.Name.Span, notes: null, toList, implementing);

    /// <summary>
    /// Reports at <paramref name="reported"/> what the other overload does, with <paramref name="notes"/> if there are any, and otherwise
    /// with those that say why null keeps an inherited member from implementing one of <paramref name="missing"/>.
    /// </summary>
    private void ReportNotImplemented(DeclaredTypeSymbol type, MemberSymbol[] missing, TextSpan reported, ImmutableArray<DiagnosticNote>? notes, string? toList, MemberSymbol[] implementing)
    {
        foreach (var member in missing)
            unknown.AddUndecided(type, member.Name);
        if (type is ClassSymbol @class)
            _classesThatLeaveOutMembers.Add(@class);
        var names = new TypeNames(
            [type, .. missing.SelectMany(static member => member is FunctionSymbol method ? TypesIn(method) : [member.Owner]), .. missing.Select(memberTypes.TypeOf)]);
        var advice = "";
        if (toList is not null)
        {
            var own = implementing.Select(member => $"{names.Of(type)}.{member.Name}").Distinct();
            advice = $"; list '{TokenSpelling.InCode(toList)}' to implement {(missing.Length == 1 ? "it" : "them")} with {Enumerate(own)}";
        }

        Diagnostics.Report(
            DiagnosticDescriptors.Binder.MembersNotImplemented,
            reported,
            notes ?? [.. missing.Select(member => NoteOnNull(member) ?? (toList is null ? NoteOnUnlike(type, member) : null)).OfType<DiagnosticNote>()],
            type.Name,
            Enumerate(missing.Select(member => $"{SignatureOf(member)}{(memberTypes.TypeOf(member) == TypeSymbol.Unit ? "" : $": {names.Of(memberTypes.TypeOf(member))}")}")),
            advice);
        foreach (var member in implementing)
            _overridesOfNothing.Remove(member);

        // A member of .NET would implement this one, but a member of Silk overrides one of the two.
        DiagnosticNote? NoteOnNull(MemberSymbol member)
        {
            foreach (var slot in member.ContainingType is { IsInterface: true } ? SlotsInLibraryOf(member) : [])
            {
                if ((type as ClassSymbol)?.DotNetBaseClass?.FindMatchFor(slot) is not { } match
                    || inheritedMembers.FindRunningFor(type, match, slot) is var running && !MemberSignatures.RefusesNull(running, slot) && !MayReturnNullUnlike(running, slot)
                    || AdviceToImplementExplicitly(type, member, "the member", ParametersOrTypeInCode(types, member, type)) is not { } advice)
                {
                    continue;
                }

                return new DiagnosticNote(running.DeclaredAt ?? type.Declaration.Name.Span, $"{DescribeUnlike(running, slot, new TypeNames([.. TypesIn(running), .. TypesIn(slot)]))}; {advice}");
            }

            // An explicit implementation of C#, or a member that another one hides.
            if (MetadataTypeSymbol.FindOutsideSilk(type) is { } dotNet
                && SlotsInLibraryOf(member).FirstOrDefault(slot => slot.IsNeverNull
                    && dotNet.Implements(slot)
                    && FindOverridingInSilk(type, slot) is { } overriding
                    && dotNet.FindDifferingInNull(slot, overriding, isNeverNull: true) is { } differing
                    && dotNet.MayReturnNullUnlike(differing, slot)) is { } implemented
                && AdviceToImplementExplicitly(type, member, "the member", ParametersOrTypeInCode(types, member, type)) is { } way)
            {
                var classNames = new TypeNames([dotNet, implemented.DeclaringType]);
                var (kind, verb) = member is FunctionSymbol ? ("method", "return") : ("property", "be");
                return new DiagnosticNote(
                    type.Declaration.Name.Span,
                    $"'{classNames.Of(dotNet)}' implements '{classNames.Of(implemented.DeclaringType)}.{member.Name}' with a {kind} that may {verb} null; {way}");
            }

            return null;
        }

        string SignatureOf(MemberSymbol member)
            => $"{names.Of(member.Owner)}.{member.Name}{(member is FunctionSymbol method ? ParameterTypes(method, names) : "")}";

        static string Enumerate(IEnumerable<string> parts)
        {
            string[] quoted = [.. parts.Select(static part => $"'{part}'")];
            return quoted is [.. { Length: > 0 } others, var last] ? $"{string.Join(", ", others)} and {last}" : quoted[0];
        }
    }

    /// <summary>
    /// Gets a note at the method of <paramref name="type"/>, or else at its base class if that has a member, which would implement
    /// <paramref name="missing"/>, one of an interface, but for a <c>?</c> in the types of its parameters or in its own type: what that member
    /// takes or returns instead.
    /// </summary>
    private DiagnosticNote? NoteOnUnlike(DeclaredTypeSymbol type, MemberSymbol missing)
    {
        if (missing.ContainingType is not { IsInterface: true })
            return null;

        var method = missing as FunctionSymbol;
        // One marked 'override' is that of another member.
        var declared = method is null ? null : FindUnlike(type.Methods.Where(own => !own.IsMarkedOverride && own.Name == missing.Name && MemberSignatures.AreAlikeButForNull(own, method)));
        if ((declared is null ? (type as ClassSymbol)?.BaseSpecifier?.Type.Span : DeclaredAtOf(declared)) is not { } span)
            return null;

        var inherited = method is null
            ? membersOfTypes.InheritedPropertiesOf(type, missing.Name)
            : inheritedMembers.InheritedMethodsOf(type, missing.Name).Where(own => MemberSignatures.AreAlikeButForNull(own, method)).AsEnumerable<MemberSymbol>();
        if ((declared ?? FindUnlike(inherited)) is not { } found
            || HasSetter(missing) && !HasSetter(found))
        {
            return null;
        }

        var actual = memberTypes.TypeOf(found);
        var names = new TypeNames([found.Owner, actual, .. found is FunctionSymbol { Parameters: var own } ? own.Select(static parameter => parameter.Type) : []]);
        List<string> differences = [];
        if (found is FunctionSymbol { Parameters: var parameters })
        {
            string[] taken = [.. parameters.Zip(method!.Parameters)
                .Where(static pair => pair.First.Type != pair.Second.Type)
                .Select(pair => $"'{names.Of(pair.First.Type)}' for '{pair.First.Name}'")];
            if (taken is not [])
                differences.Add($"takes {string.Join(" and ", taken)}");
        }

        if (actual != memberTypes.TypeOf(missing) && comparison.MisfitsOf(found, missing) != Misfits.None)
            differences.Add($"{(method is null ? "is of type" : "returns")} '{names.Of(actual)}'");
        return differences is [] ? null : new(span, $"'{names.Of(found.Owner)}.{found.Name}' {string.Join(" and ", differences)}");

        MemberSymbol? FindUnlike(IEnumerable<MemberSymbol> members)
            => members.FirstOrDefault(member => member.IsPublicInstance && !member.IsAbstract && memberTypes.TypeOf(member).NonNullable.WithoutNulls == memberTypes.TypeOf(missing).NonNullable.WithoutNulls);
    }

    /// <summary>
    /// Gets the abstract members of <paramref name="type"/>, which its subtypes must supply, in source order.
    /// </summary>
    private static IEnumerable<MemberSymbol> AbstractMembersOf(ClassSymbol type)
        => type.Methods.Concat<MemberSymbol>(type.Properties)
            .Where(static member => member.Visibility != Visibility.Private && member.IsAbstract)
            .OrderBy(static member => DeclaredAtOf(member)?.Start);

    /// <summary>
    /// Checks that <paramref name="method"/>, one of a struct, is marked <c>override</c> exactly when it implements an
    /// interface method or replaces a method that a struct may declare itself, and that it can and
    /// fits, or reports why not.
    /// </summary>
    /// <param name="method">The method, which has what it implements already.</param>
    /// <param name="declaration">Its declaration.</param>
    /// <param name="replaced">The method with the same signature that every struct has, or <see langword="null"/>.</param>
    /// <returns>Whether nothing is reported. An inferred return type is checked when it is inferred.</returns>
    private bool CheckOverrideInStruct(MethodSymbol method, FunctionDeclaration declaration, FunctionSymbol? replaced)
    {
        var type = method.DeclaringType;
        var span = declaration.Name.Span;

        if (IsGeneratedOperator(method) || replaced is not null and not MethodSymbol { IsOverride: true })
        {
            Diagnostics.Report(DiagnosticDescriptors.Binder.CommonMemberDeclared, span, SignatureInItsType(method));
        }
        else if (replaced is not null && !MemberSignatures.AreSame(replaced, method))
        {
            // 'Equals(Any)', which .NET takes for 'Equals(Any?)', so it is no overload.
            ReportOverrideOfNothing(method, span);
        }
        else if (!method.IsMarkedOverride)
        {
            if (core.HidesMethodOfAny(method))
                Diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, method.Name, "method", TypeSymbol.Any.Name);
            else if (method.Implemented is [var implemented, ..])
                ReportMissingOverride(method, implemented, type);
            else if (replaced is null)
                return !ReportHidingMember(type, method, span);
            else
                ReportMissingOverride(method, replaced, type);
        }
        else if (replaced is not null)
        {
            var mutating = declaration.Modifiers.FirstOrDefault(static modifier => modifier.Kind == ModifierKind.Mutating);
            if (mutating is not null)
                Diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOverride, mutating.Span, method.Name);

            var isValid = CheckOverrideVisibility(declaration.Modifiers, replaced, replaced.Visibility, type)
                & !ReportDefaultValues(declaration, replaced, type)
                && mutating is null;
            if (!method.IsReturnTypeInferred)
                return CheckOverrideType(method, method.ReturnType, replaced, Diagnostics) && isValid;
            _overrides.Add(method, replaced);
            return isValid;
        }
        else if (inheritedMembers.InheritedMethodsOf(type, method.Name).FirstOrDefault(inherited => MemberSignatures.HaveSameParameters(inherited, method)) is { } inherited)
        {
            // Those that it can override are among the methods that every struct has.
            Diagnostics.Report(
                DiagnosticDescriptors.Binder.CannotOverride,
                span,
                NotesOnMemberLikeOfAny(method, inherited, span),
                TypeSymbol.Any.Name,
                method.Name,
                FindReasonNotToOverride(inherited) ?? throw new UnreachableException($"A struct can override '{method.Name}'."));
        }
        else if (!method.Implemented.IsEmpty)
        {
            return CheckImplementation(method, declaration, type);
        }
        else
        {
            ReportOverrideOfNothing(method, span);
        }

        return false;
    }

    /// <summary>
    /// Gets whether <paramref name="method"/> has the .NET name and parameters of the generated
    /// <c>==</c> or <c>!=</c> of its struct. Those are not among the
    /// <see cref="DeclaredTypeSymbol.CommonMethods"/>, because no program can call them by these names.
    /// </summary>
    private static bool IsGeneratedOperator(MethodSymbol method)
        => method is { DeclaringType: StructSymbol, Name: "op_Equality" or "op_Inequality" }
            && method.Parameters.Count == 2
            && method.Parameters.All(
                parameter => parameter.Type == method.DeclaringType && parameter is { IsVararg: false, ReferenceKind: ReferenceKind.None });

    /// <summary>
    /// Runs <paramref name="check"/>, which links <paramref name="member"/> of <paramref name="type"/> to what it overrides or
    /// implements and reports what is wrong with that. Where the name <see cref="UnknownMembers.IsUnchecked"/>, nothing is reported.
    /// </summary>
    /// <returns>Whether nothing is wrong. If something is, the caller calls <see cref="UnknownMembers.Add"/>.</returns>
    private bool CheckAgainstInherited(DeclaredTypeSymbol type, MemberSymbol member, Func<bool> check)
    {
        if (unknown.IsUnchecked(type, member.SimpleName))
        {
            // What seems to override nothing may override a member that is not known.
            var isValid = context.PassesUnreported(check);
            return _overridesOfNothing.Remove(member) || isValid;
        }

        var reported = Diagnostics.Count;
        return check() && !Diagnostics.HasErrorsAfter(reported);
    }
}
