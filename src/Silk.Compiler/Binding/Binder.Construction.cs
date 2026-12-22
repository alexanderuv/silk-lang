using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// The code that creates the objects of a class or struct (rules 4.6 to 4.6.4): its constructors, and
/// the property initializers and initializer blocks that run in them. Flow analysis checks that it
/// assigns every property before it uses the object.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Declares the additional constructor <paramref name="syntax"/> of <paramref name="type"/>, or
    /// reports that an earlier one, the primary one included, has the same parameter types (rule 4.17.1).
    /// </summary>
    private void BindConstructorDeclaration(ConstructorDeclaration syntax, DeclaredTypeSymbol type)
    {
        CheckModifiers(syntax.Modifiers, ModifierTarget.Constructor, type);
        var parameters = BindParameters(syntax.Parameters, _memberScopes[type]);
        var constructor = new ConstructorSymbol(type, parameters, [.. parameters.Select(static _ => (PropertySymbol?)null)], syntax);
        if (FindDuplicate(constructor) is { } earlier)
        {
            ReportDuplicate(constructor, syntax.InitKeyword.Span, earlier);
            return;
        }

        type.AddConstructor(constructor);

        // One that starts with 'self.init(...)' is reported there.
        if (type.PrimaryConstructor is not null && !StartsWithDelegation(syntax))
            ReportUnsupported(syntax.InitKeyword.Span, $"An 'init(...)' constructor in a {type.KindName} with a primary constructor");
    }

    /// <summary>
    /// Binds the constructors of <paramref name="type"/> and what they run.
    /// </summary>
    private BoundDeclaredType BindConstruction(DeclaredTypeSymbol type)
    {
        BoundConstructor[] constructors = [.. type.Constructors.Select(BindConstructor)];
        var initializers = BindInitializers(type);

        // An 'init' that the parser abandoned may assign any property of the body.
        ImmutableArray<PropertySymbol> propertiesToAssign =
        [
            .. type.Properties.Where(property => property.HasBackingField
                && property.Type != TypeSymbol.Error
                && !_propertiesWithUnknownValues.Contains(property)
                && (property.Declaration is null || !MayHaveOtherConstructors(type))),
        ];
        return new BoundDeclaredType(type, constructors, initializers, propertiesToAssign);
    }

    /// <summary>
    /// Binds the default values and the body of <paramref name="constructor"/>. In the body its
    /// parameters hide the members of their names.
    /// </summary>
    private BoundConstructor BindConstructor(ConstructorSymbol constructor)
    {
        var type = constructor.DeclaringType;
        if (constructor.Syntax is not { } syntax)
        {
            var parameters = type.Declaration.PrimaryConstructor?.Parameters ?? [];
            var primaryDefaults = BindDefaultValues(constructor, [.. parameters.Select(static parameter => parameter.DefaultValue)]);
            return new BoundConstructor(constructor, primaryDefaults, ConstantsOf(primaryDefaults), new BoundBlockStatement(null, []), delegates: false);
        }

        var defaults = BindDefaultValues(constructor, [.. syntax.Parameters.Select(static parameter => parameter.DefaultValue)]);
        var body = BindBlockOf(syntax.Body, BindingContext.ForFunction(constructor, DeclareParameters(constructor)));
        return new BoundConstructor(
            constructor, defaults, ConstantsOf(defaults), body, delegates: type.PrimaryConstructor is not null || StartsWithDelegation(syntax));
    }

    /// <summary>
    /// Gets whether the first statement of <paramref name="constructor"/> is <c>self.init(...)</c>.
    /// </summary>
    private static bool StartsWithDelegation(ConstructorDeclaration constructor)
        => constructor.Body.Statements is [ExpressionStatement { Expression: CallExpression { Callee: MemberAccessExpression { Target: SelfExpression } callee } }, ..]
            && IsCallOfConstructor(callee);

    /// <summary>
    /// Binds what every constructor of <paramref name="type"/> runs that does not delegate, after the
    /// primary one has given the properties that it declares their values: it stores the initializer of
    /// each property of the body in its backing field and runs the initializer blocks, together in
    /// source order (rules 4.6.2 and 4.22.4).
    /// </summary>
    private BoundBlockStatement BindInitializers(DeclaredTypeSymbol type)
    {
        List<BoundStatement> statements = [];
        var properties = _bodyProperties.GetValueOrDefault(type, []).ToDictionary(static property => DeclarationOf(property));
        foreach (var member in type.Declaration.Members)
        {
            if (member is InitializerBlock block && type is ClassSymbol)
                statements.Add(BindBlockOf(block.Body, CreateInitializerContext(type, "an 'init' block")));
            else if (member is PropertyDeclaration { Initializer: { } initializer } declaration && properties.TryGetValue(declaration, out var property))
                statements.Add(BindStoreOfInitializer(property, initializer));
        }

        return new BoundBlockStatement(null, statements);
    }

    private BoundStatement BindStoreOfInitializer(PropertySymbol property, Expression initializer)
    {
        // Inferring the type, if no use of the property has yet, binds the initializer, unless that nested too deeply.
        var propertyType = property.Type;
        ReportHeldInferenceDiagnostics(property);
        var value = _boundInitializers.GetValueOrDefault(property) ?? BindInitializer(property);
        return property.HasBackingField && propertyType != TypeSymbol.Error
            ? new BoundFieldAssignmentStatement(
                initializer, property.BackingField, new BoundSelfExpression(initializer, property.DeclaringType, isMutable: false), value)
            : new BoundExpressionStatement(initializer, value);
    }

    /// <summary>
    /// Creates the context of a property initializer or an initializer block of <paramref name="type"/>,
    /// which <paramref name="place"/> names. It sees the parameters of the primary constructor that are
    /// not properties, which hide the members of their names (rule 4.4.9).
    /// </summary>
    private BindingContext CreateInitializerContext(DeclaredTypeSymbol type, string place)
    {
        var scope = new FunctionScope(_memberScopes[type]);
        if (type.PrimaryConstructor is { } constructor)
        {
            foreach (var (parameter, declared) in constructor.Parameters.Zip(constructor.Properties))
            {
                if (declared is null)
                    scope.TryDeclareValue(parameter);
            }
        }

        return BindingContext.ForInitializer(type, scope, place);
    }

    /// <summary>
    /// Binds the statements of <paramref name="block"/>, the body of a constructor or of an initializer
    /// block, in the scope of <paramref name="context"/>, which it shares with the parameters.
    /// </summary>
    private BoundBlockStatement BindBlockOf(Block block, BindingContext context)
    {
        DeclareTypesOf(block, context);
        return new BoundBlockStatement(block, BindStatements(block.Statements, context));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> declares a constructor or initializer block that the parser
    /// abandoned, or constructors in a struct, which are not supported. Each has been reported, and
    /// which arguments create the type, and what is assigned then, is not known.
    /// </summary>
    private static bool MayHaveOtherConstructors(DeclaredTypeSymbol type)
        => type.Declaration.Members.Any(member => member is ErrorNode { Declaration: { Keyword: TokenKind.InitKeyword } }
            || member is ConstructorDeclaration && type is StructSymbol);
}
