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
    private readonly Dictionary<DeclaredTypeSymbol, List<MethodSymbol>> _methodsToAdd = [];
    // The methods and properties whose types are inferred, each with the member it overrides.
    private readonly Dictionary<ValueSymbol, ValueSymbol> _overrides = [];
    // The members that override or implement one whose own type is inferred, and those further down that override or implement
    // them, base types first. Each has the member of the base class that it is compared with, if there is one. The types are
    // compared as soon as all of them are known (see InferOverriddenTypes).
    private readonly OrderedDictionary<ValueSymbol, ValueSymbol?> _overridesOfInferred = [];
    // Those of them that have been compared.
    private readonly HashSet<ValueSymbol> _checkedOverridesOfInferred = [];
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
                foreach (var method in _methodsToAdd.GetValueOrDefault(current, []))
                    Check(method, () => current is ClassSymbol @class ? BindOverride(method, @class) : BindOverrideInStruct(method, current));

                CheckHidingMembers(current, failed);
                foreach (var name in failed)
                    DeclareFailedMember(current, name);
                CheckHashCode(current);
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
    /// Checks that <paramref name="type"/> overrides <c>GetHashCode</c> itself if it overrides <c>Equals</c> of <c>Any</c>, or
    /// reports that it does not (rules 4.4.6 and 4.9.6). One that has been reported counts, since it is there, and an abstract
    /// one that the type must implement is reported as such (see <see cref="CheckAbstractMembers"/>).
    /// </summary>
    private void CheckHashCode(DeclaredTypeSymbol type)
    {
        const string HashCode = "GetHashCode";
        if (type.Methods.FirstOrDefault(IsEqualsOfAny) is not { } equals
            || type.Methods.Any(method => method.Name == HashCode && HasSignatureOfAny(method))
            || type.FindProperty(HashCode) is not null
            || HasFailedMember(type, HashCode)
            || type is ClassSymbol { IsAbstract: false }
                && InheritedMethodsOf(type, HashCode).FirstOrDefault(static method => method.Parameters.Count == 0) is { IsAbstract: true })
        {
            return;
        }

        _diagnostics.Report(DiagnosticDescriptors.Binder.EqualsWithoutHashCode, DeclarationOf(equals).Name.Span, type.Name);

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
        var overridden = InheritedMethodsOf(type, method.Name).FirstOrDefault(other => HasParametersOf(other, method, type));

        // A .NET method can say something else about null than the one that it overrides. The closest one counts.
        var inherited = FindInheritedInDotNet(method, type);
        if (inherited is not null && DifferOnlyInNull(inherited, method, type))
            overridden = null;

        // One that inherits another visibility from its base class implements nothing (rule 4.9.2).
        ImmutableArray<ValueSymbol> toImplement = overridden is null or { Visibility: Visibility.Public } ? FindMembersToImplement(method, type, overridden) : [];
        // An 'Equals(Any)' is no implementation, because every class has an 'Equals(Any?)'.
        if (overridden is null && method.IsOverride && HasSignatureOfAny(method))
            toImplement = [];
        // For another language, the inherited method implements the member of the interface, so the override is one of that.
        if (overridden is null && inherited is not null && IsOfOtherLanguage(inherited) && toImplement.All(IsOfOtherLanguage))
            toImplement = [];

        Implement(method, type, toImplement.Where(static other => DeclarationObstacleOf(other) is null), overridden);
        var isValid = !ReportUndeclarableDefault(method, InterfaceMembersLike(method, type).Concat(toImplement), DeclarationOf(method).Name.Span, type)
            && CheckOverride(method, type, overridden);
        CheckDefaultValues(method);
        if (method.IsOverride)
            CheckShownTypes(method, DeclarationOf(method));

        // Whether a call means this method or the one that every class has is not known.
        if (!HidesMethodOfAny(method) && !HasSignatureOfAny(method) || isValid && !IsUnchecked(type, method.Name))
            type.AddMethod(method, replaced: null);
        return isValid;
    }

    /// <summary>
    /// Finds the closest method that <paramref name="type"/> inherits from a base class and that .NET cannot tell from
    /// <paramref name="method"/>, one of that type: their parameters differ at most in what may be null.
    /// </summary>
    private FunctionSymbol? FindInheritedInDotNet(MethodSymbol method, DeclaredTypeSymbol type)
        => InheritedMethodsOf(type, method.Name).FirstOrDefault(inherited => HaveSameDotNetParameters(inherited, method, (type as ClassSymbol)?.DotNetBaseClass));

    /// <summary>
    /// Finds what <paramref name="method"/> implements or replaces, and adds it to <paramref name="type"/>, its struct.
    /// </summary>
    /// <returns><inheritdoc cref="BindOverride" path="/returns"/></returns>
    private bool BindOverrideInStruct(MethodSymbol method, DeclaredTypeSymbol type)
    {
        var toImplement = FindMembersToImplement(method, type);
        Implement(method, type, toImplement.Where(static other => DeclarationObstacleOf(other) is null), compared: null);
        var replaced = type.CommonMethods.FirstOrDefault(common => common.Name == method.Name && HaveSameDotNetSignature(common, method));
        var isValid = !ReportUndeclarableDefault(method, InterfaceMembersLike(method, type).Concat(toImplement), DeclarationOf(method).Name.Span, type)
            && CheckOverrideInStruct(method, DeclarationOf(method), replaced);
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
    /// <param name="overridden">The closest method of a base class with its name and parameters, if there is one.</param>
    /// <returns>Whether nothing is reported. An inferred return type is checked when it is inferred.</returns>
    private bool CheckOverride(MethodSymbol method, ClassSymbol type, FunctionSymbol? overridden)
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

            if (overridden is null && HasSignatureOfAny(method))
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
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotOverride, span, notes, OwnerNameOf(overridden, type), method.Name, reason);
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
    /// Gets whether <paramref name="inherited"/>, a method that <paramref name="type"/> inherits, has the parameter types
    /// of <paramref name="method"/>, one of that type. Those of a .NET method are compared as the runtime does, since Silk
    /// has no type for some of them, such as one of a generic base class or a <c>Nullable</c>.
    /// </summary>
    private bool HasParametersOf(FunctionSymbol inherited, FunctionSymbol method, NamedTypeSymbol type)
        => HaveSameParameters(inherited, method, type as MetadataTypeSymbol ?? (type as ClassSymbol)?.DotNetBaseClass);

    /// <summary>
    /// Gets whether <paramref name="first"/> and <paramref name="second"/>, two methods of the same name, have the same
    /// parameter types, as <see cref="HasParametersOf"/> compares them. Null fits both or neither, except between
    /// two .NET methods, for which their own language only warns (rule 4.10.3).
    /// </summary>
    /// <param name="first">A method.</param>
    /// <param name="second">Another one.</param>
    /// <param name="extended">
    /// The .NET class whose type arguments for its base classes are those of the methods that are theirs, if there is one.
    /// </param>
    private bool HaveSameParameters(FunctionSymbol first, FunctionSymbol second, MetadataTypeSymbol? extended = null)
        => HaveSameDotNetParameters(first, second, extended)
            && TakesSameNulls(first, second);

    /// <summary>
    /// Gets whether each parameter of <paramref name="first"/> and <paramref name="second"/>, two methods with as many, takes null in both
    /// or in neither. Between two methods of another language that does not count.
    /// </summary>
    private static bool TakesSameNulls(FunctionSymbol first, FunctionSymbol second)
        => IsOfOtherLanguage(first) && IsOfOtherLanguage(second) || !TakesMoreNulls(first, second) && !TakesMoreNulls(second, first);

    /// <summary>
    /// Gets whether <paramref name="member"/> is one of .NET that no Silk compiler emitted, so that its nulls only mean what its own language checks.
    /// </summary>
    private static bool IsOfOtherLanguage(ValueSymbol member)
        => member is MetadataFunction { DeclaringType.Assembly.IsSilk: false } or MetadataValueMember { DeclaringType.Assembly.IsSilk: false };

    /// <summary>
    /// Gets whether <paramref name="method"/> takes null for a parameter for which <paramref name="other"/>, a method with as many, does not.
    /// </summary>
    private static bool TakesMoreNulls(FunctionSymbol method, FunctionSymbol other)
        => method.Parameters.Zip(other.Parameters).Any(static pair => pair.First.Type is NullableTypeSymbol && pair.Second.Type is not NullableTypeSymbol);

    /// <summary>
    /// Gets whether .NET takes <paramref name="first"/> and <paramref name="second"/>, two methods of the same name, for
    /// methods with the same parameters. The <c>?</c> of a reference type does not count there.
    /// </summary>
    /// <inheritdoc cref="HaveSameParameters" path="/param"/>
    private bool HaveSameDotNetParameters(FunctionSymbol first, FunctionSymbol second, MetadataTypeSymbol? extended)
    {
        if (first is not MetadataFunction && second is not MetadataFunction)
            return HaveSameDotNetSignature(first, second);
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
    private string? IdentityOf(TypeSymbol type)
    {
        type = type.DotNetType;
        return type switch
        {
            NullableTypeSymbol { UnderlyingType: var underlying } => IdentityOf(underlying) is { } value ? $"{TypeIdentityProvider.IdentityOf(_core.Nullable)}<{value}>" : null,
            ArrayTypeSymbol array => IdentityOf(array.ElementType) is { } element ? $"{element}[]" : null,
            PrimitiveTypeSymbol or MetadataTypeSymbol when NamedTypeOf(type).Definition is { } definition => TypeIdentityProvider.IdentityOf(definition),
            _ => null,
        };
    }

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
        MetadataMethod { IsVirtual: true, IsFinal: false } method => method.DeclarationObstacle,
        // A Silk compiler marks only overrides as final in a class that can be extended, and .NET knows one that only implements
        // a member of an interface as no override.
        MetadataMethod { IsFinal: true } method when method.IsOverride || method.DeclaringType.Assembly.IsSilk => MarkedFinal,
        MetadataMethod { DeclaringType.Assembly.IsSilk: true } => NotOpen,
        _ => UndeclarableMember.NotVirtual,
    };

    /// <summary>
    /// Gets a note for the error that <paramref name="method"/>, an <c>override</c> named at <paramref name="span"/>, cannot override
    /// <paramref name="overridden"/>, if that is a method of <c>Any</c> and a listed interface has a member like it, which is meant then. Only
    /// an explicit implementation can be one of that (rule 4.10.6).
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnMemberLikeOfAny(MethodSymbol method, FunctionSymbol overridden, TextSpan span)
    {
        var type = method.DeclaringType;
        if (OwnerOf(overridden) != TypeSymbol.Any
            || InterfaceMembersLike(method, type).FirstOrDefault(CanImplement) is not { } member
            || FindNameIn(member.ContainingType!, BodyScopeOf(type)) is not { } @interface)
        {
            return [];
        }

        return [new(span, $"to implement '{OwnerNameOf(member, type)}.{member.Name}', write 'override func {TokenSpelling.InCode($"{@interface}.{member.Name}")}(...)'")];

        bool CanImplement(ValueSymbol other)
            => type.Interfaces.Any(listed => _core.IsSubtype(listed, OwnerOf(other))) && !type.ExplicitMembers.Any(own => ImplementedBy(own).Contains(other));
    }

    /// <summary>
    /// Gets whether <c>Any</c> has a public method with the name and parameters of <paramref name="method"/>.
    /// </summary>
    private bool HasSignatureOfAny(FunctionSymbol method)
        => _core.MethodsOfAny.Any(ofAny => ofAny.Name == method.Name && HaveSameDotNetSignature(ofAny, method));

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
        ImmutableArray<FunctionSymbol> inherited = [.. InheritedMethodsOf(type, method.Name), .. InterfaceMembersOf(type, method.Name).OfType<FunctionSymbol>()];

        // It cannot be declared like a .NET one with a 'ref' parameter, a type parameter or the like.
        var alike = inherited.Where(other => other.Parameters.Count == method.Parameters.Count).ToLookup(static other => DeclarationObstacleOf(other) is null);
        if (!alike[true].Any()
            && alike[false].FirstOrDefault(static other => other is MetadataMethod { IsVirtual: true, IsFinal: false, IsStatic: false }) is { } undeclarable)
        {
            HeldErrorsOf(method).Report(DiagnosticDescriptors.Binder.CannotOverride, span, OwnerNameOf(undeclarable, type), method.Name, DeclarationObstacleOf(undeclarable)!);
            return;
        }

        // The one that differs only in null is meant, also if it cannot be overridden.
        var meant = FindInheritedInDotNet(method, type);
        if (meant is MetadataFunction && TakesMoreNulls(meant, method) && FindReasonNotToOverride(meant) is { } reason)
        {
            HeldErrorsOf(method).Report(
                DiagnosticDescriptors.Binder.CannotOverride, span, NotesOnMemberLikeOfAny(method, meant, span), OwnerNameOf(meant, type), method.Name, reason);
            return;
        }

        var closest = inherited.FirstOrDefault(other => other == meant || HasSameTypesButForNull(other))
            ?? inherited.MinBy(other => (
                IsStatic(other) ? 1 : 0,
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
            => !IsStatic(inherited) && !IsGeneric(inherited) && HaveSameSignature(inherited, method, static type => type.NonNullable);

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
        if (!IsCheckedOnceInferred(overridden))
            return isInferred || CheckOverrideType(member, TypeOf(member), overridden, _diagnostics);

        _overridesOfInferred.Add(member, overridden);
        return true;
    }

    /// <summary>
    /// Gets whether the type of <paramref name="overridden"/> is inferred, or that of a member which it overrides or implements, so
    /// that whether it fits is not known at first.
    /// </summary>
    private bool IsCheckedOnceInferred(ValueSymbol overridden) => IsTypeInferred(overridden) || _overridesOfInferred.ContainsKey(overridden);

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
    /// same type fits. If the name <see cref="IsUnchecked"/>, nothing is reported, but the name fails all the same, so that the
    /// uses of the member report nothing either.
    /// </summary>
    private bool CheckOverrideType(ValueSymbol member, TypeSymbol actual, ValueSymbol overridden, DiagnosticBag diagnostics)
    {
        if (DeclaringTypeOfMember(member) is not { } type)
            throw new UnreachableException($"'{member.Name}' overrides nothing.");

        var expected = TypeOf(overridden);
        var property = member as PropertySymbol;
        var hasSetter = property is { HasSetter: true } || HasSetter(overridden);
        if (actual == expected
            || actual == TypeSymbol.Error
            || expected == TypeSymbol.Error
            || !hasSetter && IsSubtypeForOverride(actual, expected))
        {
            return true;
        }

        // Until all members are declared, the other checks of the type go on (see BindOverrides).
        var isUnchecked = IsUnchecked(type, NameOf(member));
        if (_areAllDeclared)
            DeclareFailedMember(type, NameOf(member));
        if (isUnchecked)
            return false;

        // The annotation helps only where it makes the value of the body or initializer fit. A body in braces needs one in any case.
        var value = member switch
        {
            FunctionSymbol { IsReturnTypeInferred: true } method => _boundFunctions.GetValueOrDefault(method) is { } inferred ? ReturnedValueOf(inferred) : null,
            PropertySymbol { IsTypeInferred: true } initialized => _boundInitializers.GetValueOrDefault(initialized),
            _ => null,
        };
        var withoutReturnType = member is FunctionSymbol declared && LacksReturnType(declared) ? declared : null;
        if (withoutReturnType is not null)
            _overridesWithoutReturnType.Add(withoutReturnType);

        var syntax = member is FunctionSymbol function ? function.Declaration?.ReturnType : property?.TypeSyntax;
        if ((syntax?.Span ?? DeclaredAtOf(member)) is not { } span)
            throw new UnreachableException($"'{member.Name}' overrides nothing.");

        var owner = NamedOwnerOf(overridden);
        var names = new TypeNames([actual, expected, owner]);
        var notes = NotesAt(DeclaredAtOf(overridden), names.Of(owner), overridden.Name);
        if (hasSetter)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.OverridePropertyTypeMismatch, span, notes, overridden.Name, InCode(expected, _bodyScopes[type]), names.Of(owner));
            return false;
        }

        if ((withoutReturnType is not null || value is not null && CanConvert(value, expected)) && FindInCode(expected, _bodyScopes[type]) is { } written)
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
    /// Gets whether a member of type <paramref name="actual"/> can override one of the supertype <paramref name="expected"/>
    /// (rule 4.9.1): a value of it is already one of the other, without boxing or a <c>Nullable</c>. A struct that
    /// <see cref="ListsClass"/> may be meant to be a class.
    /// </summary>
    private bool IsSubtypeForOverride(TypeSymbol actual, TypeSymbol expected)
        => actual.HasValue && (!actual.IsValueType || ListsClass(actual.NonNullable)) && (IsSubtypeWithNull(actual, expected) || MayDeriveFrom(actual, expected));

    /// <summary>
    /// Infers the types of the overridden and implemented members before those that override or implement them, and compares
    /// them, so that one that does not fit is reported before it is used, unless the body or initializer of the one uses the other.
    /// </summary>
    private void InferOverriddenTypes()
    {
        foreach (var (member, overridden) in _overridesOfInferred)
        {
            if (overridden is not null)
                _ = TypeOf(overridden);
            foreach (var implemented in ImplementedBy(member))
                _ = TypeOf(implemented);
            _ = TypeOf(member);
            TryCheckOverridesUpTo(member);
        }
    }

    /// <summary>
    /// Compares the type of <paramref name="member"/> with that of the member it overrides, if that was put off
    /// until now, and before that the types of those in its base classes, so that it is known which of them fit.
    /// </summary>
    /// <returns>Whether every type that this needs is known.</returns>
    private bool TryCheckOverridesUpTo(ValueSymbol member)
    {
        Stack<(ValueSymbol Member, ValueSymbol? Overridden)> pending = [];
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
            if (overridden is null || CheckOverrideType(current, TypeOf(current), overridden, _programDiagnostics))
                FitsImplemented(current, TypeOf(current), _programDiagnostics);
        }

        return true;
    }

    /// <summary>
    /// Checks that <paramref name="type"/>, unless it is <c>abstract</c>, overrides every abstract member that it
    /// inherits from its base classes and interfaces, or reports those that it leaves out (rules 4.10 and 4.24). A base
    /// class that is not <c>abstract</c> itself has been checked, and so have the .NET members that Silk cannot declare
    /// (see <see cref="CheckRequiredDotNetMembers"/>).
    /// </summary>
    private void CheckAbstractMembers(DeclaredTypeSymbol type)
    {
        if (type is ClassSymbol { MayBeAbstract: true } or { HasUnknownSupertypes: true })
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
        Stack<IEnumerable<ValueSymbol>> missing = [];
        var outermost = type as ClassSymbol;
        for (var current = BaseClassOf(type); current is { IsAbstract: true }; current = current.BaseType as ClassSymbol)
        {
            missing.Push([.. AbstractMembersOf(current).Where(member => !overridden.Contains(member) && !MayMeanFailedMember(type, member.Name))]);
            overridden.UnionWith(MembersOverriddenBy(current));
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
            missing.Push([.. ofDotNet.Where(member => !overridden.Contains(member) && !MayMeanFailedMember(type, member.Name) && LacksDotNetMember(type, member)
                && (IsLeftOut(member) || !overridden.Any(other => IsLeftOut(other) && IsLike(other, member))))]);
        }

        ValueSymbol[] symbols =
        [
            .. missing.SelectMany(static level => level),
            .. FindMissingLikeLeftOut(type).Where(member => !MayMeanFailedMember(type, member.Name)),
            .. ReportNotPublic(type, [.. ofInterfaces]),
        ];
        foreach (var together in symbols.ToLookup(member => unlisted.GetValueOrDefault(member).Interface))
            ReportNotImplemented(type, [.. together], together.Key, [.. unlisted.Where(other => together.Contains(other.Key)).Select(static other => other.Value.Own).Distinct()]);

        static IEnumerable<ValueSymbol> MembersOverriddenBy(DeclaredTypeSymbol declaring)
            => declaring.Methods.Concat<ValueSymbol>(declaring.Properties).Select(OverriddenBy).OfType<ValueSymbol>();
    }

    /// <summary>
    /// Reports that <paramref name="type"/> does not implement <paramref name="missing"/>, and if <paramref name="toList"/> is
    /// not <see langword="null"/>, that <paramref name="implementing"/>, members of the type, would do so if it listed that
    /// interface. That these override nothing is not reported apart then.
    /// </summary>
    private void ReportNotImplemented(DeclaredTypeSymbol type, ValueSymbol[] missing, string? toList, ValueSymbol[] implementing)
        => ReportNotImplemented(type, missing, type.Declaration.Name.Span, notes: null, toList, implementing);

    /// <summary>
    /// Reports at <paramref name="reported"/> what the other overload does, with <paramref name="notes"/> if there are any, and otherwise
    /// with those that say why null keeps an inherited member from implementing one of <paramref name="missing"/>.
    /// </summary>
    private void ReportNotImplemented(DeclaredTypeSymbol type, ValueSymbol[] missing, TextSpan reported, ImmutableArray<DiagnosticNote>? notes, string? toList, ValueSymbol[] implementing)
    {
        _undecidedMembers.UnionWith(missing.Select(member => (type, member.Name)));
        if (type is ClassSymbol @class)
            _classesThatLeaveOutMembers.Add(@class);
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
            reported,
            notes ?? [.. missing.Select(member => NoteOnNull(member) ?? (toList is null ? NoteOnUnlike(type, member) : null)).OfType<DiagnosticNote>()],
            type.Name,
            Enumerate(missing.Select(member => $"{SignatureOf(member)}{(TypeOf(member) == TypeSymbol.Unit ? "" : $": {names.Of(TypeOf(member))}")}")),
            advice);
        foreach (var member in implementing)
            _overridesOfNothing.Remove(member);

        // A member of .NET would implement this one, but a member of Silk overrides one of the two.
        DiagnosticNote? NoteOnNull(ValueSymbol member)
        {
            foreach (var slot in member.ContainingType is { IsInterface: true } ? SlotsOf(member).OfType<MetadataMethod>() : [])
            {
                if ((type as ClassSymbol)?.DotNetBaseClass?.FindMatchFor(slot) is not { } match
                    || FindRunningFor(type, match, slot) is var running && !RefusesNull(running, slot) && !MayReturnNullUnlike(running, slot)
                    || AdviceToImplementExplicitly(type, member, "the member", ParametersOrTypeInCode(member, type)) is not { } advice)
                {
                    continue;
                }

                return new DiagnosticNote(running.DeclaredAt ?? type.Declaration.Name.Span, $"{DescribeUnlike(running, slot, new TypeNames([.. TypesIn(running), .. TypesIn(slot)]))}; {advice}");
            }

            // An explicit implementation of C#, or a member that another one hides.
            if (ClosestOutsideSilk(type) is { } dotNet
                && SlotsOf(member).OfType<MetadataMethod>().FirstOrDefault(slot => slot.IsNeverNull
                    && dotNet.Implements(slot)
                    && FindOverridingInSilk(type, slot) is { } overriding
                    && dotNet.FindDifferingInNull(slot, overriding, isNeverNull: true) is { } differing
                    && dotNet.MayReturnNullUnlike(differing, slot)) is { } implemented
                && AdviceToImplementExplicitly(type, member, "the member", ParametersOrTypeInCode(member, type)) is { } way)
            {
                var classNames = new TypeNames([dotNet, implemented.DeclaringType]);
                var (kind, verb) = member is FunctionSymbol ? ("method", "return") : ("property", "be");
                return new DiagnosticNote(
                    type.Declaration.Name.Span,
                    $"'{classNames.Of(dotNet)}' implements '{classNames.Of(implemented.DeclaringType)}.{member.Name}' with a {kind} that may {verb} null; {way}");
            }

            return null;
        }

        string SignatureOf(ValueSymbol member)
            => $"{names.Of(OwnerOf(member))}.{member.Name}{(member is FunctionSymbol method ? ParameterTypes(method, names) : "")}";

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
    private DiagnosticNote? NoteOnUnlike(DeclaredTypeSymbol type, ValueSymbol missing)
    {
        if (missing.ContainingType is not { IsInterface: true })
            return null;

        var method = missing as FunctionSymbol;
        // One marked 'override' is that of another member.
        var declared = method is null ? null : FindUnlike(type.Methods.Where(own => !IsMarkedOverride(own) && own.Name == missing.Name && HaveSameSignature(own, method, WithoutAnyNull)));
        if ((declared is null ? (type as ClassSymbol)?.BaseSpecifier?.Type.Span : DeclaredAtOf(declared)) is not { } span)
            return null;

        var inherited = method is null
            ? InheritedPropertiesOf(type, missing.Name)
            : InheritedMethodsOf(type, missing.Name).Where(own => !IsGeneric(own) && HaveSameSignature(own, method, WithoutAnyNull)).AsEnumerable<ValueSymbol>();
        if ((declared ?? FindUnlike(inherited)) is not { } found
            || HasSetter(missing) && !HasSetter(found))
        {
            return null;
        }

        var (actual, expected) = (TypeOf(found), TypeOf(missing));
        var names = new TypeNames([OwnerOf(found), actual, .. found is FunctionSymbol { Parameters: var own } ? own.Select(static parameter => parameter.Type) : []]);
        List<string> differences = [];
        if (found is FunctionSymbol { Parameters: var parameters })
        {
            string[] taken = [.. parameters.Zip(method!.Parameters)
                .Where(static pair => pair.First.Type != pair.Second.Type)
                .Select(pair => $"'{names.Of(pair.First.Type)}' for '{pair.First.Name}'")];
            if (taken is not [])
                differences.Add($"takes {string.Join(" and ", taken)}");
        }

        if (actual != expected && (HasSetter(missing) || !IsSubtypeForOverride(actual, expected)))
            differences.Add($"{(method is null ? "is of type" : "returns")} '{names.Of(actual)}'");
        return differences is [] ? null : new(span, $"'{names.Of(OwnerOf(found))}.{found.Name}' {string.Join(" and ", differences)}");

        ValueSymbol? FindUnlike(IEnumerable<ValueSymbol> members)
            => members.FirstOrDefault(member => IsPublicInstanceMember(member) && !IsAbstract(member) && WithoutAnyNull(TypeOf(member)) == WithoutAnyNull(TypeOf(missing)));

        static TypeSymbol WithoutAnyNull(TypeSymbol compared) => WithoutNulls(compared.NonNullable);
    }

    /// <summary>
    /// Gets the abstract members of <paramref name="type"/>, which its subtypes must supply, in source order.
    /// </summary>
    private static IEnumerable<ValueSymbol> AbstractMembersOf(ClassSymbol type)
        => type.Methods.Concat<ValueSymbol>(type.Properties)
            .Where(static member => VisibilityOf(member) != Visibility.Private && IsAbstract(member))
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
