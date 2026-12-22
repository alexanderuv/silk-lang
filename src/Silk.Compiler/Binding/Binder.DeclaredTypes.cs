using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The classes and structs that the program declares (sections 4.2 and 4.3). Their names are declared
/// first and their members next, before any function body is bound, so a type can be used before its
/// declaration.
/// </summary>
internal sealed partial class Binder
{
    // The types that the program declares, by name. The name of one whose declaration failed, or
    // that is declared twice, is here as an erroneous type, so that its uses report nothing more.
    private readonly Dictionary<string, TypeSymbol> _declaredTypes = new(StringComparer.Ordinal);
    // The classes and structs in source order, also those whose name is declared twice.
    private readonly List<DeclaredTypeSymbol> _classesAndStructs = [];
    // The names that the members of each class and struct have in its body.
    private readonly Dictionary<DeclaredTypeSymbol, TypeScope> _memberScopes = [];
    // The overrides whose return types are inferred, each with the generated method it replaces.
    private readonly Dictionary<FunctionSymbol, FunctionSymbol> _overrides = [];

    /// <summary>
    /// Declares the names of the classes and structs of <paramref name="unit"/>. Those with the same
    /// name and a different number of type parameters are different types (rule 8.0.2). Any other
    /// type, which is not supported, and one that the parser abandoned are declared by their names alone.
    /// </summary>
    private void DeclareTypeNames(CompilationUnit unit)
    {
        HashSet<(string Name, int Arity)> seen = [];
        foreach (var syntax in unit.Declarations)
        {
            if (syntax is not ClassOrStructDeclaration declaration)
            {
                if (NameOfType(syntax)?.Value is string failed)
                    _declaredTypes[failed] = TypeSymbol.Error;
                continue;
            }

            var name = declaration.Name.Value as string ?? "";
            if (name == BoundProgram.ClassName)
                _diagnostics.Report(DiagnosticDescriptors.Binder.TypeNamedProgram, declaration.Name.Span);

            DeclaredTypeSymbol declared = declaration switch
            {
                ClassDeclaration @class => new ClassSymbol(_namespace, name, @class, _core.MethodsOfAny),
                StructDeclaration @struct => new StructSymbol(_namespace, name, @struct, _core.MethodsInheritedByStructs),
                _ => throw new UnreachableException($"Unexpected {declaration.Description}."),
            };
            var scope = new TypeScope(_topLevelScope);
            _classesAndStructs.Add(declared);
            _memberScopes.Add(declared, scope);
            DeclareFailedTypes(scope, declaration.Members);

            // The members of a generic type are still checked, as far as they do not depend on its
            // type parameters.
            TypeSymbol type = declared;
            if (declaration.TypeParameters is { } typeParameters)
            {
                ReportUnsupported(typeParameters.Span, $"A generic {declared.KindName}");
                foreach (var typeParameter in typeParameters.Parameters)
                    scope.TryDeclareType(typeParameter.Name.Value as string ?? "", TypeSymbol.Error);
                type = TypeSymbol.Error;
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
    /// Declares in <paramref name="scope"/>, that of a type's body or of a block, the types among
    /// <paramref name="declarations"/>. No type can be declared there yet, and each is reported once,
    /// so they are declared by their names alone and their uses report nothing more.
    /// </summary>
    private static void DeclareFailedTypes(Scope scope, IEnumerable<SyntaxNode> declarations)
    {
        foreach (var declaration in declarations)
        {
            if (NameOfType(declaration)?.Value is string name)
                scope.TryDeclareType(name, TypeSymbol.Error);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="name"/>, used in <paramref name="scope"/>, is that of a type
    /// declared in a type or a function (see <see cref="DeclareFailedTypes"/>), or of a type
    /// parameter of a type. It hides any other type of the name.
    /// </summary>
    private static bool IsFailedType(string name, Scope scope) => scope.LookupType(name) == TypeSymbol.Error;

    /// <summary>
    /// Gets whether <paramref name="outer"/> is a class or struct of the program with a type
    /// <paramref name="name"/> in its body, which has been reported.
    /// </summary>
    private bool IsFailedNestedType(NamedType outer, string name)
        => outer.Type is DeclaredTypeSymbol declared && IsFailedType(name, _memberScopes[declared]);

    /// <summary>
    /// Gets the name of the type that <paramref name="syntax"/> declares, also if the parser
    /// abandoned it, or <see langword="null"/> if it declares none.
    /// </summary>
    private static Token? NameOfType(SyntaxNode syntax) => syntax switch
    {
        ClassOrStructDeclaration type => type.Name,
        InterfaceDeclaration type => type.Name,
        ObjectDeclaration type => type.Name,
        EnumDeclaration type => type.Name,
        ErrorNode { Declaration: { IsType: true } type } => type.Name,
        ErrorExpression { Declaration: { IsType: true } type } => type.Name,
        _ => null,
    };

    /// <summary>
    /// Declares the members of <paramref name="type"/>: its primary constructor, if it has one, whose
    /// <c>let</c> and <c>var</c> parameters are properties, and the properties, methods and additional
    /// constructors of its body. Reports what is not yet supported in the declaration.
    /// </summary>
    private void BindTypeMembers(DeclaredTypeSymbol type)
    {
        var declaration = type.Declaration;
        CheckModifiers(declaration.Modifiers, ModifierTarget.Type, type);

        List<ParameterSymbol> parameters = [];
        var properties = ImmutableArray.CreateBuilder<PropertySymbol?>();
        HashSet<string> seen = [];
        var scope = _memberScopes[type];
        foreach (var syntax in declaration.PrimaryConstructor?.Parameters ?? [])
        {
            CheckModifiers(syntax.Modifiers, syntax.IsProperty ? ModifierTarget.PropertyParameter : ModifierTarget.PlainParameter, type);
            var parameter = BindParameter(syntax.Name, syntax.Type, syntax.VarargModifier, refModifier: null, syntax.DefaultValue is not null, parameters.Count, seen, scope);
            parameters.Add(parameter);
            if (!syntax.IsProperty)
            {
                properties.Add(null);
                continue;
            }

            var property = new PropertySymbol(type, parameter.Name, parameter.Type, syntax.IsVar, syntax.Name.Span);
            properties.Add(property);
            CheckPropertyName(property);

            // A second one of the name has been reported with the parameters.
            scope.TryDeclareValue(property);
        }

        // Without any constructor, a type has one without parameters (rule 4.4.10). Those that a struct declares are not supported yet.
        if (type is StructSymbol || declaration.PrimaryConstructor is not null || !declaration.Members.Any(static member => member is ConstructorDeclaration))
            type.DefinePrimaryConstructor(parameters, properties.DrainToImmutable());

        foreach (var baseType in declaration.DelegationSpecifiers)
        {
            if (type is ClassSymbol)
            {
                if (baseType is InterfaceDelegation { ByKeyword: { } by })
                    ReportUnsupported(by.Span, "Delegation with 'by'");
                else
                    ReportUnsupported(baseType.Span, "A base type of a class");
                continue;
            }

            Token? noInterface = baseType switch
            {
                ConstructorDelegation constructor => constructor.OpenParen,
                InterfaceDelegation @interface => @interface.ByKeyword,
                _ => null,
            };
            if (noInterface is { Span: var span })
                _diagnostics.Report(DiagnosticDescriptors.Binder.StructListsOnlyInterfaces, span);
            else
                ReportUnsupported(baseType.Span, "An interface on a struct");
        }

        // Those of a generic type belong to what has been reported.
        foreach (var constraint in declaration.TypeParameters is null ? declaration.Constraints : [])
            ReportUnsupported(constraint.Span, $"A constraint on a {type.KindName}");

        // Members that failed are declared first, so that their names mean them before any other.
        foreach (var member in declaration.Members.Where(member => !IsSupported(member)))
        {
            var nested = NameOfType(member);
            if (nested is not null || member is ExtensionDeclaration)
            {
                // The parser has reported one that it abandoned.
                if (member is not ErrorNode)
                {
                    if (type is ClassSymbol)
                        ReportUnsupported(member.Span, DescribeNestedDeclaration(member));
                    else if (nested is { } nestedName)
                        _diagnostics.Report(DiagnosticDescriptors.Binder.TypeInStruct, nestedName.Span, nestedName.Value as string ?? "");
                }

                BindModifiers(member.Children.OfType<Modifier>());
                continue;
            }

            if (DescribeUnsupportedMember(member, type) is var (target, span, description))
            {
                CheckModifiers(member.Children.OfType<Modifier>(), target, type);
                ReportUnsupported(span, description);
            }

            if (NameOf(member) is { } name)
                DeclareFailedMember(type, name);
        }

        foreach (var property in declaration.Members.Where(IsSupported).OfType<PropertyDeclaration>())
            BindPropertyDeclaration(property, type);
        foreach (var method in declaration.Members.Where(IsSupported).OfType<FunctionDeclaration>())
            BindMethodDeclaration(method, type);
        foreach (var constructor in declaration.Members.Where(IsSupported).OfType<ConstructorDeclaration>())
            BindConstructorDeclaration(constructor, type);
        foreach (var block in declaration.Members.Where(IsSupported).OfType<InitializerBlock>())
            CheckModifiers(block.Modifiers, ModifierTarget.InitializerBlock, type);

        // A property named like a common member has been reported, and hides the methods of the name. One
        // named like a static method, `ReferenceEquals`, has been reported too, but hides no function in
        // a call (rule 4.17.5).
        foreach (var method in type.CommonMethods.Concat(type.StaticMethodsOfAny))
        {
            if (!IsNameOfCommonMember(method.Name, type) || type.FindProperty(method.Name) is null)
                scope.AddValueCandidate(method);
        }

        bool IsSupported(SyntaxNode member)
            => member is FunctionDeclaration or PropertyDeclaration or ConstructorDeclaration or InitializerBlock
                && DescribeUnsupportedMember(member, type) is null;
    }

    /// <summary>
    /// Declares a member of <paramref name="type"/> that has been reported, here or by the parser, by
    /// its name alone, so that its uses report nothing more.
    /// </summary>
    private void DeclareFailedMember(DeclaredTypeSymbol type, string name)
        => _memberScopes[type].AddValueCandidate(new VariableSymbol(name, TypeSymbol.Error, isMutable: true));

    /// <summary>
    /// Gets whether <paramref name="type"/> has a member <paramref name="name"/> that
    /// <see cref="DeclareFailedMember"/> declared. A use of the name may mean that one, whatever
    /// other members have it.
    /// </summary>
    private bool HasFailedMember(DeclaredTypeSymbol type, string name)
        => _memberScopes[type].LookupLocalValueCandidates(name).Any(static member => member is VariableSymbol);

    /// <summary>
    /// Declares a method of <paramref name="type"/>, or reports why its name is taken (rule 4.4.7).
    /// Its body is bound later, once every declaration is known.
    /// </summary>
    private void BindMethodDeclaration(FunctionDeclaration declaration, DeclaredTypeSymbol type)
    {
        CheckModifiers(declaration.Modifiers, ModifierTarget.Method, type);
        foreach (var constraint in declaration.Constraints)
            ReportUnsupported(constraint.Span, "A constraint on a method");
        var method = (MethodSymbol)BindSignature(declaration, type);
        var span = declaration.Name.Span;
        if (method.Name == type.Name)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, span, type.Name);
            DeclareFailedMember(type, method.Name);
            return;
        }

        var isNameFree = false;
        if (type.FindProperty(method.Name) is { } sameName)
        {
            // It is the second of the two that is reported, once for all methods before the property.
            isNameFree = span.Start < sameName.DeclaredAt.Start;
            if (!isNameFree)
                _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, method.Name);
            else if (!OverloadsOf(method).Any())
                _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, sameName.DeclaredAt, method.Name);
        }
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
        if (HidesMethodOfAny(method) || !isValid && replaced is not null)
        {
            // Whether a call means this method or the one that every type of the kind has is not known.
            DeclareFailedMember(type, method.Name);
            return;
        }

        type.AddMethod(method, replaced);
    }

    /// <summary>
    /// Checks that <paramref name="method"/> is marked <c>override</c> exactly when it replaces a
    /// method that a type may declare itself (rules 4.4.6 and 4.9.6), or reports why not.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="declaration">Its declaration.</param>
    /// <param name="replaced">The method with the same signature that every type of the kind has, or <see langword="null"/>.</param>
    /// <returns>Whether nothing is reported. An inferred return type is checked when it is inferred.</returns>
    private bool CheckOverride(MethodSymbol method, FunctionDeclaration declaration, FunctionSymbol? replaced)
    {
        var type = method.DeclaringType;
        var span = declaration.Name.Span;

        // An 'override' in a class has been reported as not supported.
        if (type is ClassSymbol && method.IsOverride)
            return true;

        if (IsGeneratedOperator(method)
            || replaced is not null && type is StructSymbol @struct && replaced != @struct.ToStringMethod && replaced != @struct.GetHashCodeMethod)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CommonMemberDeclared, span, SignatureInItsType(method));
        }
        else if (!method.IsOverride)
        {
            if (HidesMethodOfAny(method))
                _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, method.Name, "method", TypeSymbol.Any.Name);
            else if (replaced is null)
                return true;
            else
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
        else if (ListsTypes(type))
        {
            // It may implement a member of an interface (rule 4.9), and the interface has been reported.
            return true;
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
    /// Gets whether <paramref name="method"/> has the name and parameters of a method that its type
    /// inherits from <c>Any</c> and cannot override (rules 4.4.6, 4.9.4 and 4.9.6): one that is not
    /// virtual, or a protected one, which is accessible in a type that inherits it (rule 4.5.6). The
    /// protected ones have no parameters.
    /// </summary>
    private bool HidesMethodOfAny(MethodSymbol method)
        => _core.MethodsOfAny.Any(inherited => !inherited.IsVirtual && inherited.Name == method.Name && HaveSameSignature(inherited, method))
            || method.Parameters.Count == 0 && IsProtectedMethodOfAny(method.Name);

    /// <summary>
    /// Gets whether every type inherits a method <paramref name="name"/> from <c>Any</c>, a static or a
    /// protected one included.
    /// </summary>
    private bool IsNameOfMethodOfAny(string name)
        => _core.MethodsOfAny.Any(method => method.Name == name) || IsProtectedMethodOfAny(name);

    private bool IsProtectedMethodOfAny(string name)
        => FindMember(NamedTypeOf(_core.Object), name) is (_, { Kind: MetadataMemberKind.Method, Visibility: "protected" });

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
    /// Gets whether <paramref name="method"/> has the .NET name and parameters of the generated
    /// <c>==</c> or <c>!=</c> of its struct (rule 4.4.6). Those are not among the
    /// <see cref="DeclaredTypeSymbol.CommonMethods"/>, because no program can call them by these names.
    /// </summary>
    private static bool IsGeneratedOperator(MethodSymbol method)
        => method is { DeclaringType: StructSymbol, Name: "op_Equality" or "op_Inequality" }
            && method.Parameters.Count == 2
            && method.Parameters.All(
                parameter => parameter.Type == method.DeclaringType && parameter is { IsVararg: false, ReferenceKind: ReferenceKind.None });

    /// <summary>
    /// Finds the property of <paramref name="type"/> that has an accessor with the .NET name and
    /// parameters of <paramref name="method"/>. A setter whose type is not inferred yet is compared
    /// later, by <see cref="ReportSetterClashes"/>.
    /// </summary>
    private PropertySymbol? FindPropertyWithAccessor(DeclaredTypeSymbol type, MethodSymbol method)
    {
        if (method.Name is not ['g' or 's', 'e', 't', '_', .. var name] || type.FindProperty(name) is not { } property)
            return null;
        if (method.Name[0] == 'g')
            return method.Parameters.Count == 0 ? property : null;
        if (!property.HasSetter)
            return null;
        if (property.IsTypeKnown)
            return property.Setter is { } setter && HaveSameSignature(setter, method) ? property : null;

        _possibleSetterClashes.Add((method, property));
        return null;
    }

    /// <summary>
    /// Reports the methods that have the .NET name and parameters of the setter of a property whose
    /// type is inferred.
    /// </summary>
    private void ReportSetterClashes()
    {
        foreach (var (method, property) in _possibleSetterClashes)
        {
            _ = property.Type;
            if (property.Setter is { } setter && HaveSameSignature(setter, method))
                _diagnostics.Report(DiagnosticDescriptors.Binder.MethodClashesWithAccessor, DeclarationOf(method).Name.Span, method.Name, property.Name);
        }
    }

    /// <summary>
    /// Gets whether every type of the kind of <paramref name="type"/> has a generated or inherited
    /// member <paramref name="name"/>, or will have one when structs can be destructured (rule 4.4.7).
    /// </summary>
    private static bool IsNameOfCommonMember(string name, DeclaredTypeSymbol type)
        => name is "Equals" or "GetHashCode" or "ToString" or "GetType" || type is StructSymbol && name is "Copy" or "Deconstruct";

    /// <summary>
    /// Binds <c>self</c>, which <paramref name="syntax"/> is, or uses by naming
    /// <paramref name="usedByName"/>, or reports that there is none.
    /// </summary>
    /// <param name="syntax">The <c>self</c>, or the name of the member.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="usedByName">The method or property that is used by its name alone, or <see langword="null"/>.</param>
    private BoundExpression BindSelfExpression(Expression syntax, BindingContext context, ValueSymbol? usedByName = null)
    {
        if (syntax is SelfExpression { Label: not null })
        {
            ReportUnsupported(syntax.Span, "A labeled 'self'");
        }
        else if (context.ConstructorDefaultOf is { } parameter)
        {
            ImmutableArray<DiagnosticNote> notes = usedByName switch
            {
                PropertySymbol property => [new DiagnosticNote(property.DeclaredAt, $"'{property.Name}' is a property, so using it by its name alone uses 'self'")],
                FunctionSymbol method =>
                [
                    new DiagnosticNote(method.DeclaredAt ?? syntax.Span, $"'{method.DisplayName}' is a method, so calling it by its name alone uses 'self'"),
                ],
                _ => [],
            };
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfInConstructorDefault, syntax.Span, notes, parameter.Name);
        }
        else if (context.EnclosingType is not { } type)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfOutsideMember, syntax.Span);
        }
        else
        {
            return SelfAt(syntax, type, context);
        }

        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Gets the value of <paramref name="type"/> that the code at <paramref name="context"/> runs on,
    /// for <paramref name="syntax"/>, which is <c>self</c> or the name of a member.
    /// </summary>
    private static BoundSelfExpression SelfAt(SyntaxNode syntax, DeclaredTypeSymbol type, BindingContext context)
        => new(syntax, type, isMutable: type is StructSymbol && FindReasonNotToChangeSelf(context) is null);

    /// <summary>
    /// Gets what the code at <paramref name="context"/> uses <paramref name="property"/> through:
    /// its backing field in the body of the struct that declares it, on any value of the struct,
    /// and elsewhere the property itself, whose accessors are called (rule 4.4.2.2).
    /// </summary>
    private static ValueMemberSymbol StorageOf(PropertySymbol property, BindingContext context)
        => property.DeclaringType is StructSymbol type && context.EnclosingType == type ? property.BackingField : property;

    /// <summary>
    /// Reports why <paramref name="name"/>, which means no value or only a top-level function, is
    /// no member that the code in a type can use: it is only a parameter of the primary
    /// constructor (rule 4.4.9).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportNameOfNoMember(string name, TextSpan span, BindingContext context)
    {
        if (context.EnclosingType is not { } type || type.PrimaryConstructor?.Parameters.Any(parameter => parameter.Name == name) is not true)
            return false;

        _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorParameterUsedInMember, span, name);
        return true;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> lists types after a <c>:</c>. They have been reported and
    /// are not bound, so what the type converts to and inherits is not known.
    /// </summary>
    private static bool ListsTypes(DeclaredTypeSymbol type) => type.Declaration.DelegationSpecifiers.Count > 0;

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit members that are not known: a value from any
    /// type that is listed (rule 4.10.3), and a class also static ones from its base class.
    /// </summary>
    private static bool MayInheritMembers(DeclaredTypeSymbol type, bool isStatic)
        => ListsTypes(type) && (!isStatic || type is ClassSymbol);

    /// <summary>
    /// Gets whether a simple name at <paramref name="context"/> may mean a member that the type
    /// around it inherits and that is not known. The default value of a constructor parameter has no
    /// <c>self</c>, so there the name can mean only a static one.
    /// </summary>
    private static bool MayInheritMembers(BindingContext context)
        => context.EnclosingType is { } type && MayInheritMembers(type, isStatic: context.ConstructorDefaultOf is not null);

    /// <summary>
    /// Gets whether <paramref name="type"/> declares a subscript, which has been reported.
    /// </summary>
    private static bool DeclaresSubscript(DeclaredTypeSymbol type)
        => type.Declaration.Members.Any(static member => member is SubscriptDeclaration or ErrorNode { Declaration: { Keyword: TokenKind.SubscriptKeyword } });

    /// <summary>
    /// Gets whether <paramref name="type"/> is a class or struct of the program that declares an
    /// <c>operator</c> method, or a class that may inherit one. The method, or the type that is
    /// listed, has been reported.
    /// </summary>
    private static bool MayHaveOperators(TypeSymbol type)
        => type is DeclaredTypeSymbol declared
            && (type is ClassSymbol && ListsTypes(declared) || declared.Declaration.Members.Any(static member => member switch
            {
                FunctionDeclaration method => method.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Operator),
                ErrorNode abandoned => abandoned.SkippedTokens.Any(static token => token.Kind == TokenKind.OperatorKeyword),
                _ => false,
            }));

    /// <summary>
    /// Describes a member in the body of <paramref name="type"/> that is not supported yet, what its
    /// modifiers are on, and where that is reported, or returns <see langword="null"/> for one that is
    /// supported or that the parser has reported.
    /// </summary>
    private static (ModifierTarget Target, TextSpan Span, string Description)? DescribeUnsupportedMember(SyntaxNode member, DeclaredTypeSymbol type) => member switch
    {
        ErrorNode => null,
        FunctionDeclaration { TypeParameters: { } typeParameters } => (ModifierTarget.Method, typeParameters.Span, "A generic method"),
        // In a class, 'override' itself is not supported.
        FunctionDeclaration { Name.Value: "Equals" } method when type is StructSymbol && method.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Override)
            => (ModifierTarget.Method, method.Name.Span, "Overriding 'Equals'"),
        FunctionDeclaration => null,
        PropertyDeclaration when type is ClassSymbol => null,
        PropertyDeclaration => (ModifierTarget.Property, member.Span, "A property in a struct body"),
        ConstructorDeclaration or InitializerBlock when type is ClassSymbol => null,
        ConstructorDeclaration => (ModifierTarget.Constructor, member.Span, "An 'init' in a struct"),
        InitializerBlock => (ModifierTarget.InitializerBlock, member.Span, "An 'init' in a struct"),
        SubscriptDeclaration => (ModifierTarget.Subscript, member.Span, "A subscript"),
        _ => throw new UnreachableException($"The body of a {type.KindName} has no {member.Description}."),
    };

    /// <summary>
    /// Describes <paramref name="declaration"/>, a type or an extension block in the body of a class,
    /// which is not supported yet.
    /// </summary>
    private static string DescribeNestedDeclaration(SyntaxNode declaration) => declaration switch
    {
        ClassDeclaration => "A nested class",
        StructDeclaration => "A nested struct",
        InterfaceDeclaration => "A nested interface",
        EnumDeclaration => "A nested enum",
        ObjectDeclaration => "A nested object",
        ExtensionDeclaration => "A nested extension block",
        _ => throw new UnreachableException($"The body of a class has no {declaration.Description}."),
    };

    /// <summary>
    /// Reports the modifiers of a type, a member or a constructor parameter that it cannot have
    /// (rule 4.5.5) or that do nothing yet. A declaration is <c>public</c> with and without that
    /// modifier until there is visibility.
    /// </summary>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="target">What they are on.</param>
    /// <param name="type">The type, or the one whose member or constructor parameter it is.</param>
    private void CheckModifiers(IEnumerable<Modifier> modifiers, ModifierTarget target, DeclaredTypeSymbol type)
    {
        var isInClass = type is ClassSymbol;
        // The members that 'open', 'final', 'abstract' and 'override' apply to in a class (rule 4.8.1).
        var isInheritable = target is ModifierTarget.Method or ModifierTarget.Property or ModifierTarget.PropertyParameter or ModifierTarget.Subscript;
        foreach (var modifier in BindModifiers(modifiers))
        {
            var text = _source.GetText(modifier.Span);
            switch (modifier.Kind, target)
            {
                // How visible a setter may be depends on the property (rule 4.22.6).
                case (ModifierKind.Public or ModifierKind.Private or ModifierKind.Internal or ModifierKind.Protected, ModifierTarget.Setter):
                    ReportUnsupported(modifier.Span, $"The modifier '{text}'");
                    break;
                case (ModifierKind.Public, not (ModifierTarget.PlainParameter or ModifierTarget.Getter or ModifierTarget.InitializerBlock)):
                case (ModifierKind.Mutating or ModifierKind.Override, ModifierTarget.Method) when !isInClass:
                case (ModifierKind.Const, ModifierTarget.Property) when !isInClass:
                // It may implement a member of an interface (rule 4.9), and the interface has been reported.
                case (ModifierKind.Override, ModifierTarget.Property or ModifierTarget.PropertyParameter or ModifierTarget.Subscript) when !isInClass && ListsTypes(type):
                // It is the default (rules 4.7 and 4.8).
                case (ModifierKind.Final, _) when isInClass && (isInheritable || target == ModifierTarget.Type):
                    break;
                case (ModifierKind.Mutating, _) when isInClass:
                case (ModifierKind.Mutating, ModifierTarget.Type or ModifierTarget.PropertyParameter or ModifierTarget.PlainParameter):
                    _diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOutsideStruct, modifier.Span);
                    break;
                case (ModifierKind.Open or ModifierKind.Abstract or ModifierKind.Sealed, ModifierTarget.Type) when isInClass:
                case (ModifierKind.Const, ModifierTarget.Property):
                case (ModifierKind.Open or ModifierKind.Override, _) when isInClass && isInheritable:
                case (ModifierKind.Abstract, not ModifierTarget.PropertyParameter) when isInClass && isInheritable:
                    ReportUnsupported(modifier.Span, $"The modifier '{text}'");
                    break;
                case (ModifierKind.Protected, _) when !isInClass || target == ModifierTarget.Type:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ProtectedOutsideClass, modifier.Span);
                    break;
                case (ModifierKind.Private or ModifierKind.Internal or ModifierKind.Protected,
                    not (ModifierTarget.PlainParameter or ModifierTarget.Getter or ModifierTarget.InitializerBlock)):
                    ReportUnsupported(modifier.Span, $"The modifier '{text}'");
                    break;
                case (ModifierKind.Local, ModifierTarget.Type) when !isInClass:
                    ReportUnsupported(modifier.Span, "A 'local struct'");
                    break;
                case (ModifierKind.Operator or ModifierKind.Infix, ModifierTarget.Method):
                    ReportUnsupported(modifier.Span, $"An '{text}' method");
                    break;
                default:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ModifierDoesNotApply, modifier.Span, text, target switch
                    {
                        ModifierTarget.Type => $"a {type.KindName}",
                        ModifierTarget.Method => "a method",
                        // It applies to other properties.
                        ModifierTarget.PropertyParameter when modifier.Kind == ModifierKind.Const || isInClass && modifier.Kind == ModifierKind.Abstract => "a constructor parameter",
                        ModifierTarget.Property or ModifierTarget.PropertyParameter => "a property",
                        ModifierTarget.Getter => "a getter",
                        ModifierTarget.Setter => "a setter",
                        ModifierTarget.PlainParameter => "a constructor parameter without 'let' or 'var'",
                        ModifierTarget.Constructor => "a constructor",
                        ModifierTarget.InitializerBlock => "an 'init' block",
                        ModifierTarget.Subscript => "a subscript",
                        _ => throw new UnreachableException($"Unexpected declaration '{target}'."),
                    });
                    break;
            }
        }
    }

    /// <summary>
    /// The declarations of a type that can have modifiers.
    /// </summary>
    private enum ModifierTarget
    {
        /// <summary>The class or struct itself.</summary>
        Type,

        /// <summary>A method.</summary>
        Method,

        /// <summary>A property in the body.</summary>
        Property,

        /// <summary>The <c>get</c> of a property.</summary>
        Getter,

        /// <summary>The <c>set</c> of a property.</summary>
        Setter,

        /// <summary>A constructor parameter with <c>let</c> or <c>var</c>, which is a property.</summary>
        PropertyParameter,

        /// <summary>A constructor parameter without <c>let</c> and <c>var</c>.</summary>
        PlainParameter,

        /// <summary>An additional constructor, <c>init(...)</c>.</summary>
        Constructor,

        /// <summary>An initializer block, <c>init { }</c>.</summary>
        InitializerBlock,

        /// <summary>A subscript.</summary>
        Subscript,
    }

    /// <summary>
    /// Finds the property of <paramref name="type"/> that is named <paramref name="name"/> at
    /// <paramref name="span"/>, or reports that there is none that can be used. It is used through
    /// the type itself if <paramref name="isStatic"/>.
    /// </summary>
    private PropertySymbol? FindProperty(DeclaredTypeSymbol type, string name, TextSpan span, bool isStatic)
    {
        if (type.FindProperty(name) is { } property)
        {
            _ = TypeOf(property, span);
            return property;
        }

        // The types that are listed have been reported.
        if (!MayInheritMembers(type, isStatic) && !ReportInaccessibleMemberOfAny(name, span))
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownMember, span, type.Name, name);
        return null;
    }

    /// <summary>
    /// Gets the name that a member in the body of a type declares, or <see langword="null"/> if it has none.
    /// </summary>
    private static string? NameOf(SyntaxNode member) => member switch
    {
        FunctionDeclaration function => function.Name.Value as string,
        PropertyDeclaration property => property.Name.Value as string,
        ErrorNode { Declaration: { IsType: false } declaration } => declaration.NameText,
        _ => null,
    };
}
