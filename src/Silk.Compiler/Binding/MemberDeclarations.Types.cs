using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.VisibilityChecks;

namespace Silk.Compiler.Binding;

/// <summary>
/// The order in which the members of a type and the top level are declared, and the primary constructors.
/// </summary>
internal sealed partial class MemberDeclarations
{
    /// <summary>
    /// Declares the members that have the name of a type nested beside them as failed, because what such a name means is not known.
    /// </summary>
    public void DeclareMembersNamedLikeTypes()
    {
        foreach (var type in types.InOrder.OfType<ClassSymbol>())
        {
            foreach (var name in type.Declaration.NamesOfMembers.Intersect(type.NestedTypes.Select(static nested => nested.Name)))
                unknown.Add(type, name);
        }
    }

    /// <summary>
    /// Declares the members of <paramref name="type"/>: its primary constructor, if it has one, whose
    /// <c>let</c> and <c>var</c> parameters are properties, and the properties, methods and additional
    /// constructors of its body. Reports what is not yet supported in the declaration.
    /// </summary>
    public void DeclareMembers(DeclaredTypeSymbol type)
    {
        var declaration = type.Declaration;
        modifierChecks.Check(diagnostics, declaration.Modifiers, ModifierRules.KindOf(type), type.DeclaringType);

        List<ParameterSymbol> parameters = [];
        var properties = ImmutableArray.CreateBuilder<PropertySymbol?>();
        HashSet<string> seen = [];
        var scope = types.MembersOf(type);
        if (type is InterfaceSymbol && declaration.PrimaryConstructor is { } primaryConstructor)
        {
            ReportNotInInterface(primaryConstructor.Span, "a primary constructor");
            foreach (var parameter in primaryConstructor.Parameters.Where(static parameter => parameter.IsProperty))
                unknown.Add(type, parameter.Name.Value as string ?? "");
        }

        foreach (var syntax in type is InterfaceSymbol ? [] : declaration.PrimaryConstructor?.Parameters ?? [])
        {
            var reported = diagnostics.Count;
            if (syntax.ExplicitInterface is null)
                modifierChecks.Check(diagnostics, syntax.Modifiers, syntax.IsProperty ? DeclarationKind.PropertyParameter : DeclarationKind.PlainParameter, type, syntax.Name);
            else
                ReportExplicitPropertyInConstructor(syntax, syntax.ExplicitInterface, type);
            var parameter = BindParameter(syntax.Name, syntax.Type, syntax.VarargModifier, refModifier: null, syntax.DefaultValue is not null, parameters.Count, seen, scope);
            parameters.Add(parameter);
            var property = syntax.IsProperty && syntax.ExplicitInterface is null ? new PropertySymbol(type, syntax, parameter.Type) : null;
            properties.Add(property);
            if (property is not null)
            {
                CheckPropertyName(property, type);
                // A second one of the name has been reported with the parameters.
                scope.TryDeclareValue(property);
            }

            // One with a modifier is meant to be a property too.
            if ((syntax.IsProperty || syntax.Modifiers.Any()) && (parameter.Type == TypeSymbol.Error || diagnostics.HasErrorsAfter(reported)))
                unknown.Add(type, syntax.Name.Value as string ?? "");
        }

        // Without any constructor, a type has one without parameters.
        if (type is not InterfaceSymbol && (declaration.PrimaryConstructor is not null || !declaration.Members.Any(static member => member is ConstructorDeclaration)))
        {
            type.DefinePrimaryConstructor(parameters, properties.DrainToImmutable());
            CheckShownTypes(diagnostics, unknown, type.Constructors[0], modifiers: [], (declaration.PrimaryConstructor?.Parameters ?? []).Select(static parameter => parameter.Type), returnType: null);
        }

        (type as StructSymbol)?.DefineCopy();
        foreach (var method in type.CommonMethods.Where(static method => method.HasFailedParameters))
            unknown.Add(type, method.Name);

        // Those of a generic type belong to what has been reported.
        foreach (var constraint in declaration.TypeParameters is null ? declaration.Constraints : [])
            ReportUnsupported(constraint.Span, $"A constraint on {type.KindNameWithArticle}");

        // Members that failed are declared first, so that their names mean them before any other.
        foreach (var member in declaration.Members.Where(member => !IsSupported(member)))
        {
            var nested = TypeDeclarations.NameOf(member);
            if (nested is not null || member is ExtensionDeclaration)
            {
                // It has members of its own, which are bound like those of any other type.
                if (type is ClassSymbol && member is TypeDeclaration inner && TypeDeclarations.IsSupported(inner))
                    continue;

                if (type is ClassSymbol)
                    ReportUnsupported(member.Span, DescribeNestedDeclaration(member));
                else if (nested is { Span: var nestedSpan } && type is InterfaceSymbol)
                    ReportNotInInterface(nestedSpan, "a nested type");
                else if (nested is { } nestedName)
                    diagnostics.Report(DiagnosticDescriptors.Binder.TypeInStruct, nestedName.Span, nestedName.Value as string ?? "");

                modifierChecks.CheckWithoutRules(diagnostics, member.Children.OfType<Modifier>());
                continue;
            }

            if (DescribeUnsupportedMember(member, type) is var (kind, span, description))
            {
                modifierChecks.Check(diagnostics, member.Children.OfType<Modifier>(), kind, type, (member as FunctionDeclaration)?.Name);
                ReportUnsupported(span, description);
            }

            // One that implements a member of an interface explicitly fails by its name too.
            Token? name = member switch
            {
                FunctionDeclaration function => function.Name,
                PropertyDeclaration property => property.Name,
                _ => null,
            };
            if (name?.Value is string failed)
                unknown.Add(type, failed);
        }

        foreach (var property in declaration.Members.Where(IsSupported).OfType<PropertyDeclaration>())
            DeclareMember(type, property.Name, () => DeclareProperty(property, type));

        foreach (var method in declaration.Members.Where(IsSupported).OfType<FunctionDeclaration>())
            DeclareMember(type, method.Name, () => DeclareFunction(method, type));

        foreach (var constructor in declaration.Members.Where(IsSupported).OfType<ConstructorDeclaration>())
        {
            if (type is InterfaceSymbol)
                ReportNotInInterface(constructor.InitKeyword.Span, "a constructor");
            else
                DeclareConstructor(constructor, type);
        }

        foreach (var block in declaration.Members.Where(IsSupported).OfType<InitializerBlock>())
        {
            if (type is InterfaceSymbol)
                ReportNotInInterface(block.InitKeyword.Span, "an 'init' block");
            else
                modifierChecks.Check(diagnostics, block.Modifiers, DeclarationKind.InitializerBlock, type);
        }

        // Those of a class or struct come after its own, which it does not have yet (see MemberChecks.BindOverrides).
        if (type is InterfaceSymbol)
            types.DeclareMethodsOfAny(type);

        bool IsSupported(SyntaxNode member)
            => member is FunctionDeclaration or PropertyDeclaration or ConstructorDeclaration or InitializerBlock
                && DescribeUnsupportedMember(member, type) is null;
    }

    /// <summary>Declares the properties and functions at the top level, and reports what is not yet supported there.</summary>
    public void DeclareTopLevel(CompilationUnit unit)
    {
        // Properties come before functions, as in a type (see IsNameFree).
        foreach (var property in unit.Declarations.OfType<PropertyDeclaration>())
            DeclareProperty(property, type: null);
        foreach (var declaration in unit.Declarations)
        {
            switch (declaration)
            {
                case PropertyDeclaration:
                case TypeDeclaration type when TypeDeclarations.IsSupported(type):
                    break;
                case FunctionDeclaration function:
                    DeclareFunction(function, type: null);
                    break;
                default:
                    ReportUnsupported(declaration.Span, $"A top-level {declaration.Description}");
                    break;
            }
        }

        // Generic functions, which have been reported, come last, so that another declaration of the name keeps its meaning.
        foreach (var generic in unit.Declarations.OfType<FunctionDeclaration>().Where(static function => function.TypeParameters is not null))
            DeclareGenericFunction(generic);
    }

    /// <summary>
    /// Reports that <paramref name="parameter"/>, a property of the primary constructor of <paramref name="type"/>, has
    /// <paramref name="explicitInterface"/> before its name. The constructor has no name for such a parameter that a call
    /// could use.
    /// </summary>
    private void ReportExplicitPropertyInConstructor(PrimaryConstructorParameter parameter, ExplicitInterface explicitInterface, DeclaredTypeSymbol type)
    {
        modifierChecks.CheckWithoutRules(diagnostics, parameter.Modifiers);
        diagnostics.Report(
            DiagnosticDescriptors.Binder.ExplicitPropertyInConstructor, parameter.Name.Span, $"{WrittenNames.AsWritten(explicitInterface.Type, source)}.{parameter.Name.Value}", type.Name);
    }

    /// <summary>
    /// Runs <paramref name="declare"/>, which declares the member <paramref name="name"/> of <paramref name="type"/>, and
    /// calls <see cref="UnknownMembers.Add"/> if that reports an error.
    /// </summary>
    private void DeclareMember(DeclaredTypeSymbol type, Token name, Action declare)
    {
        var reported = diagnostics.Count;
        declare();
        if (diagnostics.HasErrorsAfter(reported))
            unknown.Add(type, name.Value as string ?? "");
    }

    /// <summary>
    /// Describes a member in the body of <paramref name="type"/> that is not supported yet, what its
    /// modifiers are on, and where that is reported, or returns <see langword="null"/> for one that is
    /// supported.
    /// </summary>
    private static (DeclarationKind Declaration, TextSpan Span, string Description)? DescribeUnsupportedMember(SyntaxNode member, DeclaredTypeSymbol type) => member switch
    {
        FunctionDeclaration { TypeParameters: { } typeParameters } => (DeclarationKind.Method, typeParameters.Span, "A generic method"),
        FunctionDeclaration or PropertyDeclaration or ConstructorDeclaration or InitializerBlock => null,
        SubscriptDeclaration => (DeclarationKind.Subscript, member.Span, "A subscript"),
        _ => throw new UnreachableException($"The body of a {type.KindName} has no {member.Description}."),
    };

    /// <summary>
    /// Describes <paramref name="declaration"/>, in the body of a class: an enum, an object or an extension
    /// block, which is not supported yet.
    /// </summary>
    private static string DescribeNestedDeclaration(SyntaxNode declaration) => declaration switch
    {
        EnumDeclaration => "A nested enum",
        TypeDeclaration type => $"A nested {type.Keyword.Value}",
        ExtensionDeclaration => "A nested extension block",
        _ => throw new UnreachableException($"The body of a class has no {declaration.Description}."),
    };
}
