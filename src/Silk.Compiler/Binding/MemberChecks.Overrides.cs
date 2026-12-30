using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityChecks;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// What the methods and properties of a type override and implement, and the abstract members that a class or struct leaves out.
/// What only a property has, such as a setter, is in <c>MemberChecks.PropertyOverrides.cs</c>.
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
            Stack<DeclaredTypeSymbol> pending = new(type.ProgramClasses.TakeWhile(bound.Add));
            foreach (var current in pending)
            {
                BindExplicitMembers(current);
                CheckInheritedInterfaceMembers(current);
                BindOverridesIn(current, [.. current.Properties, .. _methodsToAdd.GetValueOrDefault(current, [])]);
                CheckHashCode(current);
                types.DeclareMethodsOfAny(current);
            }
        }
    }

    /// <summary>Binds <paramref name="members"/>, those that <paramref name="type"/> declares, to what they override and implement.</summary>
    private void BindOverridesIn(DeclaredTypeSymbol type, ImmutableArray<MemberSymbol> members)
    {
        // Another overload is still checked, so the names fail only at the end.
        HashSet<MemberSymbol> failed = [.. members.Where(member => !CheckAgainstInherited(type, member, () => BindOverride(member, type)))];
        var added = members.Where(member => !member.IsMarkedOverride && !failed.Contains(member));
        string[] names = [.. failed.Select(static member => member.Name), .. CheckHidingMembers(type, added)];
        foreach (var name in names)
            unknown.Add(type, name);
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

        Diagnostics.Report(DiagnosticDescriptors.Binder.EqualsWithoutHashCode, equals.GetDeclaration().Name.Span, type.Name);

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
    /// Finds what <paramref name="member"/> of <paramref name="type"/> overrides and implements, and checks that it may and fits.
    /// </summary>
    /// <returns>Whether nothing is reported. An inferred type is checked when it is inferred.</returns>
    private bool BindOverride(MemberSymbol member, DeclaredTypeSymbol type)
    {
        var ofBase = FindInBaseClass(member, type);

        // One that inherits another visibility from its base class implements nothing, and one that inherits another only for its
        // setter implements none that has a setter.
        var canImplement = ofBase is not { Visibility: not Visibility.Public };
        ImmutableArray<MemberSymbol> toImplement = canImplement
            ? FindMembersToImplement(member, type, ofBase, canBeAssigned: ofBase is not ValueMemberSymbol { HasSetter: true, SetterVisibility: not Visibility.Public })
            : [];
        Implement(member, type, toImplement.Where(static other => other.DeclarationObstacle is null), ofBase);
        var isUndeclarable = canImplement && ReportUndeclarableDefault(member, inheritedMembers.InterfaceMembersLike(member, type).Concat(toImplement), member.DeclaredAt!.Value, type);
        var isValid = !isUndeclarable && CheckOverride(member, type, ofBase);
        if (member.IsMarkedOverride)
            isValid &= CheckInheritedVisibility(member);

        if (member is MethodSymbol method)
        {
            CheckDefaultValues(method);
            // Whether a call means this method or the one that every type of the kind has is not known. Those of interfaces are there already.
            var isLikeCommon = core.HidesMethodOfAny(method) || core.HasSignatureOfAny(method) || type is StructSymbol && ofBase is not null;
            if (type is not InterfaceSymbol && (!isLikeCommon || isValid && !unknown.IsUnchecked(type, method.Name)))
                type.AddMethod(method, replaced: type is StructSymbol ? (FunctionSymbol?)ofBase : null);
        }

        return isValid;
    }

    /// <summary>
    /// Finds the closest member of a base class that <paramref name="member"/> of <paramref name="type"/> would override. In a struct,
    /// that is one of the methods that every struct has.
    /// </summary>
    private MemberSymbol? FindInBaseClass(MemberSymbol member, DeclaredTypeSymbol type)
    {
        if (type is InterfaceSymbol)
            return null;
        if (member is not MethodSymbol method)
            return membersOfTypes.InheritedPropertiesOf(type, member.Name).FirstOrDefault();

        var inherited = inheritedMembers.InheritedMethodsOf(type, method.Name);
        return (type is StructSymbol ? type.CommonMethods.Where(common => common.Name == method.Name).Concat(inherited) : inherited)
            .FirstOrDefault(other => MemberSignatures.AreSame(other, method, LookupLevels.Of(type)));
    }

    /// <summary>
    /// Checks that <paramref name="member"/> is marked <c>override</c> exactly when it overrides or implements something, and that
    /// it may and fits. One without <c>override</c> that only hides another is reported later (see <see cref="CheckHidingMembers"/>).
    /// </summary>
    /// <param name="member">The member, which has what it implements already.</param>
    /// <param name="type">Its type.</param>
    /// <param name="ofBase">What <see cref="FindInBaseClass"/> finds for it.</param>
    /// <returns><inheritdoc cref="BindOverride" path="/returns"/></returns>
    private bool CheckOverride(MemberSymbol member, DeclaredTypeSymbol type, MemberSymbol? ofBase)
    {
        var span = member.DeclaredAt!.Value;
        if (member is MethodSymbol method && IsLikeGenerated(method, ofBase))
        {
            Diagnostics.Report(DiagnosticDescriptors.Binder.CommonMemberDeclared, span, SignatureInItsType(method));
            return false;
        }

        var isMarked = member.IsMarkedOverride;
        if (!isMarked && member is MethodSymbol hiding && core.HidesMethodOfAny(hiding))
        {
            Diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, member.Name, "method", TypeSymbol.Any.Name);
            return false;
        }

        if (ofBase?.ReasonNotToOverride is { } reason)
        {
            if (isMarked)
                ReportCannotOverride(member, ofBase, reason, type);
            return !isMarked;
        }

        if ((ofBase ?? member.Implemented.FirstOrDefault()) is not { } overridden)
        {
            if (isMarked)
                ReportOverrideOfNothing(member, type, span);
            return !isMarked;
        }

        // An override in an interface is no new member of it, unless another one hides what it overrides.
        if (ofBase is null
            && (type is not InterfaceSymbol || member.Implemented.Any(hidden => inheritedMembers.IsHiddenInDotNet(type, hidden)))
            && ReportHidingMember(type, member, span))
        {
            return false;
        }

        // One without 'override', which is an error, is linked too, so that nothing more is reported about the two.
        Override(member, ofBase);
        if (!isMarked)
        {
            ReportMissingOverride(member, overridden, type);
            return false;
        }

        var isValid = !ReportDefaultValues(member, overridden, type)
            & CheckOverrideVisibility(member.Modifiers, overridden, ofBase?.Visibility ?? Visibility.Public, type)
            & CheckNotMutating(member, ofBase)
            & CheckHasSetter(member, ofBase, type);
        return (ofBase is null || CheckOverrideTypeOnceKnown(member, ofBase)) && CheckTypeAgainstImplemented(member) && isValid;
    }

    /// <summary>
    /// Links <paramref name="member"/> to <paramref name="ofBase"/>, what it overrides in a base class. A method of a struct
    /// overrides none: it takes the place of the generated one.
    /// </summary>
    private static void Override(MemberSymbol member, MemberSymbol? ofBase)
    {
        if (ofBase is null || member.ContainingType is StructSymbol)
            return;
        if (member is PropertySymbol property)
            property.Override((ValueMemberSymbol)ofBase);
        else
            ((MethodSymbol)member).Override((FunctionSymbol)ofBase);
    }

    /// <summary>
    /// Checks that <paramref name="member"/>, an <c>override</c>, is not more visible than its types, and that its setter is
    /// less visible than it. It has its visibility from what it overrides.
    /// </summary>
    private bool CheckInheritedVisibility(MemberSymbol member)
    {
        if (member is PropertySymbol property)
        {
            CheckWrittenType(Diagnostics, unknown, property);
            return CheckSetterVisibility(Diagnostics, property) && CheckVisibilityOfOverridingSetter(property);
        }

        var method = (MethodSymbol)member;
        CheckShownTypes(Diagnostics, unknown, method, method.GetDeclaration());
        return true;
    }

    /// <summary>
    /// Checks that <paramref name="member"/>, an <c>override</c>, is not <c>mutating</c> if it takes the place of
    /// <paramref name="ofBase"/>, a method that every struct has.
    /// </summary>
    private bool CheckNotMutating(MemberSymbol member, MemberSymbol? ofBase)
    {
        if (ofBase is null
            || member.ContainingType is not StructSymbol
            || member.Modifiers.FirstOrDefault(static modifier => modifier.Kind == ModifierKind.Mutating) is not { } mutating)
        {
            return true;
        }

        Diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOverride, mutating.Span, member.Name);
        return false;
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, an <c>override</c> in <paramref name="type"/>, cannot override
    /// <paramref name="ofBase"/> because of <paramref name="reason"/>.
    /// </summary>
    private void ReportCannotOverride(MemberSymbol member, MemberSymbol ofBase, string reason, DeclaredTypeSymbol type)
    {
        var span = member.DeclaredAt!.Value;
        var error = Diagnostics.Report(
            DiagnosticDescriptors.Binder.CannotOverride,
            span,
            [.. NotesAt(ofBase, type), .. NotesOnMemberLikeOfAny(member, ofBase, type, span)],
            OwnerNameOf(ofBase, type),
            member.Name,
            reason);
        if (ofBase is PropertySymbol { DeclaringType: { } owner, HasBackingField: true, Declaration.Initializer: null } declared
            && reason == ModifierAdvice.NotOpen
            && !MayAssignInConstruction(owner, declared.Name))
        {
            _overridesOfUnassigned.Add((declared, error));
        }
    }

    /// <summary>
    /// Reports the default values that <paramref name="member"/>, an override in <paramref name="type"/>, declares
    /// instead of leaving them to <paramref name="overridden"/>, what it overrides or implements.
    /// </summary>
    /// <returns>Whether it declares any.</returns>
    private bool ReportDefaultValues(MemberSymbol member, MemberSymbol overridden, DeclaredTypeSymbol type)
    {
        var hasDefaults = false;
        foreach (var parameter in (member as MethodSymbol)?.GetDeclaration().Parameters ?? [])
        {
            if (parameter.DefaultValue is not { } value)
                continue;

            hasDefaults = true;
            Diagnostics.Report(DiagnosticDescriptors.Binder.DefaultValueInOverride, value.Span, NotesAt(overridden, type), parameter.Name.Value as string ?? "");
        }

        return hasDefaults;
    }

    /// <summary>
    /// Gets a note at <paramref name="span"/> for the error that <paramref name="own"/> of <paramref name="type"/> cannot override
    /// <paramref name="overridden"/>, if that is a method of <c>Any</c> and an interface has a member like it. Only an explicit
    /// implementation can be one of that.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnMemberLikeOfAny(MemberSymbol own, MemberSymbol overridden, DeclaredTypeSymbol type, TextSpan span)
    {
        if (overridden.Owner != TypeSymbol.Any
            || inheritedMembers.InterfaceMembersLike(own, type).FirstOrDefault(CanImplement) is not { } member
            || FindNameIn(types, member.ContainingType!, types.BodyScopeOf(type)) is not { } @interface)
        {
            return [];
        }

        return [new(span, $"to implement '{OwnerNameOf(member, type)}.{member.Name}', write 'override func {TokenSpelling.InCode($"{@interface}.{member.Name}")}(...)'")];

        bool CanImplement(MemberSymbol other)
            => type.Interfaces.Any(listed => core.IsSubtype(listed, other.Owner)) && !type.ExplicitMembers.Any(own => own.Implemented.Contains(other));
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, an <c>override</c> of <paramref name="type"/> named at <paramref name="span"/>,
    /// overrides nothing. For a method, the error names the inherited one that is most like it.
    /// </summary>
    private void ReportOverrideOfNothing(MemberSymbol member, DeclaredTypeSymbol type, TextSpan span)
    {
        if (member is not MethodSymbol method)
        {
            ReportNothingToOverride(member, type, span);
            return;
        }

        ImmutableArray<FunctionSymbol> inherited = [.. inheritedMembers.InheritedMethodsOf(type, method.Name), .. inheritedMembers.InterfaceMembersOf(type, method.Name).OfType<FunctionSymbol>()];

        // It cannot be declared like a .NET one with a 'ref' parameter, a type parameter or the like.
        var alike = inherited.Where(other => other.Parameters.Count == method.Parameters.Count).ToLookup(static other => other.DeclarationObstacle is null);
        if (!alike[true].Any()
            && alike[false].FirstOrDefault(static other => other.CanBeOverridden) is { } undeclarable)
        {
            HeldErrorsOf(method).Report(DiagnosticDescriptors.Binder.CannotOverride, span, OwnerNameOf(undeclarable, type), method.Name, undeclarable.DeclarationObstacle!);
            return;
        }

        var closest = inherited.FirstOrDefault(HasSameTypesButForNull)
            ?? inherited.MinBy(other => (
                other.IsStatic ? 1 : 0,
                HasSilkSignature(other) ? 0 : 1,
                other.Parameters.Count == method.Parameters.Count ? 0 : 1,
                other.ReasonNotToOverride is null ? 0 : 1));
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

        // .NET can tell a value type with '?' from one without, but the author may have meant the other one.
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
            var notes = NotesAt(inaccessible.Member?.DeclaredAt, TypeNames.Of(type, inaccessible.Declaring).Second, name);
            HeldErrorsOf(member).Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, notes, name, inaccessible.Visibility);
        }
        else if (type.InterfacesOfDotNetBase
            .FirstOrDefault(inherited => inherited is MetadataTypeSymbol { IsPublicType: true }
                && inherited.PublicMembers.Any(other => other.Name == name && (!type.IsOrImplements(inherited) || IsKeptFromLibrary(type, other)))) is { } unlisted)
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
        if (member.ContainingType is DeclaredTypeSymbol type && member.Implemented.Any(implemented => unknown.IsInConflict(type, implemented)))
            return true;

        var isInferred = member.IsTypeInferred;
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
    private bool IsCheckedOnceInferred(MemberSymbol overridden) => overridden.IsTypeInferred || _overridesOfInferred.ContainsKey(overridden);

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
    /// Checks that <paramref name="member"/>, whose type is <paramref name="actual"/>, fits <paramref name="overridden"/> in what it
    /// takes and returns. A name with an unfitting member fails, so that its uses report nothing.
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

        if (member is MethodSymbol method && MemberSignatures.FindParameterThatRefusesNull(method, (FunctionSymbol)overridden) is { } refusing)
        {
            diagnostics.Report(
                DiagnosticDescriptors.Binder.OverrideParameterRefusesNull,
                method.GetDeclaration().Parameters[refusing.Ordinal].Type.Span,
                NotesAt(overridden, type),
                refusing.Name,
                OwnerNameOf(overridden, type),
                overridden.Name);
            return false;
        }

        // The annotation helps only where it makes the value of the body or initializer fit. A body in braces needs one in any case.
        var withoutReturnType = member is FunctionSymbol { LacksReturnType: true } declared ? declared : null;
        if (withoutReturnType is not null)
            _overridesWithoutReturnType.Add(withoutReturnType);

        var property = member as PropertySymbol;
        var syntax = member is FunctionSymbol function ? function.Declaration?.ReturnType : property?.TypeSyntax;
        if ((syntax?.Span ?? member.DeclaredAt) is not { } span)
            throw new UnreachableException($"'{member.Name}' overrides nothing.");

        var (expected, owner) = (memberTypes.TypeOf(overridden), NamedOwnerOf(overridden));
        var names = new TypeNames([actual, expected, owner]);
        var notes = NotesAt(overridden.DeclaredAt, names.Of(owner), overridden.Name);
        if (member.HasSetter || overridden.HasSetter)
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
            foreach (var implemented in member.Implemented)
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
            if (!current.IsTypeKnown || !current.Implemented.All(static member => member.IsTypeKnown))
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
        foreach (var current in type.ProgramClasses.Skip(1).OfType<ClassSymbol>().TakeWhile(static current => current.IsAbstract))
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
    /// Reports that <paramref name="type"/> does not implement <paramref name="missing"/>. If <paramref name="toList"/> is
    /// given, <paramref name="implementing"/>, members of the type, would do so if it listed that interface.
    /// </summary>
    private void ReportNotImplemented(DeclaredTypeSymbol type, MemberSymbol[] missing, string? toList, MemberSymbol[] implementing)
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
            type.Declaration.Name.Span,
            [.. missing.Select(member => NoteOnNull(member) ?? (toList is null ? NoteOnUnlike(type, member) : null)).OfType<DiagnosticNote>()],
            type.Name,
            Enumerate(missing.Select(member => $"{SignatureOf(member)}{(memberTypes.TypeOf(member) == TypeSymbol.Unit ? "" : $": {names.Of(memberTypes.TypeOf(member))}")}")),
            advice);
        // That these override nothing is not reported apart.
        foreach (var member in implementing)
            _overridesOfNothing.Remove(member);

        // Says that the C# class implements the member with one that may be null.
        DiagnosticNote? NoteOnNull(MemberSymbol member)
        {
            if (MetadataTypeSymbol.FindOutsideSilk(type) is { } dotNet
                && MetadataMethod.SlotsOf(member).FirstOrDefault(slot => slot.IsNeverNull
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
        if ((declared is null ? (type as ClassSymbol)?.BaseSpecifier?.Type.Span : declared.DeclaredAt) is not { } span)
            return null;

        var inherited = method is null
            ? membersOfTypes.InheritedPropertiesOf(type, missing.Name)
            : inheritedMembers.InheritedMethodsOf(type, missing.Name).Where(own => MemberSignatures.AreAlikeButForNull(own, method)).AsEnumerable<MemberSymbol>();
        if ((declared ?? FindUnlike(inherited)) is not { } found
            || missing.HasSetter && !found.HasSetter)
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

        if (actual != memberTypes.TypeOf(missing) && (comparison.MisfitsOf(found, missing) & ~Misfits.Parameter) != Misfits.None)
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
            .OrderBy(static member => member.DeclaredAt?.Start);

    /// <summary>
    /// Gets whether <paramref name="method"/> is like one that every struct has and that a program cannot replace:
    /// <paramref name="ofBase"/>, or the operator <c>==</c> or <c>!=</c>, which no program can call by its .NET name.
    /// </summary>
    private static bool IsLikeGenerated(MethodSymbol method, MemberSymbol? ofBase)
        => method.DeclaringType is StructSymbol type
            && (ofBase is not null && type.CommonMethods.Contains(ofBase) && ofBase is not MethodSymbol { IsOverride: true }
                || method is { Name: "op_Equality" or "op_Inequality", Parameters.Count: 2 }
                    && method.Parameters.All(parameter => parameter.Type == type && parameter is { IsVararg: false, ReferenceKind: ReferenceKind.None }));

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
