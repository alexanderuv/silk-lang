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
            if (syntax.EqualsToken is { } equals)
                ReportUnsupported(TextSpan.FromBounds(equals.Span.Start, syntax.Span.End), "A default value of a constructor parameter");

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
        foreach (var member in declaration.Members)
        {
            if (DescribeUnsupportedMember(member) is var (span, description))
                ReportUnsupported(span, description);
            else if (member is FunctionDeclaration method)
                BindMethodDeclaration(method, @struct);
        }

        // A member that has been reported still has its name, so that its uses report nothing.
        foreach (var name in declaration.Members.Select(NameOf).OfType<string>())
            scope.TryDeclareValue(new VariableSymbol(name, TypeSymbol.Error, isMutable: true));
    }

    /// <summary>
    /// Declares a method of <paramref name="type"/>, or reports why its name is taken (rule 4.4.7).
    /// Its body is bound later, once every declaration is known.
    /// </summary>
    private void BindMethodDeclaration(FunctionDeclaration declaration, StructSymbol type)
    {
        CheckModifiers(declaration.Modifiers, isMethod: true);
        var method = (MethodSymbol)BindSignature(declaration, type);
        var scope = _memberScopes[type];
        var span = declaration.Name.Span;
        if (method.Name == type.Name)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, span, type.Name);
            return;
        }

        if (IsGeneratedMember(method.Name))
            ReportUnsupported(span, $"A method named '{method.Name}' in a struct");
        else if (scope.LookupLocalValueCandidates(method.Name) is [PropertySymbol, ..])
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, method.Name);
        else if (FindPropertyWithAccessor(type, method) is { } property)
            _diagnostics.Report(DiagnosticDescriptors.Binder.MethodClashesWithAccessor, span, method.Name, property.Name);

        // After one of these errors it can still be called, so that its uses report nothing more.
        if (!TryDeclareFunction(method, declaration))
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
    /// Binds <c>self</c>, or reports that there is none.
    /// </summary>
    private BoundExpression BindSelfExpression(SelfExpression syntax, BindingContext context)
    {
        if (context.SelfType is { } type)
            return new BoundSelfExpression(syntax, type);

        _diagnostics.Report(DiagnosticDescriptors.Binder.SelfOutsideMember, syntax.Span);
        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Reports why <paramref name="name"/>, which means no value or only a top-level function, is
    /// no member that the code in a struct can use: it is only a parameter of the primary
    /// constructor (rule 4.4.9), or a generated member.
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportNameOfNoMember(string name, TextSpan span, BindingContext context)
    {
        if (context.SelfType is not { } type)
            return false;

        if (type.Constructor.Parameters.Any(parameter => parameter.Name == name))
            _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorParameterUsedInMember, span, name);
        else if (IsGeneratedMember(name))
            ReportGeneratedMember(name, span);
        else
            return false;

        return true;
    }

    private void ReportGeneratedMember(string name, TextSpan span) => ReportUnsupported(span, $"The member '{name}' of a struct");

    /// <summary>
    /// Describes a member in the body of a struct that is not supported yet, and where that is
    /// reported, or returns <see langword="null"/> for any other and for one that the parser has reported.
    /// </summary>
    private static (TextSpan Span, string Description)? DescribeUnsupportedMember(SyntaxNode member) => member switch
    {
        ErrorNode => null,
        FunctionDeclaration { TypeParameters: { } typeParameters } => (typeParameters.Span, "A generic method"),
        FunctionDeclaration => null,
        PropertyDeclaration => (member.Span, "A property in a struct body"),
        InitializerDeclaration => (member.Span, "An 'init' in a struct"),
        SubscriptDeclaration => (member.Span, "A subscript"),
        _ => (member.Span, $"{Capitalize(member.DescriptionWithArticle)} in a struct"),
    };

    /// <summary>
    /// Reports the modifiers of a struct, a constructor parameter or a method that do nothing yet. A
    /// declaration is <c>public</c> with and without that modifier until there is visibility.
    /// </summary>
    private void CheckModifiers(ImmutableArray<Modifier> modifiers, bool isMethod = false)
    {
        foreach (var modifier in modifiers)
        {
            if (modifier.Kind == ModifierKind.Mutating && isMethod)
                ReportUnsupported(modifier.Span, "A 'mutating' method");
            else if (modifier.Kind == ModifierKind.Mutating)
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

        // A member that the body declares has been reported there, or by the parser.
        if (type.Declaration.Members.Any(member => NameOf(member) == name))
            return null;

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
    private bool CheckHasText(BoundExpression value)
    {
        if (value.Type is not StructSymbol)
            return true;

        ReportUnsupported(value.Syntax!.Span, "The text of a struct");
        return false;
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> is a struct read from a property of a struct that the
    /// program declares, or a field of one, so that it is a copy that a change would be lost in.
    /// </summary>
    private static bool IsReadFromStruct(BoundExpression value) => value switch
    {
        BoundCallExpression { Function: AccessorSymbol } => true,
        BoundFieldExpression { Receiver: { Type.IsValueType: true } receiver } => IsReadFromStruct(receiver),
        _ => false,
    };
}
