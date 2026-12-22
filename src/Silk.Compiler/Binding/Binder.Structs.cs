using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The structs that the program declares (section 4.2). Their names are declared first and their
/// members next, before any function body is bound, so a struct can be used before its declaration.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// The .NET class that holds the top-level functions (rule 4.3.6).
    /// </summary>
    private const string ProgramClassName = "Program";

    // The types that the program declares, by name. The name of one whose declaration failed, or
    // that is declared twice, is here as an erroneous type, so that its uses report nothing more.
    private readonly Dictionary<string, TypeSymbol> _declaredTypes = new(StringComparer.Ordinal);
    // The structs in source order, also those whose name is declared twice.
    private readonly List<StructSymbol> _structs = [];

    /// <summary>
    /// Declares the names of the structs of <paramref name="unit"/>.
    /// </summary>
    private void DeclareStructNames(CompilationUnit unit)
    {
        foreach (var declaration in unit.Declarations.OfType<StructDeclaration>())
        {
            var name = declaration.Name.Value as string ?? "";
            if (name == ProgramClassName)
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
                type = @struct;
            }

            // Which of two declarations a use of their name means is not known.
            if (!_declaredTypes.TryAdd(name, type))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, declaration.Name.Span, name);
                _declaredTypes[name] = TypeSymbol.Error;
            }
        }
    }

    /// <summary>
    /// Binds the primary constructor of <paramref name="struct"/>, whose <c>let</c> and
    /// <c>var</c> parameters are its properties, and reports what is not yet supported in the
    /// declaration.
    /// </summary>
    private void BindStructMembers(StructSymbol @struct)
    {
        var declaration = @struct.Declaration;
        CheckModifiers(declaration.Modifiers);

        List<ParameterSymbol> parameters = [];
        var properties = ImmutableArray.CreateBuilder<PropertySymbol?>();
        HashSet<string> seen = [];
        foreach (var syntax in declaration.PrimaryConstructor?.Parameters ?? [])
        {
            CheckModifiers(syntax.Modifiers);
            if (syntax.EqualsToken is { } equals)
                ReportUnsupported(TextSpan.FromBounds(equals.Span.Start, syntax.Span.End), "A default value of a constructor parameter");

            var parameter = BindParameter(syntax.Name, syntax.Type, syntax.VarargModifier, refModifier: null, syntax.DefaultValue is not null, parameters.Count, seen);
            parameters.Add(parameter);
            properties.Add(syntax.IsProperty ? new PropertySymbol(@struct, parameter.Name, parameter.Type, syntax.IsVar, syntax.Name.Span) : null);
        }

        @struct.DefineMembers(parameters, properties.DrainToImmutable());

        foreach (var baseType in declaration.DelegationSpecifiers)
            ReportUnsupported(baseType.Span, "An interface on a struct");
        foreach (var constraint in declaration.Constraints)
            ReportUnsupported(constraint.Span, "A constraint on a struct");
        foreach (var member in declaration.Members)
        {
            if (DescribeUnsupportedMember(member) is { } description)
                ReportUnsupported(member.Span, description);
        }
    }

    /// <summary>
    /// Describes a member in the body of a struct, none of which is supported yet, or returns
    /// <see langword="null"/> for one that the parser has reported.
    /// </summary>
    private static string? DescribeUnsupportedMember(SyntaxNode member) => member switch
    {
        ErrorNode => null,
        FunctionDeclaration => "A method in a struct",
        PropertyDeclaration => "A property in a struct body",
        InitializerDeclaration => "An 'init' in a struct",
        SubscriptDeclaration => "A subscript",
        _ => $"{Capitalize(member.DescriptionWithArticle)} in a struct",
    };

    /// <summary>
    /// Reports each property that makes a struct contain itself, which .NET cannot lay out.
    /// </summary>
    private void ReportStructsThatContainThemselves()
    {
        foreach (var property in _structs.SelectMany(static type => type.Properties))
        {
            if (property.Type is StructSymbol type && Contains(type, property.DeclaringType))
                ReportUnsupported(property.DeclaredAt, "A struct that contains itself");
        }

        static bool Contains(StructSymbol outer, StructSymbol inner)
        {
            HashSet<StructSymbol> seen = [outer];
            Stack<StructSymbol> pending = new([outer]);
            while (pending.TryPop(out var type))
            {
                if (type == inner)
                    return true;

                foreach (var part in type.Properties.Select(static property => property.Type).OfType<StructSymbol>())
                {
                    if (seen.Add(part))
                        pending.Push(part);
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Reports the modifiers of a struct or a constructor parameter that do nothing yet. A
    /// declaration is <c>public</c> with and without that modifier until there is visibility.
    /// </summary>
    private void CheckModifiers(ImmutableArray<Modifier> modifiers)
    {
        foreach (var modifier in modifiers)
        {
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

        // A member that the body declares has been reported there, or by the parser.
        if (type.Declaration.Members.Any(member => NameOf(member) == name))
            return null;

        if (name is "Equals" or "GetHashCode" or "ToString" or "GetType" or "Copy")
            ReportUnsupported(span, $"The member '{name}' of a struct");
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownMember, span, type.Name, name);
        return null;

        static string? NameOf(SyntaxNode member) => member switch
        {
            FunctionDeclaration function => function.Name.Value as string,
            PropertyDeclaration property => property.Name.Value as string,
            ErrorNode error => error.Declaration?.NameText,
            _ => null,
        };
    }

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
