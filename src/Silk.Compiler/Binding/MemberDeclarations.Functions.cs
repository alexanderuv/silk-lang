using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberChecks;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityChecks;

namespace Silk.Compiler.Binding;

/// <summary>
/// The functions at the top level, the methods and the constructors.
/// </summary>
internal sealed partial class MemberDeclarations
{
    private readonly List<FunctionSymbol> _declaredFunctions = [];

    // The methods and functions named like the setter of a property whose type is inferred, which is
    // known only once every declaration is.
    private readonly List<(FunctionSymbol Function, PropertySymbol Property)> _possibleSetterClashes = [];

    // The functions and constructors that have the name and signature of another one, and those others.
    private readonly HashSet<FunctionSymbol> _duplicates = [];

    /// <summary>Gets the declared methods and top-level functions, in the order in which they are emitted.</summary>
    public IReadOnlyList<FunctionSymbol> Functions => _declaredFunctions;

    /// <summary>Gets whether <paramref name="function"/> has the name and signature of another one, which has been reported.</summary>
    public bool IsDuplicate(FunctionSymbol function) => _duplicates.Contains(function);

    /// <summary>
    /// Declares a method of <paramref name="type"/>, or a function at the top level, or reports why its name is taken. Its body is
    /// bound later, once every declaration is known.
    /// </summary>
    private void DeclareFunction(FunctionDeclaration declaration, DeclaredTypeSymbol? type)
    {
        ExplicitTarget? explicitTarget = null;
        if (declaration.ExplicitInterface is { } explicitInterface && type is not null)
        {
            explicitTarget = BindExplicitInterface(explicitInterface, declaration.Name, declaration.Modifiers, "An extension function", type);
            if (explicitTarget is null)
                return;
        }

        var modifiers = modifierChecks.Check(diagnostics, declaration.Modifiers, DeclarationKind.Method, type, declaration.Name, explicitTarget?.Name);
        // A generic method has been reported with the members that are not supported.
        if (declaration.TypeParameters is { } typeParameters)
        {
            ReportUnsupported(typeParameters.Span, "A generic function");
            return;
        }

        foreach (var constraint in declaration.Constraints)
            ReportUnsupported(constraint.Span, type is null ? "A constraint on a function" : "A constraint on a method");

        var function = BindSignature(declaration, type, explicitTarget?.Name);
        if (explicitTarget is { } target)
        {
            _declaredFunctions.Add(function);
            checks.AddExplicitMember(type!, function, target);
            return;
        }

        var span = declaration.Name.Span;
        // An 'abstract' that is wrong itself has been reported.
        if (function.IsAbstract && declaration.Body is not null && modifiers.Find(static modifier => modifier.Kind == ModifierKind.Abstract) is { } @abstract)
            diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberWithPart, @abstract.Span, function.Name, "a body");
        if (function.Name == type?.Name)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, span, type.Name);
            return;
        }

        var isNameFree = false;
        if (IsNameOfEarlierType(declaration.Name, type))
            diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, function.Name);
        else
            isNameFree = IsNameFree(function, span);

        // One whose name is taken can still be called, so that its uses report nothing more. That it is also like an earlier
        // one is not reported.
        if (!isNameFree && FindDuplicate(function) is not null || !TryDeclareFunction(function, declaration))
            return;

        _declaredFunctions.Add(function);
        if (function is not MethodSymbol method)
            return;
        if (type is InterfaceSymbol)
            BindInterfaceMethod(method, declaration, isNameFree);
        // What it overrides is known only once the base classes and interfaces have their methods.
        else
            checks.AddMethod(method);
    }

    /// <summary>
    /// Declares a generic function, which has been reported, by its name alone, so that its uses report
    /// nothing more. A type or another value of the name keeps its meaning, except in a call.
    /// </summary>
    private void DeclareGenericFunction(FunctionDeclaration declaration)
    {
        var name = declaration.Name.Value as string ?? "";
        topLevelScope.AddFailedFunction(name);
        if (types.LookUpType(name, topLevelScope) is null)
            topLevelScope.TryDeclareValue(VariableSymbol.OfFailedDeclaration(name));
    }

    /// <summary>
    /// Declares the additional constructor <paramref name="syntax"/> of <paramref name="type"/>, or
    /// reports that an earlier one, the primary one included, has the same parameter types.
    /// </summary>
    private void DeclareConstructor(ConstructorDeclaration syntax, DeclaredTypeSymbol type)
    {
        modifierChecks.Check(diagnostics, syntax.Modifiers, DeclarationKind.Constructor, type);
        var parameters = BindParameters(syntax.Parameters, types.BodyOf(type));
        var constructor = new ConstructorSymbol(type, parameters, [.. parameters.Select(static _ => (PropertySymbol?)null)], syntax);
        CheckShownTypes(diagnostics, unknown, constructor, syntax.Modifiers, syntax.Parameters.Select(static parameter => parameter.Type), returnType: null);
        if (FindDuplicate(constructor) is { } earlier)
        {
            ReportDuplicateOverload(constructor, earlier);
            return;
        }

        type.AddConstructor(constructor);
    }

    /// <summary>
    /// Adds <paramref name="method"/> to its interface, and reports what is wrong with it there. What it overrides is found
    /// once every interface has its members (see <see cref="MemberChecks.CheckInterfaces"/>).
    /// </summary>
    private void BindInterfaceMethod(MethodSymbol method, FunctionDeclaration declaration, bool isNameFree)
    {
        var type = method.DeclaringType;
        CheckPrivateMember(declaration.Modifiers, declaration.Body is not null, declaration.Name.Span);
        if (core.HasSignatureOfAny(method) || core.HidesMethodOfAny(method))
        {
            // The methods of 'Any' are members of every value of the interface, so whether a call means this one is not known.
            if (isNameFree)
                diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, declaration.Name.Span, method.Name, "method", TypeSymbol.Any.Name);
            return;
        }

        type.AddMethod(method, replaced: null);
    }

    /// <summary>
    /// Creates the symbol of a top-level function, or of a method of <paramref name="declaringType"/>,
    /// from the signature in <paramref name="declaration"/>, and reports a missing body. An
    /// <c>abstract</c> method has none; its modifier is reported instead. One of an interface needs none, unless
    /// it implements another explicitly, for which it has <paramref name="explicitName"/>.
    /// </summary>
    private FunctionSymbol BindSignature(FunctionDeclaration declaration, DeclaredTypeSymbol? declaringType, ExplicitName? explicitName = null)
    {
        var name = explicitName?.Name ?? declaration.Name.Value as string ?? "";
        var isAbstractMethod = declaringType is not null && declaration.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Abstract);
        if (declaration.Body is null && !isAbstractMethod && (declaringType is not InterfaceSymbol || explicitName is not null))
        {
            if (declaringType is ClassSymbol && explicitName is null)
                diagnostics.Report(DiagnosticDescriptors.Binder.MethodMissingBody, declaration.Name.Span, name, ModifierAdvice.ToMarkAbstract(declaringType, declaration.Modifiers) is { } advice ? $" or {advice}" : "");
            else
                diagnostics.Report(DiagnosticDescriptors.Binder.MissingBody, declaration.Name.Span, name);
        }

        var scope = types.BodyScopeOf(declaringType);
        var parameters = BindParameters(declaration.Parameters, scope);

        FunctionSymbol function;
        if (declaration is { ReturnType: null, Body: ExpressionFunctionBody })
        {
            // `func F() = expr` infers its return type from expr; block bodies
            // without an annotation return Unit.
            function = FunctionSymbol.WithInferredReturnType(name, parameters, declaration, inferType, declaringType, explicitName);
        }
        else
        {
            var returnType = writtenTypes.BindReturnType(diagnostics, declaration.ReturnType, scope);
            function = declaringType is null
                ? new FunctionSymbol(name, parameters, returnType, declaration: declaration)
                : new MethodSymbol(declaringType, name, parameters, returnType, declaration, explicitName: explicitName);
        }

        DeclareIfTypeUnknown(function);
        // An override has the visibility of what it overrides, which is not known yet (see MemberChecks.BindOverrides).
        if (function is not MethodSymbol { IsMarkedOverride: true })
            CheckShownTypes(diagnostics, unknown, function, declaration);
        return function;
    }

    /// <summary>
    /// Binds a parameter list. A <c>vararg</c> or <c>ref</c> modifier is reported as not yet
    /// supported and recorded on the parameter, which keeps its written type, so that calls
    /// and overloads report no further error caused by it.
    /// </summary>
    private IReadOnlyList<ParameterSymbol> BindParameters(SeparatedList<Parameter> parameters, Scope scope)
    {
        List<ParameterSymbol> result = [];
        HashSet<string> seen = [];
        var ordinal = 0;

        foreach (var param in parameters)
            result.Add(BindParameter(param.Name, param.Type, param.VarargModifier, param.RefModifier, param.DefaultValue is not null, ordinal++, seen, scope));

        return result;
    }

    /// <summary>
    /// Binds a parameter of a function or a constructor, as <see cref="BindParameters"/> does.
    /// </summary>
    /// <param name="nameToken">The parameter's name.</param>
    /// <param name="typeSyntax">Its type.</param>
    /// <param name="varargModifier">Its <c>vararg</c>, or <see langword="null"/>.</param>
    /// <param name="refModifier">Its <c>ref</c>, or <see langword="null"/>.</param>
    /// <param name="hasDefault">Whether it has a default value.</param>
    /// <param name="ordinal">Its position in the list.</param>
    /// <param name="seen">The names of the parameters before it, to which its own is added.</param>
    /// <param name="scope">The scope that its type is written in.</param>
    private ParameterSymbol BindParameter(
        Token nameToken, Syntax.Nodes.Types.TypeSyntax typeSyntax, Modifier? varargModifier, Modifier? refModifier, bool hasDefault, int ordinal, HashSet<string> seen, Scope scope)
    {
        if (varargModifier is not null)
            ReportUnsupported(varargModifier.Span, "A 'vararg' parameter");

        var name = nameToken.Value as string ?? "";
        if (!seen.Add(name))
            diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, nameToken.Span, name);

        if (refModifier is not null)
            ReportUnsupported(refModifier.Span, "A 'ref' parameter");

        return new ParameterSymbol(
            name,
            writtenTypes.BindParameterOrVariableType(diagnostics, typeSyntax, name, scope, DiagnosticDescriptors.Binder.UnitParameter),
            ordinal,
            hasDefault,
            isVararg: varargModifier is not null,
            referenceKind: refModifier is not null ? ReferenceKind.Ref : ReferenceKind.None);
    }

    /// <summary>
    /// Checks that no property beside <paramref name="function"/>, a method or a top-level function that is
    /// named at <paramref name="span"/> and not declared yet, has its name or an accessor with its .NET
    /// name and parameters, or reports it. The properties are declared before the functions, wherever they are in the source.
    /// </summary>
    /// <returns>Whether the function can have the name. If not, it is reported itself; a property after it is reported instead.</returns>
    private bool IsNameFree(FunctionSymbol function, TextSpan span)
    {
        if (FindDeclaredProperty(function.EnclosingType, function.Name) is { } sameName)
        {
            // It is the second of the two that is reported, once for all functions before the property.
            var isFirst = span.Start < sameName.NameSpan.Start;
            if (!isFirst)
                diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, function.Name);
            else if (!ScopeOf(function).LookupLocalValueCandidates(function.Name).Any(static value => value is FunctionSymbol))
                diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, sameName.NameSpan, function.Name);
            return isFirst;
        }

        if (FindPropertyWithAccessor(function) is not { } property)
            return true;

        ReportAccessorClash(function, property);
        return false;
    }

    /// <summary>
    /// Finds the property beside <paramref name="function"/>, a method or a top-level function, that has an
    /// accessor with its .NET name and parameters. A setter whose type is not inferred yet is compared
    /// later, by <see cref="ReportSetterClashes"/>.
    /// </summary>
    private PropertySymbol? FindPropertyWithAccessor(FunctionSymbol function)
    {
        if (function.Name is not ['g' or 's', 'e', 't', '_', .. var name] || FindDeclaredProperty(function.EnclosingType, name) is not { } property)
            return null;
        if (function.Name[0] == 'g')
            return function.Parameters.Count == 0 ? property : null;
        if (!property.HasSetter)
            return null;
        if (property.IsTypeKnown)
            return property.Setter is { } setter && MemberSignatures.HaveSameParameters(setter, function) ? property : null;

        _possibleSetterClashes.Add((function, property));
        return null;
    }

    /// <summary>
    /// Reports the methods and functions that have the .NET name and parameters of the setter of a property
    /// whose type is inferred.
    /// </summary>
    public void ReportSetterClashes()
    {
        foreach (var (function, property) in _possibleSetterClashes)
        {
            // Reading the type infers it.
            _ = property.Type;
            if (property.Setter is { } setter && MemberSignatures.HaveSameParameters(setter, function))
                ReportAccessorClash(function, property);
        }
    }

    private void ReportAccessorClash(FunctionSymbol function, PropertySymbol property)
        => diagnostics.Report(
            DiagnosticDescriptors.Binder.MethodClashesWithAccessor,
            function.GetDeclaration().Name.Span,
            function is MethodSymbol ? "Method" : "Function",
            function.Name,
            property.Name);

    /// <summary>
    /// Declares <paramref name="function"/> at the top level or as a member of its type, beside
    /// earlier overloads of its name when their parameter types or modifiers differ. When an earlier
    /// overload has the same ones, reports the function and returns false. For a top-level function that
    /// may be the constructor of a type, which is reported itself when its type is declared
    /// after the function. A built-in function's name is free, since the built-in sits at an outer lookup level.
    /// </summary>
    private bool TryDeclareFunction(FunctionSymbol function, FunctionDeclaration declaration)
    {
        if (FindDuplicate(function) is { } overload)
        {
            // Only the type of a constructor can be declared after the function.
            if (DeclarationSpan(overload).Start < declaration.Name.Span.Start)
            {
                ReportDuplicateOverload(function, overload);
                return false;
            }

            ReportDuplicateOverload(overload, function);
        }

        ScopeOf(function).AddValueCandidate(function);
        return true;
    }

    /// <summary>
    /// Reports that <paramref name="overload"/> has the name and signature of <paramref name="previous"/>,
    /// which is declared before it.
    /// </summary>
    private void ReportDuplicateOverload(FunctionSymbol overload, FunctionSymbol previous)
    {
        _duplicates.UnionWith([overload, previous]);
        ImmutableArray<DiagnosticNote> notes = [NoteAtPrevious(previous, DeclarationSpan(previous))];
        if (overload.Parameters.Zip(previous.Parameters).All(static pair => pair.First.Type == pair.Second.Type))
            diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateOverload, DeclarationSpan(overload), notes, SignatureWithTypes(overload));
        else
            diagnostics.Report(DiagnosticDescriptors.Binder.OverloadsDifferOnlyInNull, DeclarationSpan(overload), notes, NameOf(previous, new TypeNames(TypesIn(previous))));
    }

    /// <summary>
    /// Finds the function declared beside <paramref name="function"/>, which is not declared yet, that
    /// has the same name and signature, the first in the source if there are several.
    /// </summary>
    private FunctionSymbol? FindDuplicate(FunctionSymbol function)
        => OverloadsOf(function).Where(other => MemberSignatures.HaveSameParameters(other, function)).MinBy(static other => DeclarationSpan(other).Start);

    /// <summary>
    /// Gets the functions declared so far under the name of <paramref name="function"/>, where it is
    /// declared. Those of a top-level function include the constructors of a type.
    /// </summary>
    public IEnumerable<FunctionSymbol> OverloadsOf(FunctionSymbol function)
    {
        if (function is ConstructorSymbol constructor)
            return constructor.DeclaringType.Constructors;

        var declared = ScopeOf(function).LookupLocalValueCandidates(function.Name).OfType<FunctionSymbol>();
        return function is not MethodSymbol && types.Find(function.Name) is DeclaredTypeSymbol type
            ? type.Constructors.Concat(declared)
            : declared;
    }

    /// <summary>
    /// Gets the scope that <paramref name="function"/> is declared in: that of the members of its type,
    /// or the top level.
    /// </summary>
    private Scope ScopeOf(FunctionSymbol function)
        => function.EnclosingType is { } type ? types.MembersOf(type) : topLevelScope;

    private static TextSpan DeclarationSpan(FunctionSymbol function) => function.DeclaredAt ?? default;
}
