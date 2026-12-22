using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The structs that the program declares (section 4.2). Their names are declared first and their
/// members next, before any function body is bound, so a struct can be used before its declaration.
/// </summary>
internal sealed partial class Binder
{
    // The types that the program declares, by name. The name of one whose declaration failed, or
    // that is declared twice, is here as an erroneous type, so that its uses report nothing more.
    private readonly Dictionary<string, TypeSymbol> _declaredTypes = new(StringComparer.Ordinal);
    // The structs in source order, also those whose name is declared twice.
    private readonly List<StructSymbol> _structs = [];
    // The names that the members of each struct have in its body.
    private readonly Dictionary<StructSymbol, TypeScope> _memberScopes = [];
    // The overrides whose return types are inferred, each with the generated method it replaces.
    private readonly Dictionary<FunctionSymbol, FunctionSymbol> _overrides = [];

    /// <summary>
    /// Declares the names of the structs of <paramref name="unit"/>. Structs with the same name and
    /// a different number of type parameters are different types (rule 8.0.2).
    /// </summary>
    private void DeclareStructNames(CompilationUnit unit)
    {
        HashSet<(string Name, int Arity)> seen = [];
        foreach (var declaration in unit.Declarations.OfType<StructDeclaration>())
        {
            var name = declaration.Name.Value as string ?? "";
            if (name == BoundProgram.ClassName)
                _diagnostics.Report(DiagnosticDescriptors.Binder.TypeNamedProgram, declaration.Name.Span);

            TypeSymbol type = TypeSymbol.Error;
            if (declaration.TypeParameters is { } typeParameters)
            {
                ReportUnsupported(typeParameters.Span, "A generic struct");
            }
            else
            {
                var @struct = new StructSymbol(
                    _namespace, name, declaration, _core.Object.GetRequiredMethod("GetType", isStatic: false));
                _structs.Add(@struct);
                _memberScopes.Add(@struct, new TypeScope(_topLevelScope));
                type = @struct;
            }

            if (!seen.Add((name, declaration.TypeParameters?.Parameters.Count ?? 0)))
                _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, declaration.Name.Span, name);

            // Which of several declarations a use of their name means is not known: they are
            // duplicates, or one of them is generic, which is not supported.
            if (!_declaredTypes.TryAdd(name, type))
                _declaredTypes[name] = TypeSymbol.Error;
        }
    }

    /// <summary>
    /// Binds the primary constructor of <paramref name="struct"/>, whose <c>let</c> and
    /// <c>var</c> parameters are its properties, declares its methods, and reports what is not yet
    /// supported in the declaration.
    /// </summary>
    private void BindStructMembers(StructSymbol @struct)
    {
        var declaration = @struct.Declaration;
        CheckModifiers(declaration.Modifiers);

        List<ParameterSymbol> parameters = [];
        var properties = ImmutableArray.CreateBuilder<PropertySymbol?>();
        HashSet<string> seen = [];
        var scope = _memberScopes[@struct];
        foreach (var syntax in declaration.PrimaryConstructor?.Parameters ?? [])
        {
            CheckModifiers(syntax.Modifiers);
            var parameter = BindParameter(syntax.Name, syntax.Type, syntax.VarargModifier, refModifier: null, syntax.DefaultValue is not null, parameters.Count, seen);
            parameters.Add(parameter);
            if (!syntax.IsProperty)
            {
                properties.Add(null);
                continue;
            }

            var property = new PropertySymbol(@struct, parameter.Name, parameter.Type, syntax.IsVar, syntax.Name.Span);
            properties.Add(property);
            if (property.Name == @struct.Name)
                _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, property.DeclaredAt, @struct.Name);
            if (IsNameOfCommonMember(property.Name))
                _diagnostics.Report(DiagnosticDescriptors.Binder.PropertyNamedLikeCommonMember, property.DeclaredAt, property.Name, "struct");

            // A second one of the name has been reported with the parameters.
            scope.TryDeclareValue(property);
        }

        @struct.DefineMembers(parameters, properties.DrainToImmutable());

        foreach (var baseType in declaration.DelegationSpecifiers)
            ReportUnsupported(baseType.Span, "An interface on a struct");
        foreach (var constraint in declaration.Constraints)
            ReportUnsupported(constraint.Span, "A constraint on a struct");

        // Members that failed are declared first, so that their names mean them before any method.
        foreach (var member in declaration.Members.Where(static member => !IsMethod(member)))
        {
            if (DescribeUnsupportedMember(member) is var (span, description))
            {
                ReportUnsupported(span, description);
                BindModifiers(member.Children.OfType<Modifier>());
            }

            if (NameOf(member) is { } name)
                DeclareFailedMember(@struct, name);
        }

        foreach (var method in declaration.Members.Where(IsMethod))
            BindMethodDeclaration((FunctionDeclaration)method, @struct);

        // A property of the name, which has been reported, hides the methods that every struct has.
        foreach (var method in @struct.CommonMethods.Where(method => @struct.FindProperty(method.Name) is null))
            scope.AddValueCandidate(method);

        static bool IsMethod(SyntaxNode member) => member is FunctionDeclaration && DescribeUnsupportedMember(member) is null;
    }

    /// <summary>
    /// Declares a member of <paramref name="type"/> that has been reported, here or by the parser, by
    /// its name alone, so that its uses report nothing more.
    /// </summary>
    private void DeclareFailedMember(StructSymbol type, string name)
        => _memberScopes[type].AddValueCandidate(new VariableSymbol(name, TypeSymbol.Error, isMutable: true));

    /// <summary>
    /// Gets whether <paramref name="type"/> has a member <paramref name="name"/> that
    /// <see cref="DeclareFailedMember"/> declared. A use of the name may mean that one, whatever
    /// other members have it.
    /// </summary>
    private bool HasFailedMember(StructSymbol type, string name)
        => _memberScopes[type].LookupLocalValueCandidates(name).Any(static member => member is VariableSymbol);

    /// <summary>
    /// Declares a method of <paramref name="type"/>, or reports why its name is taken (rule 4.4.7).
    /// Its body is bound later, once every declaration is known.
    /// </summary>
    private void BindMethodDeclaration(FunctionDeclaration declaration, StructSymbol type)
    {
        CheckModifiers(declaration.Modifiers, isMethod: true);
        var method = (MethodSymbol)BindSignature(declaration, type);
        var span = declaration.Name.Span;
        if (method.Name == type.Name)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, span, type.Name);
            DeclareFailedMember(type, method.Name);
            return;
        }

        var isNameFree = false;
        if (type.FindProperty(method.Name) is not null)
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, method.Name);
        else if (FindPropertyWithAccessor(type, method) is { } property)
            _diagnostics.Report(DiagnosticDescriptors.Binder.MethodClashesWithAccessor, span, method.Name, property.Name);
        else
            isNameFree = true;

        // After one of these errors it can still be called, so that its uses report nothing more,
        // and that it is also like an earlier method is not reported.
        if (!isNameFree && FindDuplicate(method) is not null || !TryDeclareFunction(method, declaration))
            return;

        var replaced = type.CommonMethods.FirstOrDefault(common => common.Name == method.Name && HaveSameSignature(common, method));
        _declaredFunctions.Add(method);
        var isValid = isNameFree && CheckOverride(method, declaration, replaced);
        if (!isValid && replaced is not null)
        {
            // Whether a call means this method or the one that every struct has is not known.
            DeclareFailedMember(type, method.Name);
            return;
        }

        type.AddMethod(method, replaced);
    }

    /// <summary>
    /// Checks that <paramref name="method"/> is marked <c>override</c> exactly when it replaces a
    /// generated method that a struct may declare itself (rule 4.4.6), or reports why not.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="declaration">Its declaration.</param>
    /// <param name="replaced">The method with the same signature that every struct has, or <see langword="null"/>.</param>
    /// <returns>Whether nothing is reported. An inferred return type is checked when it is inferred.</returns>
    private bool CheckOverride(MethodSymbol method, FunctionDeclaration declaration, FunctionSymbol? replaced)
    {
        var type = method.DeclaringType;
        var span = declaration.Name.Span;
        if (replaced is not null && replaced != type.ToStringMethod && replaced != type.GetHashCodeMethod)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CommonMemberDeclared, span, SignatureInItsType(method));
        }
        else if (!method.IsOverride)
        {
            if (replaced is null)
                return true;
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingOverride, span, method.Name, TypeSymbol.Any.Name);
        }
        else if (replaced is not null)
        {
            var mutating = declaration.Modifiers.FirstOrDefault(static modifier => modifier.Kind == ModifierKind.Mutating);
            if (mutating is not null)
                _diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOverride, mutating.Span, method.Name);

            if (!method.IsReturnTypeInferred)
                return CheckOverrideReturnType(declaration, method.ReturnType, replaced, _diagnostics) && mutating is null;
            _overrides.Add(method, replaced);
            return mutating is null;
        }
        else if (_core.Object.Methods.FirstOrDefault(declared => IsNamed(declared, method.Name) && !declared.IsStatic) is not { } declared)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.OverridesNoMember, span, method.Name, type.Name);
        }
        else if (method.Parameters.All(static parameter => parameter.Type != TypeSymbol.Error))
        {
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.OverridesNoSignature, span, SignatureInItsType(method), TypeSymbol.Any.Name, SignatureInItsType(declared));
        }

        return false;
    }

    /// <summary>
    /// Checks that <paramref name="returnType"/>, written in <paramref name="declaration"/> or inferred
    /// from its body, is that of <paramref name="overridden"/>, or reports to
    /// <paramref name="diagnostics"/> that it is not. The two methods that a struct can override return
    /// a <c>String</c> and an <c>Int</c>, which have no subtypes.
    /// </summary>
    private static bool CheckOverrideReturnType(
        FunctionDeclaration declaration, TypeSymbol returnType, FunctionSymbol overridden, DiagnosticBag diagnostics)
    {
        if (returnType == overridden.ReturnType || returnType == TypeSymbol.Error)
            return true;

        var (actual, expected) = TypeNames.Of(returnType, overridden.ReturnType);
        diagnostics.Report(
            DiagnosticDescriptors.Binder.OverrideReturnTypeMismatch,
            declaration.ReturnType?.Span ?? declaration.Name.Span,
            overridden.Name,
            actual,
            TypeSymbol.Any.Name,
            expected);
        return false;
    }

    /// <summary>
    /// Finds the property of <paramref name="type"/> that has an accessor with the .NET name and
    /// parameters of <paramref name="method"/>.
    /// </summary>
    private static PropertySymbol? FindPropertyWithAccessor(StructSymbol type, MethodSymbol method)
        => method.Name is ['g' or 's', 'e', 't', '_', .. var name]
            && type.FindProperty(name) is { } property
            && (method.Name[0] == 'g' ? property.Getter : property.Setter) is { } accessor
            && HaveSameSignature(accessor, method)
                ? property
                : null;

    /// <summary>
    /// Gets whether every struct has a generated or inherited member <paramref name="name"/>, or will
    /// have one when structs can be destructured (rule 4.4.7).
    /// </summary>
    private static bool IsNameOfCommonMember(string name) => name is "Equals" or "GetHashCode" or "ToString" or "GetType" or "Copy" or "Deconstruct";

    /// <summary>
    /// Binds <c>self</c>, which <paramref name="syntax"/> is, or uses by calling
    /// <paramref name="calledByName"/>, or reports that there is none.
    /// </summary>
    /// <param name="syntax">The <c>self</c>, or the name of the method.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="calledByName">The method that is called by its name alone, or <see langword="null"/>.</param>
    private BoundExpression BindSelfExpression(Expression syntax, BindingContext context, FunctionSymbol? calledByName = null)
    {
        if (context.ConstructorDefaultOf is { } parameter)
        {
            ImmutableArray<DiagnosticNote> notes = calledByName is null ? [] :
            [
                new DiagnosticNote(
                    calledByName.DeclaredAt ?? syntax.Span, $"'{calledByName.DisplayName}' is a method, so calling it by its name alone uses 'self'"),
            ];
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfInConstructorDefault, syntax.Span, notes, parameter.Name);
        }
        else if (context.EnclosingType is { } type)
            return SelfAt(syntax, type, context);
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfOutsideMember, syntax.Span);

        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Gets the struct <paramref name="type"/> that the code at <paramref name="context"/> runs on,
    /// for <paramref name="syntax"/>, which is <c>self</c> or the name of a member.
    /// </summary>
    private static BoundSelfExpression SelfAt(SyntaxNode syntax, StructSymbol type, BindingContext context)
        => new(syntax, type, isMutable: FindReasonNotToChangeSelf(context) is null);

    /// <summary>
    /// Gets what the code at <paramref name="context"/> uses <paramref name="property"/> through:
    /// its backing field in the body of the struct that declares it, on any value of the struct,
    /// and elsewhere the property itself, whose accessors are called (rule 4.4.2.2).
    /// </summary>
    private static ValueMemberSymbol StorageOf(PropertySymbol property, BindingContext context)
        => context.EnclosingType == property.DeclaringType ? property.BackingField : property;

    /// <summary>
    /// Reports why <paramref name="name"/>, which means no value or only a top-level function, is
    /// no member that the code in a struct can use: it is only a parameter of the primary
    /// constructor (rule 4.4.9).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportNameOfNoMember(string name, TextSpan span, BindingContext context)
    {
        if (context.EnclosingType is not { } type || !type.Constructor.Parameters.Any(parameter => parameter.Name == name))
            return false;

        _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorParameterUsedInMember, span, name);
        return true;
    }

    /// <summary>
    /// Describes a member in the body of a struct that is not supported yet, and where that is
    /// reported, or returns <see langword="null"/> for one that is supported or that the parser has reported.
    /// </summary>
    private static (TextSpan Span, string Description)? DescribeUnsupportedMember(SyntaxNode member) => member switch
    {
        ErrorNode => null,
        FunctionDeclaration { TypeParameters: { } typeParameters } => (typeParameters.Span, "A generic method"),
        FunctionDeclaration { Name.Value: "Equals" } method when method.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Override)
            => (method.Name.Span, "Overriding 'Equals'"),
        FunctionDeclaration => null,
        PropertyDeclaration => (member.Span, "A property in a struct body"),
        InitializerDeclaration => (member.Span, "An 'init' in a struct"),
        SubscriptDeclaration => (member.Span, "A subscript"),
        _ => (member.Span, $"{Capitalize(member.DescriptionWithArticle)} in a struct"),
    };

    /// <summary>
    /// Reports the modifiers of a struct, a constructor parameter or a method that it cannot have or
    /// that do nothing yet. A declaration is <c>public</c> with and without that modifier until
    /// there is visibility.
    /// </summary>
    private void CheckModifiers(ImmutableArray<Modifier> modifiers, bool isMethod = false)
    {
        foreach (var modifier in BindModifiers(modifiers))
        {
            if (isMethod && modifier.Kind is (ModifierKind.Mutating or ModifierKind.Override))
                continue;
            if (modifier.Kind == ModifierKind.Mutating)
                _diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOutsideStruct, modifier.Span);
            else if (modifier.Kind != ModifierKind.Public)
                ReportUnsupported(modifier.Span, $"The modifier '{_source.GetText(modifier.Span)}'");
        }
    }

    /// <summary>
    /// Finds the property of <paramref name="type"/> that is named <paramref name="name"/> at
    /// <paramref name="span"/>, or reports that there is none that can be used.
    /// </summary>
    private PropertySymbol? FindProperty(StructSymbol type, string name, TextSpan span)
    {
        if (type.FindProperty(name) is { } property)
            return property;

        _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownMember, span, type.Name, name);
        return null;
    }

    /// <summary>
    /// Gets the name that a member in the body of a struct declares, or <see langword="null"/> if it has none.
    /// </summary>
    private static string? NameOf(SyntaxNode member) => member switch
    {
        FunctionDeclaration function => function.Name.Value as string,
        PropertyDeclaration property => property.Name.Value as string,
        ErrorNode error => error.Declaration?.NameText,
        _ => null,
    };
}
