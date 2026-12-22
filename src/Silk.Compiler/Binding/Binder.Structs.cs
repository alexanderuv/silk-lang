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
                var @struct = new StructSymbol(_namespace, name, declaration);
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

        // A property of the name hides the generated methods.
        foreach (var method in @struct.GeneratedMethods.Where(method => @struct.FindProperty(method.Name) is null))
            scope.AddValueCandidate(method);

        static bool IsMethod(SyntaxNode member) => member is FunctionDeclaration { TypeParameters: null };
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
        if (IsGeneratedMember(method.Name))
        {
            // Whether a call means this method or the generated one is not known.
            ReportUnsupported(span, $"A method named '{method.Name}' in a struct");
            DeclareFailedMember(type, method.Name);
        }
        else if (type.FindProperty(method.Name) is not null)
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, method.Name);
        else if (FindPropertyWithAccessor(type, method) is { } property)
            _diagnostics.Report(DiagnosticDescriptors.Binder.MethodClashesWithAccessor, span, method.Name, property.Name);
        else
            isNameFree = true;

        // After one of these errors it can still be called, so that its uses report nothing more,
        // and that it is also like an earlier method is not reported.
        if (!isNameFree && FindDuplicate(method) is not null || !TryDeclareFunction(method, declaration))
            return;

        type.AddMethod(method);
        _declaredFunctions.Add(method);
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
    /// Gets whether every struct has a generated or inherited member <paramref name="name"/>.
    /// </summary>
    private static bool IsGeneratedMember(string name) => name is "Equals" or "GetHashCode" or "ToString" or "GetType" or "Copy";

    /// <summary>
    /// Binds <c>self</c>, which <paramref name="syntax"/> is, or uses by calling
    /// <paramref name="calledByName"/>, or reports that there is none.
    /// </summary>
    /// <param name="syntax">The <c>self</c>, or the name of the method.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="calledByName">The method that is called by its name alone, or <see langword="null"/>.</param>
    private BoundExpression BindSelfExpression(Expression syntax, BindingContext context, MethodSymbol? calledByName = null)
    {
        if (context.ConstructorDefaultOf is { } parameter)
        {
            if (calledByName is null)
                _diagnostics.Report(DiagnosticDescriptors.Binder.SelfInConstructorDefault, syntax.Span, parameter.Name);
            else
                ReportMethodInConstructorDefault(syntax.Span, parameter, calledByName.DisplayName, calledByName.DeclaredAt ?? syntax.Span);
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
    /// Reports a call, at <paramref name="span"/>, of a method by its name alone in the default value of
    /// <paramref name="parameter"/> of a constructor, with a note at <paramref name="declaredAt"/> that
    /// says why that uses <c>self</c>.
    /// </summary>
    private void ReportMethodInConstructorDefault(TextSpan span, ParameterSymbol parameter, string method, TextSpan declaredAt)
        => _diagnostics.Report(
            DiagnosticDescriptors.Binder.SelfInConstructorDefault,
            span,
            [new DiagnosticNote(declaredAt, $"'{method}' is a method, so calling it by its name alone uses 'self'")],
            parameter.Name);

    /// <summary>
    /// Reports why <paramref name="name"/>, which means no value or only a top-level function, is
    /// no member that the code in a struct can use: it is only a parameter of the primary
    /// constructor (rule 4.4.9), or a member that every struct has but that is not generated yet.
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportNameOfNoMember(string name, TextSpan span, BindingContext context)
    {
        if (context.EnclosingType is not { } type)
            return false;

        if (type.Constructor.Parameters.Any(parameter => parameter.Name == name))
            _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorParameterUsedInMember, span, name);
        else if (IsGeneratedMember(name))
            ReportGeneratedMember(name, span);
        else
            return false;

        return true;
    }

    /// <summary>
    /// Reports a call of the name <paramref name="name"/> in <paramref name="type"/> that a member
    /// may fit that is not generated yet, since that comes before any top-level function (rule 4.17.7).
    /// </summary>
    /// <param name="type">The struct that the code is in.</param>
    /// <param name="name">The name that is called.</param>
    /// <param name="span">Where it is.</param>
    /// <param name="argumentCount">The number of arguments.</param>
    /// <param name="context">The context at the call.</param>
    /// <returns>
    /// Whether it is not known what the call means: that has been reported here, or with the
    /// declaration of a member of the name.
    /// </returns>
    private bool ReportUnknownMethod(StructSymbol type, string name, TextSpan span, int argumentCount, BindingContext context)
    {
        if (HasFailedMember(type, name))
            return true;

        var fitsGeneratedMember = name switch
        {
            "ToString" or "GetType" => argumentCount == 0,
            "Copy" => argumentCount <= type.Properties.Length,
            _ => false,
        };
        if (!fitsGeneratedMember)
            return false;

        if (context.ConstructorDefaultOf is { } parameter)
            ReportMethodInConstructorDefault(span, parameter, $"{type.Name}.{name}", span);
        else
            ReportGeneratedMember(name, span);
        return true;
    }

    private void ReportGeneratedMember(string name, TextSpan span) => ReportUnsupported(span, $"The member '{name}' of a struct");

    /// <summary>
    /// Describes a member in the body of a struct that is not supported yet, and where that is
    /// reported, or returns <see langword="null"/> for one that the parser has reported.
    /// </summary>
    private static (TextSpan Span, string Description)? DescribeUnsupportedMember(SyntaxNode member) => member switch
    {
        ErrorNode => null,
        FunctionDeclaration { TypeParameters: { } typeParameters } => (typeParameters.Span, "A generic method"),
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
            if (modifier.Kind == ModifierKind.Mutating && isMethod)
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

        if (IsGeneratedMember(name))
            ReportGeneratedMember(name, span);
        else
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

    /// <summary>
    /// Checks that <paramref name="value"/>, which has a value, has a text form that
    /// <c>Print</c>, a template or <c>+</c> can use. That of a struct that the program declares is
    /// not generated yet.
    /// </summary>
    private bool CheckHasText(BoundExpression value) => CheckHasText(value.Type, value.Syntax!);

    private bool CheckHasText(TypeSymbol type, SyntaxNode syntax)
    {
        if (type is not StructSymbol)
            return true;

        ReportUnsupported(syntax.Span, "The text of a struct");
        return false;
    }
}
