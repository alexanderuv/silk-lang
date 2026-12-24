using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The methods that those of a class override, and the abstract ones that it leaves out (rules 4.8 to 4.9.6 and 4.24).
/// </summary>
internal sealed partial class Binder
{
    private const string OverrideOfDotNetMethod = "Overriding a method of a .NET class";

    // The methods of each class in source order, with whether their names are free. What they override is
    // known only once every class has its methods.
    private readonly Dictionary<ClassSymbol, List<(MethodSymbol Method, bool IsNameFree)>> _methodsOfClasses = [];
    // The overrides whose return types are inferred, each with the method it overrides.
    private readonly Dictionary<FunctionSymbol, FunctionSymbol> _overrides = [];
    // The overrides of a method whose own return type is inferred, and those further down that override them, base
    // classes first. The types are compared as soon as all of them are known, at the latest once every body is bound,
    // because the body of either method may use the other.
    private readonly OrderedDictionary<FunctionSymbol, FunctionSymbol> _overridesOfInferred = [];
    // Those of them that have been compared.
    private readonly HashSet<FunctionSymbol> _checkedOverridesOfInferred = [];
    // The overrides whose return types do not fit, which has been reported.
    private readonly HashSet<FunctionSymbol> _overridesWithWrongTypes = [];

    /// <summary>
    /// Finds what the methods of every class override, and adds them to their classes, once the methods of all
    /// classes are declared. A base class comes before its subclasses, because an override can have its visibility
    /// from there (rule 4.9.2).
    /// </summary>
    private void BindOverrides()
    {
        HashSet<ClassSymbol> bound = [];
        foreach (var type in _classesAndStructs.OfType<ClassSymbol>())
        {
            Stack<ClassSymbol> pending = [];
            for (var current = type; current is not null && bound.Add(current); current = current.BaseType as ClassSymbol)
                pending.Push(current);

            foreach (var current in pending)
            {
                foreach (var (method, isNameFree) in _methodsOfClasses.GetValueOrDefault(current, []))
                    BindOverride(method, isNameFree, current);
                CheckHiddenMembers(current);
                DeclareMethodsOfAny(current);
                CheckAbstractMethods(current);
            }
        }
    }

    /// <summary>
    /// Finds what <paramref name="method"/> overrides, and adds it to <paramref name="type"/>, its class.
    /// </summary>
    private void BindOverride(MethodSymbol method, bool isNameFree, ClassSymbol type)
    {
        var isValid = isNameFree && CheckOverride(method, type);
        if (method.IsOverride)
            CheckShownTypes(method, DeclarationOf(method));

        // Whether a call means this method or the one that every class has is not known.
        if (HidesMethodOfAny(method) || !isValid && HasSignatureOfAny(method))
            DeclareFailedMember(type, method.Name);
        else
            type.AddMethod(method, replaced: null);
    }

    /// <summary>
    /// Checks that <paramref name="method"/>, one of the class <paramref name="type"/>, is marked <c>override</c>
    /// exactly when a base class has a method that it overrides, and that it can and fits, or reports why not.
    /// </summary>
    /// <returns>Whether nothing is reported. An inferred return type is checked when it is inferred.</returns>
    private bool CheckOverride(MethodSymbol method, ClassSymbol type)
    {
        var declaration = DeclarationOf(method);
        var span = declaration.Name.Span;
        var overridden = InheritedMethodsOf(type, method.Name).FirstOrDefault(inherited => HasParametersOf(inherited, method, type));
        if (!method.IsOverride)
        {
            if (HidesMethodOfAny(method))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, method.Name, "method", TypeSymbol.Any.Name);
                return false;
            }

            if (overridden is null || FindReasonNotToOverride(overridden) is not null)
                return !ReportHiddenMember(type, method, span);

            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingOverride, span, NotesAt(overridden, type), method.Name, OwnerNameOf(overridden, type));
            if (CanOverrideNow(overridden))
                method.Override(overridden);
            return false;
        }

        if (method.Parameters.Any(static parameter => parameter.Type == TypeSymbol.Error)
            || overridden is null or MetadataMethod && MayInheritUnknownMember(type, method.Name, isStatic: false) && !HasSignatureOfOverridableMethodOfAny(method))
        {
            return true;
        }

        if (overridden is null)
        {
            ReportOverrideOfNothing(method, span);
            return false;
        }

        if (overridden is not MethodSymbol { MayBeAbstract: true } && FindReasonNotToOverride(overridden) is { } reason)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotOverride, span, NotesAt(overridden, type), OwnerNameOf(overridden, type), method.Name, reason);
            return false;
        }

        // The defaults are those of the overridden method, whatever the static type of the receiver is.
        var hasDefaults = false;
        foreach (var parameter in declaration.Parameters)
        {
            if (parameter.DefaultValue is not { } value)
                continue;

            hasDefaults = true;
            _diagnostics.Report(DiagnosticDescriptors.Binder.DefaultValueInOverride, value.Span, NotesAt(overridden, type), parameter.Name.Value as string ?? "");
        }

        if (!CanOverrideNow(overridden))
        {
            if (!hasDefaults)
            {
                ReportUnsupported(span, overridden.Name == "Equals" && HasSignatureOfAny(overridden) ? "Overriding 'Equals'" : OverrideOfDotNetMethod);
            }

            return false;
        }

        method.Override(overridden);
        var hasRightVisibility = CheckOverrideVisibility(method, declaration, overridden);
        if (method.IsReturnTypeInferred)
            _overrides.Add(method, overridden);
        if (overridden.IsReturnTypeInferred || _overridesOfInferred.ContainsKey(overridden))
            _overridesOfInferred.Add(method, overridden);
        else if (!method.IsReturnTypeInferred && !CheckOverrideReturnType(method, method.ReturnType, overridden, _diagnostics))
            return false;
        return hasRightVisibility && !hasDefaults;
    }

    /// <summary>
    /// Gets whether <paramref name="inherited"/>, a method that <paramref name="type"/> inherits, has the parameter types
    /// of <paramref name="method"/>, one of that type. Those of a .NET method are compared as the runtime does, since Silk
    /// has no type for some of them, such as one of a generic base class or a <c>Nullable</c>.
    /// </summary>
    private bool HasParametersOf(FunctionSymbol inherited, FunctionSymbol method, DeclaredTypeSymbol type)
    {
        if (inherited is not MetadataMethod dotNet)
            return HaveSameSignature(inherited, method);
        if (IsGeneric(dotNet) || dotNet.Parameters.Count != method.Parameters.Count)
            return false;

        var typeArguments = type is ClassSymbol { DotNetBaseClass: { } extended } ? extended.LookupLevels.TypeArgumentsOf(dotNet.DeclaringType) : [];
        return dotNet.IdentifyParameters(typeArguments).Zip(method.Parameters).Index().All(pair =>
        {
            var (identity, parameter) = pair.Item;
            var other = dotNet.Parameters[pair.Index];
            return parameter.IsVararg == other.IsVararg && parameter.ReferenceKind == other.ReferenceKind && identity == IdentityOf(parameter);
        });

        // A type that the program declares is not that of a .NET parameter.
        string? IdentityOf(ParameterSymbol parameter)
            => parameter.Type is PrimitiveTypeSymbol or MetadataTypeSymbol && NamedTypeOf(parameter.Type).Definition is { } definition
                ? $"{TypeIdentityProvider.IdentityOf(definition)}{(parameter.IsVararg ? "[]" : "")}{(parameter.ReferenceKind == ReferenceKind.Ref ? "&" : "")}"
                : null;
    }

    /// <summary>
    /// Gets the methods <paramref name="name"/> that <paramref name="type"/> inherits, from the closest base class out,
    /// without those that it cannot use (see <see cref="IsInheritedMethod"/>). The .NET ones that a subclass in another
    /// assembly cannot use are not among them either.
    /// </summary>
    private IEnumerable<FunctionSymbol> InheritedMethodsOf(DeclaredTypeSymbol type, string name)
    {
        var bases = HierarchyOf(NamedTypeOf(type)).Skip(1);
        // A .NET class is there with those that it extends itself.
        if (type is not ClassSymbol { DotNetBaseClass: not null })
            bases = bases.Append(NamedTypeOf(TypeSymbol.Any));

        return bases.SelectMany(declaring => declaring.Type is DeclaredTypeSymbol declared
            ? declared.Methods.Where(method => method.Name == name && IsInheritedMethod(method, type))
            : declaring.Levels
                .SelectMany(static level => level)
                .SelectMany(static owner => owner.Methods.Concat(owner.ProtectedMethods))
                .Where(method => IsNamed(method, name))
                .AsEnumerable<FunctionSymbol>());
    }

    /// <summary>
    /// Gets why no class can override <paramref name="inherited"/> (rules 4.8 and 4.9.6), or <see langword="null"/> if one can.
    /// </summary>
    private static string? FindReasonNotToOverride(FunctionSymbol inherited) => inherited switch
    {
        MethodSymbol { CanBeOverridden: true } => null,
        MethodSymbol { IsFinal: true } => "it is marked 'final'",
        MethodSymbol => "it is not 'open'",
        MetadataMethod { Name: "Finalize", Parameters: [], IsVirtual: true } => "Silk does not support finalizers",
        MetadataMethod { IsVirtual: true, IsFinal: false } => null,
        MetadataMethod { IsFinal: true, IsOverride: true } => "it is marked 'final'",
        _ => "it is not virtual in .NET",
    };

    /// <summary>
    /// Gets whether overriding <paramref name="inherited"/>, which rule 4.8 allows, is supported already: a method of the
    /// program, or one of <c>Any</c> but <c>Equals</c>, also where a .NET base class overrides that.
    /// </summary>
    private bool CanOverrideNow(FunctionSymbol inherited) => inherited switch
    {
        MethodSymbol => true,
        MetadataMethod { Name: "Equals" } => false,
        MetadataMethod method => method.DeclaringType == _core.Object || method.IsOverride && HasSignatureOfAny(method),
        _ => false,
    };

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
        var type = method.DeclaringType;
        ImmutableArray<FunctionSymbol> inherited = [.. InheritedMethodsOf(type, method.Name)];

        // One with a parameter type that has been reported may be the one that this is meant to override.
        if (inherited.Any(static other => other is MethodSymbol && other.Parameters.Any(static parameter => parameter.Type == TypeSymbol.Error)))
            return;

        // So may a 'private' one that is 'open' or 'abstract', which has been reported.
        var bases = HierarchyOf(NamedTypeOf(type)).Skip(1);
        if (bases.Select(static declaring => declaring.Type)
            .OfType<ClassSymbol>()
            .SelectMany(static declaring => declaring.Methods)
            .Any(hidden => hidden.Name == method.Name && hidden.Visibility == Visibility.Private && (hidden.IsOpen || hidden.IsAbstract)))
        {
            return;
        }

        var overridable = inherited.Where(static other => FindReasonNotToOverride(other) is null);
        if ((overridable.FirstOrDefault(static other => !HasObstacle(other)) ?? overridable.FirstOrDefault() ?? inherited.FirstOrDefault()) is { } closest)
        {
            // Silk may have no name for a type in its parameters, so the two may look the same.
            if (!HasObstacle(closest))
            {
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.OverridesNoSignature,
                    span,
                    NotesAt(closest, type),
                    SignatureInItsType(method),
                    OwnerNameOf(closest, type),
                    SignatureInItsType(closest));
            }
            else if (FindReasonNotToOverride(closest) is { } reason)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotOverride, span, OwnerNameOf(closest, type), method.Name, reason);
            }
            else
            {
                ReportUnsupported(span, OverrideOfDotNetMethod);
            }

            return;
        }

        // No method of the name is inherited, so only a member of another kind can be hidden.
        if (ReportHiddenMember(type, method, span))
            return;

        if (bases.Select(declaring => FindHiddenVisibility(declaring, method.Name, _memberScopes[type]))
            .FirstOrDefault(static hidden => hidden is not null) is { } visibility)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, method.Name, visibility);
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.OverridesNoMember, span, method.Name, type.Name);
        }

        static bool HasObstacle(FunctionSymbol inherited) => inherited is MetadataMethod { Obstacle: not null };
    }

    /// <summary>
    /// Checks that a visibility that <paramref name="declaration"/>, that of <paramref name="method"/>, gives it is that of
    /// <paramref name="overridden"/>, or reports that it is not (rule 4.9.2). Several modifiers, and <c>protected</c> in
    /// a struct, have been reported.
    /// </summary>
    private bool CheckOverrideVisibility(MethodSymbol method, FunctionDeclaration declaration, FunctionSymbol overridden)
    {
        var type = method.DeclaringType;
        if (Visibility.FindModifier(declaration.Modifiers, type) is not { } modifier || modifier.Kind.Visibility == overridden.Visibility)
            return true;

        _diagnostics.Report(
            DiagnosticDescriptors.Binder.OverrideVisibilityMismatch,
            modifier.Span,
            NotesAt(overridden, type),
            method.Name,
            overridden.Visibility.Keyword,
            OwnerNameOf(overridden, type));
        return false;
    }

    /// <summary>
    /// Checks that <paramref name="returnType"/>, written in the declaration of <paramref name="method"/> or inferred
    /// from its body, is that of <paramref name="overridden"/> or a reference type that is a subtype of it (rule
    /// 4.9.1), or reports to <paramref name="diagnostics"/> that it is not. If the type of <paramref name="overridden"/>
    /// does not fit itself, the closest one that does counts.
    /// </summary>
    private bool CheckOverrideReturnType(FunctionSymbol method, TypeSymbol returnType, FunctionSymbol overridden, DiagnosticBag diagnostics)
    {
        while (_overridesWithWrongTypes.Contains(overridden) && overridden is MethodSymbol { Overridden: { } next })
            overridden = next;

        var expected = overridden.ReturnType;
        if (returnType == expected
            || returnType == TypeSymbol.Error
            || expected == TypeSymbol.Error
            || returnType is { HasValue: true, IsValueType: false } && (_core.IsSubtype(returnType, expected) || MayDeriveFrom(returnType, expected)))
        {
            return true;
        }

        // The annotation helps only where it makes the value of the body fit.
        var fitsWithAnnotation = method.IsReturnTypeInferred
            && _boundFunctions.GetValueOrDefault(method)?.Body?.Statements is [BoundExpressionStatement { Expression: BoundReturnExpression { Value: { } value } }]
            && CanConvert(value, expected);

        _overridesWithWrongTypes.Add(method);
        // The generated methods of a struct stand for those of 'Any' that they override.
        var type = method.EnclosingType ?? throw new UnreachableException($"The function '{method.Name}' overrides nothing.");
        var owner = type is StructSymbol ? TypeSymbol.Any : DeclaringTypeOf(overridden).Single();
        var names = new TypeNames([returnType, expected, owner]);
        var declaration = DeclarationOf(method);
        diagnostics.Report(
            fitsWithAnnotation ? DiagnosticDescriptors.Binder.OverrideInferredReturnTypeMismatch : DiagnosticDescriptors.Binder.OverrideReturnTypeMismatch,
            declaration.ReturnType?.Span ?? declaration.Name.Span,
            NotesAt(overridden, type),
            overridden.Name,
            names.Of(returnType),
            names.Of(owner),
            names.Of(expected));
        return false;
    }

    /// <summary>
    /// Infers the return types of the overridden methods before those of their overrides, so that an override that does
    /// not fit is reported before its type is used, unless the body of the one uses the other.
    /// </summary>
    private void InferOverriddenReturnTypes()
    {
        foreach (var (method, overridden) in _overridesOfInferred)
            _ = (overridden.ReturnType, method.ReturnType);
    }

    /// <summary>
    /// Compares the return types of the overrides that could not be compared before every body was bound.
    /// </summary>
    private void CheckOverridesOfInferred()
    {
        foreach (var method in _overridesOfInferred.Keys)
            TryCheckOverridesUpTo(method);
    }

    /// <summary>
    /// Compares the return type of <paramref name="method"/> with that of the method it overrides, if that was put off
    /// until now, and before that the types of those in its base classes, so that it is known which of them fit.
    /// </summary>
    /// <returns>Whether every type that this needs is known.</returns>
    private bool TryCheckOverridesUpTo(FunctionSymbol method)
    {
        Stack<(FunctionSymbol Method, FunctionSymbol Overridden)> pending = [];
        for (var current = method; ;)
        {
            if (!current.IsReturnTypeKnown)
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
            CheckOverrideReturnType(current, current.ReturnType, overridden, _programDiagnostics);
        }

        return true;
    }

    /// <summary>
    /// Checks that <paramref name="type"/>, unless it is <c>abstract</c>, overrides every abstract method that it
    /// inherits from the classes of the program, or reports those that it leaves out (rule 4.24). A base class that
    /// is not <c>abstract</c> itself has been checked, and so have the abstract members of .NET classes. A method with
    /// an error in its own types is not mentioned.
    /// </summary>
    private void CheckAbstractMethods(ClassSymbol type)
    {
        if (type.IsAbstract || type.HasUnknownSupertypes)
            return;

        HashSet<FunctionSymbol> overridden = [.. type.Methods.Select(static method => method.Overridden).OfType<FunctionSymbol>()];
        // The names of the methods that were meant to override something, which has been reported.
        HashSet<string> failed = [.. NamesOfFailedOverrides(type)];
        Stack<IEnumerable<MethodSymbol>> missing = [];
        for (var current = type.BaseType as ClassSymbol; current is { IsAbstract: true }; current = current.BaseType as ClassSymbol)
        {
            missing.Push([.. current.Methods.Where(method
                => method is { IsAbstract: true, IsReturnTypeInferred: false }
                    && method.Visibility != Visibility.Private
                    && method.ReturnType != TypeSymbol.Error
                    && method.Parameters.All(static parameter => parameter.Type != TypeSymbol.Error)
                    && !overridden.Contains(method)
                    && !failed.Contains(method.Name))]);
            overridden.UnionWith(current.Methods.Select(static method => method.Overridden).OfType<FunctionSymbol>());
            failed.UnionWith(NamesOfFailedOverrides(current));
        }

        MethodSymbol[] methods = [.. missing.SelectMany(static level => level)];
        if (methods.Length == 0)
            return;

        var names = new TypeNames([type, .. methods.SelectMany(static method => TypesIn(method).Append(method.ReturnType))]);
        string[] members = [.. methods.Select(method
            => $"'{names.Of(method.DeclaringType)}.{method.Name}{ParameterTypes(method, names)}{(method.ReturnType == TypeSymbol.Unit ? "" : $": {names.Of(method.ReturnType)}")}'")];
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.MembersNotImplemented,
            type.Declaration.Name.Span,
            type.Name,
            members is [.. var others, var last] && others.Length > 0 ? $"{string.Join(", ", others)} and {last}" : members[0]);

        IEnumerable<string> NamesOfFailedOverrides(ClassSymbol declaring)
            => declaring.Methods
                .Where(static method => method is { IsOverride: true, Overridden: null })
                .Select(static method => method.Name)
                .Concat(declaring.Declaration.Members.SelectMany(member => NamesOf(member, static _ => false)).Where(name => HasFailedMember(declaring, name)));
    }

    /// <summary>
    /// Gets a note at the declaration of <paramref name="member"/>, a method that <paramref name="type"/> inherits, or
    /// none if the program does not declare it.
    /// </summary>
    private static ImmutableArray<DiagnosticNote> NotesAt(FunctionSymbol member, DeclaredTypeSymbol type)
        => NotesAt(member.DeclaredAt, OwnerNameOf(member, type), member.Name);

    private static ImmutableArray<DiagnosticNote> NotesAt(TextSpan? declaredAt, string owner, string name)
        => declaredAt is { } span ? [new DiagnosticNote(span, $"'{owner}.{name}' is declared here")] : [];

    /// <summary>
    /// Gets the name of the type that declares <paramref name="member"/>, in a message about <paramref name="type"/>, which inherits it.
    /// </summary>
    private static string OwnerNameOf(FunctionSymbol member, DeclaredTypeSymbol type)
        => type is StructSymbol ? TypeSymbol.Any.Name : TypeNames.Of(type, DeclaringTypeOf(member).Single()).Second;
}
