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
    /// a different number of type parameters are different types (rule 8.0.2). Any other type, which
    /// is not supported, and one that the parser abandoned are declared by their names alone.
    /// </summary>
    private void DeclareStructNames(CompilationUnit unit)
    {
        // The base class that a struct is emitted with has the members of `Any`. The virtual ones, as
        // `ToString`, are those that every struct overrides.
        ImmutableArray<MetadataMethod> inheritedMethods =
        [
            .. _core.ValueType.LookupLevels.Types
                .SelectMany(static level => level)
                .SelectMany(static type => type.Methods)
                .Where(static method => method is { IsSpecialName: false, IsVirtual: false }),
        ];
        HashSet<(string Name, int Arity)> seen = [];
        foreach (var syntax in unit.Declarations)
        {
            if (syntax is not StructDeclaration declaration)
            {
                if (NameOfType(syntax)?.Value is string failed)
                    _declaredTypes[failed] = TypeSymbol.Error;
                continue;
            }

            var name = declaration.Name.Value as string ?? "";
            if (name == BoundProgram.ClassName)
                _diagnostics.Report(DiagnosticDescriptors.Binder.TypeNamedProgram, declaration.Name.Span);

            var @struct = new StructSymbol(_namespace, name, declaration, inheritedMethods);
            var scope = new TypeScope(_topLevelScope);
            _structs.Add(@struct);
            _memberScopes.Add(@struct, scope);
            DeclareFailedTypes(scope, declaration.Members);

            // The members of a generic struct are still checked, as far as they do not depend on its
            // type parameters.
            TypeSymbol type = @struct;
            if (declaration.TypeParameters is { } typeParameters)
            {
                ReportUnsupported(typeParameters.Span, "A generic struct");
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
    /// Declares in <paramref name="scope"/>, that of a struct's body or of a block, the types among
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
    /// declared in a struct or a function (see <see cref="DeclareFailedTypes"/>), or of a type
    /// parameter of a struct. It hides any other type of the name.
    /// </summary>
    private static bool IsFailedType(string name, Scope scope) => scope.LookupType(name) == TypeSymbol.Error;

    /// <summary>
    /// Gets whether <paramref name="outer"/> is a struct of the program with a type
    /// <paramref name="name"/> in its body, which has been reported.
    /// </summary>
    private bool IsFailedNestedType(NamedType outer, string name)
        => outer.Type is StructSymbol @struct && IsFailedType(name, _memberScopes[@struct]);

    /// <summary>
    /// Gets the name of the type that <paramref name="syntax"/> declares, also if the parser
    /// abandoned it, or <see langword="null"/> if it declares none.
    /// </summary>
    private static Token? NameOfType(SyntaxNode syntax) => syntax switch
    {
        ClassDeclaration type => type.Name,
        StructDeclaration type => type.Name,
        InterfaceDeclaration type => type.Name,
        ObjectDeclaration type => type.Name,
        EnumDeclaration type => type.Name,
        ErrorNode { Declaration: { IsType: true } type } => type.Name,
        ErrorExpression { Declaration: { IsType: true } type } => type.Name,
        _ => null,
    };

    /// <summary>
    /// Binds the primary constructor of <paramref name="struct"/>, whose <c>let</c> and
    /// <c>var</c> parameters are its properties, declares its methods, and reports what is not yet
    /// supported in the declaration.
    /// </summary>
    private void BindStructMembers(StructSymbol @struct)
    {
        var declaration = @struct.Declaration;
        var listsTypes = ListsTypes(@struct);
        CheckModifiers(declaration.Modifiers, ModifierTarget.Struct, listsTypes);

        List<ParameterSymbol> parameters = [];
        var properties = ImmutableArray.CreateBuilder<PropertySymbol?>();
        HashSet<string> seen = [];
        var scope = _memberScopes[@struct];
        foreach (var syntax in declaration.PrimaryConstructor?.Parameters ?? [])
        {
            CheckModifiers(syntax.Modifiers, syntax.IsProperty ? ModifierTarget.PropertyParameter : ModifierTarget.PlainParameter, listsTypes);
            var parameter = BindParameter(syntax.Name, syntax.Type, syntax.VarargModifier, refModifier: null, syntax.DefaultValue is not null, parameters.Count, seen, scope);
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
        {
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

        // Those of a generic struct belong to what has been reported.
        foreach (var constraint in declaration.TypeParameters is null ? declaration.Constraints : [])
            ReportUnsupported(constraint.Span, "A constraint on a struct");

        // Members that failed are declared first, so that their names mean them before any method.
        foreach (var member in declaration.Members.Where(static member => !IsMethod(member)))
        {
            if (NameOfType(member) is { } type)
            {
                // The parser has reported one that it abandoned.
                if (member is not ErrorNode)
                    _diagnostics.Report(DiagnosticDescriptors.Binder.TypeInStruct, type.Span, type.Value as string ?? "");
                BindModifiers(member.Children.OfType<Modifier>());
                continue;
            }

            if (DescribeUnsupportedMember(member) is var (target, span, description))
            {
                CheckModifiers(member.Children.OfType<Modifier>(), target, listsTypes);
                ReportUnsupported(span, description);
            }

            if (NameOf(member) is { } name)
                DeclareFailedMember(@struct, name);
        }

        foreach (var method in declaration.Members.Where(IsMethod))
            BindMethodDeclaration((FunctionDeclaration)method, @struct);

        // A property of the name, which has been reported, hides the methods that every struct has.
        foreach (var method in @struct.CommonMethods.Where(method => @struct.FindProperty(method.Name) is null))
            scope.AddValueCandidate(method);
        foreach (var method in @struct.StaticMethodsOfAny)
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
        CheckModifiers(declaration.Modifiers, ModifierTarget.Method, ListsTypes(type));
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
        if (IsGeneratedOperator(method) || replaced is not null && replaced != type.ToStringMethod && replaced != type.GetHashCodeMethod)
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
    /// <see cref="StructSymbol.CommonMethods"/>, because no program can call them by these names.
    /// </summary>
    private static bool IsGeneratedOperator(MethodSymbol method)
        => method.Name is "op_Equality" or "op_Inequality"
            && method.Parameters.Count == 2
            && method.Parameters.All(
                parameter => parameter.Type == method.DeclaringType && parameter is { IsVararg: false, ReferenceKind: ReferenceKind.None });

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
        if (syntax is SelfExpression { Label: not null })
        {
            ReportUnsupported(syntax.Span, "A labeled 'self'");
        }
        else if (context.ConstructorDefaultOf is { } parameter)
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
    /// Gets whether <paramref name="type"/> lists types after a <c>:</c>. They have been reported and
    /// are not bound, so what the struct converts to and inherits is not known.
    /// </summary>
    private static bool ListsTypes(StructSymbol type) => type.Declaration.DelegationSpecifiers.Count > 0;

    /// <summary>
    /// Gets whether <paramref name="type"/> declares an <c>init</c>, which has been reported, so that
    /// which arguments create it is not known.
    /// </summary>
    private static bool DeclaresInitializer(StructSymbol type)
        => type.Declaration.Members.Any(static member => member is InitializerDeclaration or ErrorNode { Declaration: { Keyword: TokenKind.InitKeyword } });

    /// <summary>
    /// Gets whether <paramref name="type"/> declares a subscript, which has been reported.
    /// </summary>
    private static bool DeclaresSubscript(StructSymbol type)
        => type.Declaration.Members.Any(static member => member is SubscriptDeclaration or ErrorNode { Declaration: { Keyword: TokenKind.SubscriptKeyword } });

    /// <summary>
    /// Gets whether <paramref name="type"/> is a struct of the program that declares an
    /// <c>operator</c> method, which has been reported.
    /// </summary>
    private static bool DeclaresOperators(TypeSymbol type)
        => type is StructSymbol @struct && @struct.Declaration.Members.Any(static member => member switch
        {
            FunctionDeclaration method => method.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Operator),
            ErrorNode abandoned => abandoned.SkippedTokens.Any(static token => token.Kind == TokenKind.OperatorKeyword),
            _ => false,
        });

    /// <summary>
    /// Describes a member in the body of a struct that is not supported yet, what its modifiers are
    /// on, and where that is reported, or returns <see langword="null"/> for one that is supported or
    /// that the parser has reported.
    /// </summary>
    private static (ModifierTarget Target, TextSpan Span, string Description)? DescribeUnsupportedMember(SyntaxNode member) => member switch
    {
        ErrorNode => null,
        FunctionDeclaration { TypeParameters: { } typeParameters } => (ModifierTarget.Method, typeParameters.Span, "A generic method"),
        FunctionDeclaration { Name.Value: "Equals" } method when method.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Override)
            => (ModifierTarget.Method, method.Name.Span, "Overriding 'Equals'"),
        FunctionDeclaration => null,
        PropertyDeclaration => (ModifierTarget.Property, member.Span, "A property in a struct body"),
        InitializerDeclaration => (ModifierTarget.Initializer, member.Span, "An 'init' in a struct"),
        SubscriptDeclaration => (ModifierTarget.Subscript, member.Span, "A subscript"),
        _ => throw new UnreachableException($"The body of a struct has no {member.Description}."),
    };

    /// <summary>
    /// Reports the modifiers of a struct, a member or a constructor parameter that it cannot have
    /// (rule 4.5.5) or that do nothing yet. A declaration is <c>public</c> with and without that
    /// modifier until there is visibility.
    /// </summary>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="target">What they are on.</param>
    /// <param name="listsTypes">Whether the struct lists types after a <c>:</c>.</param>
    private void CheckModifiers(IEnumerable<Modifier> modifiers, ModifierTarget target, bool listsTypes)
    {
        foreach (var modifier in BindModifiers(modifiers))
        {
            var text = _source.GetText(modifier.Span);
            switch (modifier.Kind, target)
            {
                case (ModifierKind.Public, not ModifierTarget.PlainParameter):
                case (ModifierKind.Mutating or ModifierKind.Override, ModifierTarget.Method):
                case (ModifierKind.Const, ModifierTarget.Property):
                // It may implement a member of an interface (rule 4.9), and the interface has been reported.
                case (ModifierKind.Override, ModifierTarget.Property or ModifierTarget.PropertyParameter or ModifierTarget.Subscript) when listsTypes:
                    break;
                case (ModifierKind.Mutating, ModifierTarget.Struct or ModifierTarget.PropertyParameter or ModifierTarget.PlainParameter):
                    _diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOutsideStruct, modifier.Span);
                    break;
                case (ModifierKind.Protected, _):
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ProtectedOutsideClass, modifier.Span);
                    break;
                case (ModifierKind.Private or ModifierKind.Internal, not ModifierTarget.PlainParameter):
                    ReportUnsupported(modifier.Span, $"The modifier '{text}'");
                    break;
                case (ModifierKind.Local, ModifierTarget.Struct):
                    ReportUnsupported(modifier.Span, "A 'local struct'");
                    break;
                case (ModifierKind.Operator or ModifierKind.Infix, ModifierTarget.Method):
                    ReportUnsupported(modifier.Span, $"An '{text}' method");
                    break;
                default:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ModifierDoesNotApply, modifier.Span, text, target switch
                    {
                        ModifierTarget.Struct => "a struct",
                        ModifierTarget.Method => "a method",
                        // It applies to other properties.
                        ModifierTarget.PropertyParameter when modifier.Kind == ModifierKind.Const => "a constructor parameter",
                        ModifierTarget.Property or ModifierTarget.PropertyParameter => "a property",
                        ModifierTarget.PlainParameter => "a constructor parameter without 'let' or 'var'",
                        ModifierTarget.Initializer => "an 'init'",
                        ModifierTarget.Subscript => "a subscript",
                        _ => throw new UnreachableException($"Unexpected declaration '{target}'."),
                    });
                    break;
            }
        }
    }

    /// <summary>
    /// The declarations of a struct that can have modifiers.
    /// </summary>
    private enum ModifierTarget
    {
        /// <summary>The struct itself.</summary>
        Struct,

        /// <summary>A method.</summary>
        Method,

        /// <summary>A property in the body.</summary>
        Property,

        /// <summary>A constructor parameter with <c>let</c> or <c>var</c>, which is a property.</summary>
        PropertyParameter,

        /// <summary>A constructor parameter without <c>let</c> and <c>var</c>.</summary>
        PlainParameter,

        /// <summary>An <c>init</c>.</summary>
        Initializer,

        /// <summary>A subscript.</summary>
        Subscript,
    }

    /// <summary>
    /// Finds the property of <paramref name="type"/> that is named <paramref name="name"/> at
    /// <paramref name="span"/>, or reports that there is none that can be used. It is used through
    /// the type itself if <paramref name="isStatic"/>.
    /// </summary>
    private PropertySymbol? FindProperty(StructSymbol type, string name, TextSpan span, bool isStatic)
    {
        if (type.FindProperty(name) is { } property)
            return property;

        // A value may inherit it from an interface (rule 4.10.3), and the interface has been reported.
        var mayInherit = !isStatic && ListsTypes(type);
        if (!mayInherit && !ReportInaccessibleMemberOfAny(name, span))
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
        ErrorNode { Declaration: { IsType: false } declaration } => declaration.NameText,
        _ => null,
    };
}
