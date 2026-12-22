using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The properties that the body of a class declares (section 4.8): their types, their initializers,
/// which run in the constructor, and the accessors that the program writes, where <c>field</c> is the
/// backing field.
/// </summary>
internal sealed partial class Binder
{
    private const string FieldName = "field";

    // The properties that the body of each class declares, in source order, also those whose name is
    // taken, whose initializers and accessors are still bound for their own errors.
    private readonly Dictionary<DeclaredTypeSymbol, List<PropertySymbol>> _bodyProperties = [];
    // The initializers bound to infer the types of properties, kept for the constructors.
    private readonly Dictionary<PropertySymbol, BoundExpression> _boundInitializers = [];
    // The methods named like the setter of a property whose type is inferred, which is known only once
    // every declaration is.
    private readonly List<(MethodSymbol Method, PropertySymbol Property)> _possibleSetterClashes = [];

    /// <summary>
    /// Declares the property <paramref name="syntax"/> in the body of <paramref name="type"/>, and
    /// reports what is wrong with its parts (rules 4.22.1 to 4.22.9). Its initializer and accessors
    /// are bound later, once every declaration is known.
    /// </summary>
    private void BindPropertyDeclaration(PropertyDeclaration syntax, DeclaredTypeSymbol type)
    {
        var (getter, setter) = (syntax.Accessors?.Getter, syntax.Accessors?.Setter);
        CheckModifiers(syntax.Modifiers, ModifierTarget.Property, type);
        CheckModifiers(getter?.Modifiers ?? [], ModifierTarget.Getter, type);
        CheckModifiers(setter?.Modifiers ?? [], ModifierTarget.Setter, type);
        if (syntax.ByKeyword is { } by)
            ReportUnsupported(by.Span, "A delegated property ('by')");

        var fieldInGetter = FindField(getter);
        var fieldInSetter = FindField(setter);
        var isGetterGenerated = getter?.Body is null;
        var hasBackingField = isGetterGenerated || fieldInGetter.IsUsed || fieldInSetter.IsUsed || setter is { Body: null };

        var isMutable = CheckKeyword(syntax, hasBackingField);
        var shape = new PropertyShape(
            isMutable, HasSetter: setter is not null || isMutable && (isGetterGenerated || fieldInGetter.IsUsed), hasBackingField);
        var property = CreateProperty(syntax, type, shape);

        // What a declared 'field' would have been meant for is not known.
        if (!fieldInGetter.IsDeclared && !fieldInSetter.IsDeclared)
            CheckInitializer(syntax, property, type);

        if (!_bodyProperties.TryGetValue(type, out var properties))
            _bodyProperties.Add(type, properties = []);
        properties.Add(property);
        if (type.FindProperty(property.Name) is not null || IsNameOfEarlierType(syntax.Name, type))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, property.DeclaredAt, property.Name);
            return;
        }

        CheckPropertyName(property);
        type.AddProperty(property);
        _memberScopes[type].AddValueCandidate(property);
    }

    /// <summary>
    /// Creates the symbol of the property <paramref name="syntax"/>, whose type is written or inferred
    /// from its initializer, or reports that there is neither (rule 4.22.9).
    /// </summary>
    private PropertySymbol CreateProperty(PropertyDeclaration syntax, DeclaredTypeSymbol type, PropertyShape shape)
    {
        if (syntax is { Type: null, Initializer: not null })
            return new PropertySymbol(type, syntax, shape, InferPropertyType, RecordInferenceCycle);

        var name = syntax.Name.Value as string ?? "";
        var propertyType = BindType(syntax.Type, _bodyScopes[type]);
        if (syntax.Type is null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingPropertyType, syntax.Name.Span, name);
        }
        else if (propertyType == TypeSymbol.Unit)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnitProperty, syntax.Name.Span, name);
            propertyType = TypeSymbol.Error;
        }

        return new PropertySymbol(type, syntax, shape, propertyType);
    }

    /// <summary>
    /// Checks that a property may be a <c>let</c> if it is one: it has no <c>set</c> and it has a
    /// backing field (rules 4.22.1 and 4.22.3).
    /// </summary>
    /// <returns>Whether it is a <c>var</c>, or is reported because it must be one.</returns>
    private bool CheckKeyword(PropertyDeclaration syntax, bool hasBackingField)
    {
        if (syntax.IsVar)
            return true;

        var name = syntax.Name.Value as string ?? "";
        if (syntax.Accessors?.Setter is { } setter)
            _diagnostics.Report(DiagnosticDescriptors.Binder.LetWithSetter, setter.Keyword.Span, name);
        else if (!hasBackingField)
            _diagnostics.Report(DiagnosticDescriptors.Binder.ComputedLet, syntax.Keyword.Span, name);
        else
            return false;

        return true;
    }

    /// <summary>
    /// Checks that <paramref name="property"/> has an initializer exactly when it needs one: not
    /// without a backing field (rule 4.22.3), and always with one and a custom setter (rule 4.22.4).
    /// Any other property may be assigned by an <c>init</c> block instead (rule 4.6.3).
    /// </summary>
    private void CheckInitializer(PropertyDeclaration syntax, PropertySymbol property, DeclaredTypeSymbol type)
    {
        if (syntax.Initializer is { } initializer)
        {
            if (!property.HasBackingField)
                _diagnostics.Report(DiagnosticDescriptors.Binder.InitializerWithoutBackingField, initializer.Span, property.Name);
            return;
        }

        if (!property.HasBackingField)
            return;

        // Nothing is known about how one of these gets its value. Each has been reported.
        if (syntax.Type is null
            || syntax.ByKeyword is not null
            || syntax.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Abstract))
        {
            return;
        }

        if (syntax.Accessors?.Setter is { Body: not null })
            _diagnostics.Report(DiagnosticDescriptors.Binder.CustomSetterWithoutInitializer, property.DeclaredAt, property.Name);
        // Whether an 'init' assigns it is not known until they are supported.
        else if (!DeclaresInitializer(type))
            _diagnostics.Report(DiagnosticDescriptors.Binder.PropertyNotInitialized, property.DeclaredAt, property.Name);
    }

    /// <summary>
    /// Reports that <paramref name="property"/> has a name that no property of its type can have: that of
    /// the type, or of a member that every type of the kind has (rules 4.4.7 and 4.9.4).
    /// </summary>
    private void CheckPropertyName(PropertySymbol property)
    {
        var type = property.DeclaringType;
        if (property.Name == type.Name)
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, property.DeclaredAt, type.Name);
        if (IsNameOfCommonMember(property.Name, type))
            _diagnostics.Report(DiagnosticDescriptors.Binder.PropertyNamedLikeCommonMember, property.DeclaredAt, property.Name, type.KindName);
        else if (IsNameOfMethodOfAny(property.Name))
            _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, property.DeclaredAt, property.Name, "method", TypeSymbol.Any.Name);
    }

    /// <summary>
    /// Finds out whether the program uses <c>field</c> in <paramref name="accessor"/>, and whether it
    /// declares a local or parameter of that name there, which is an error.
    /// </summary>
    private static (bool IsUsed, bool IsDeclared) FindField(PropertyAccessor? accessor)
    {
        if (accessor?.Body is not { } body)
            return default;

        var isUsed = false;
        var isDeclared = accessor.Parameter?.Name.Value is FieldName;
        Stack<SyntaxNode> pending = new([body]);
        while (pending.TryPop(out var node))
        {
            switch (node)
            {
                case IdentifierExpression identifier:
                    isUsed |= IsFieldKeyword(identifier.Identifier);
                    break;
                case LocalDeclarationStatement local:
                    isDeclared |= local.Name.Value is FieldName;
                    break;
                case ForStatement loop:
                    isDeclared |= loop.Variable.Value is FieldName;
                    break;
                // What the parser abandoned has been reported, and may have used it.
                case ErrorExpression abandoned:
                    isUsed |= abandoned.SkippedTokens.Any(IsFieldKeyword);
                    break;
                case ErrorNode abandoned:
                    isUsed |= abandoned.SkippedTokens.Any(IsFieldKeyword);
                    break;
            }

            foreach (var child in node.Children)
                pending.Push(child);
        }

        return (isUsed, isDeclared);
    }

    /// <summary>
    /// Gets whether <paramref name="token"/>, a name in an accessor, is the keyword <c>field</c>, also as
    /// <c>$field</c> in a string (rule 4.22). In backticks it is an ordinary name.
    /// </summary>
    private static bool IsFieldKeyword(Token token)
        => token.Kind == TokenKind.FieldKeyword || token is { Kind: TokenKind.InterpolatedIdentifier, Value: FieldName };

    /// <summary>
    /// Finds the value that <paramref name="syntax"/> names: in an accessor, <c>field</c> is the
    /// backing field of the property, unless something is declared with that name (see
    /// <see cref="TryDeclareLocal"/>).
    /// </summary>
    private static ValueSymbol? LookUpValue(IdentifierExpression syntax, BindingContext context)
    {
        var value = context.Scope.LookupValue(syntax.Name);
        return context.Function is AccessorSymbol { Property: var property }
            && IsFieldKeyword(syntax.Identifier)
            && value is not VariableSymbol
                ? property.BackingField
                : value;
    }

    /// <summary>
    /// Declares <paramref name="value"/>, a local or the parameter of a setter, in the scope of
    /// <paramref name="context"/>. Reports the name <c>field</c> in an accessor, where nothing can have it
    /// (rule 4.22), and declares it as a variable of the error type, so that its uses report nothing more.
    /// </summary>
    /// <returns>Whether the name was free, or is reported here.</returns>
    private bool TryDeclareLocal(Token name, ValueSymbol value, BindingContext context)
    {
        if (context.Function is not AccessorSymbol || name.Value is not FieldName)
            return context.Scope.TryDeclareValue(value);

        _diagnostics.Report(DiagnosticDescriptors.Binder.FieldDeclared, name.Span);
        context.Scope.TryDeclareValue(new VariableSymbol(FieldName, TypeSymbol.Error, isMutable: true));
        return true;
    }

    /// <summary>
    /// Gets the type of <paramref name="property"/>, which the program uses at <paramref name="use"/>,
    /// and infers it if this is the first use. Reports what a trial held back when it inferred it.
    /// </summary>
    private TypeSymbol TypeOf(PropertySymbol property, TextSpan use)
    {
        if (property.IsTypeInferred)
            RecordInferenceUse(use, property);
        var type = property.Type;
        ReportHeldInferenceDiagnostics(property);
        return type;
    }

    /// <summary>
    /// Infers the type of <paramref name="property"/> by binding its initializer. The symbol calls
    /// this on the first read of its type, which may come from inside another body being bound.
    /// </summary>
    private TypeSymbol InferPropertyType(PropertySymbol property)
    {
        // As for a function, this is found only once, so it is reported for good even from a trial.
        if (_nestingDepth + DeclarationOf(property).NestingDepth > Nesting.MaxDepth)
        {
            _programDiagnostics.Report(DiagnosticDescriptors.Binder.PropertyTypeInferenceTooDeep, property.DeclaredAt, property.Name);
            return TypeSymbol.Error;
        }

        var value = BindToInfer(property, () => BindInitializer(property));
        _boundInitializers.Add(property, value);
        if (_inInferenceCycles.Contains(property))
            return TypeSymbol.Error;
        if (value.Type != TypeSymbol.Unit)
            return value.Type;

        _programDiagnostics.Report(DiagnosticDescriptors.Binder.UnitProperty, property.DeclaredAt, property.Name);
        return TypeSymbol.Error;
    }

    /// <summary>
    /// Binds the initializer of <paramref name="property"/>. It sees the constructor parameters that are
    /// not properties, which hide the members of their names (rule 4.4.9).
    /// </summary>
    private BoundExpression BindInitializer(PropertySymbol property)
    {
        var constructor = property.DeclaringType.Constructor;
        var scope = new FunctionScope(_bodyScopes[property.DeclaringType]);
        foreach (var (parameter, declared) in constructor.Parameters.Zip(constructor.Properties))
        {
            if (declared is null)
                scope.TryDeclareValue(parameter);
        }

        var syntax = DeclarationOf(property).Initializer ?? throw new UnreachableException($"Property '{property.Name}' has no initializer.");
        var context = BindingContext.ForInitializer(property, scope);
        return property.IsTypeInferred
            ? BindExpression(syntax, context)
            : BindConversion(BindExpression(syntax, context, ExpressionUse.Expecting(property.Type)), property.Type);
    }

    private static PropertyDeclaration DeclarationOf(PropertySymbol property)
        => property.Declaration ?? throw new UnreachableException($"Property '{property.Name}' is a constructor parameter.");

    /// <summary>
    /// Binds what the constructor of <paramref name="type"/> does after it has given the properties
    /// that it declares their values: it stores the initializer of each property of the body in its
    /// backing field, in source order (rules 4.6.2 and 4.22.4).
    /// </summary>
    private BoundBlockStatement BindInitializers(DeclaredTypeSymbol type)
    {
        List<BoundStatement> statements = [];
        foreach (var property in _bodyProperties.GetValueOrDefault(type, []))
        {
            if (DeclarationOf(property).Initializer is not { } initializer)
                continue;

            // Inferring the type, if no use of the property has yet, binds the initializer, unless that nested too deeply.
            var propertyType = property.Type;
            ReportHeldInferenceDiagnostics(property);
            var value = _boundInitializers.GetValueOrDefault(property) ?? BindInitializer(property);
            statements.Add(property.HasBackingField && propertyType != TypeSymbol.Error
                ? new BoundFieldAssignmentStatement(initializer, property.BackingField, new BoundSelfExpression(initializer, type, isMutable: false), value)
                : new BoundExpressionStatement(initializer, value));
        }

        return new BoundBlockStatement(null, statements);
    }

    /// <summary>
    /// Binds the accessors that the program writes for the properties of <paramref name="type"/>.
    /// </summary>
    private IEnumerable<BoundFunction> BindAccessors(DeclaredTypeSymbol type)
    {
        foreach (var property in _bodyProperties.GetValueOrDefault(type, []).Where(static property => property.HasCustomAccessor))
        {
            // The accessors have the type of the property.
            _ = property.Type;
            foreach (var accessor in new[] { property.Getter, property.Setter })
            {
                if (accessor?.Syntax is { } syntax)
                    yield return BindAccessor(accessor, syntax);
            }
        }
    }

    private BoundFunction BindAccessor(AccessorSymbol accessor, PropertyAccessor syntax)
    {
        var context = BindingContext.ForFunction(accessor, new FunctionScope(CodeScopeOf(accessor)));
        if (syntax.Parameter is { } parameter)
        {
            TryDeclareLocal(parameter.Name, accessor.Parameters[0], context);
            CheckSetterParameterType(parameter, accessor.Property);
        }

        var body = BindFunctionBodyStatements(syntax, syntax.Body, context, out _);
        var parameters = accessor.Parameters;
        return new BoundFunction(accessor, parameters, body, new BoundExpression?[parameters.Count], new ConstantValue?[parameters.Count]);
    }

    /// <summary>
    /// Checks that the type of <paramref name="parameter"/>, if it is written, is that of
    /// <paramref name="property"/> (rule 4.22.5).
    /// </summary>
    private void CheckSetterParameterType(SetterParameter parameter, PropertySymbol property)
    {
        if (parameter.Type is null)
            return;

        var type = BindType(parameter.Type, _bodyScopes[property.DeclaringType]);
        if (type == property.Type || type == TypeSymbol.Error || property.Type == TypeSymbol.Error)
            return;

        var (expected, _) = TypeNames.Of(property.Type, type);
        _diagnostics.Report(DiagnosticDescriptors.Binder.SetterParameterType, parameter.Type.Span, expected);
    }

    /// <summary>
    /// Reads <paramref name="property"/> of <paramref name="receiver"/>, or reports that an initializer
    /// cannot use it yet.
    /// </summary>
    /// <param name="syntax">The use of the property.</param>
    /// <param name="name">Where the property is named.</param>
    /// <param name="property">The property, whose type is known.</param>
    /// <param name="receiver">The object or struct whose property it is.</param>
    /// <param name="context">The context of the use.</param>
    private BoundExpression BindPropertyRead(
        Expression syntax, TextSpan name, PropertySymbol property, BoundExpression receiver, BindingContext context)
        => property.Type == TypeSymbol.Error || !CheckIsAssigned(name, property, receiver, isRead: true, context)
            ? new BoundErrorExpression(syntax)
            : ReadMember(syntax, StorageOf(property, context), receiver);

    /// <summary>
    /// Checks that <paramref name="property"/> of <paramref name="receiver"/> can be used where the
    /// initializers of the object may not all have run, or reports why not (rule 4.6.3): it has a
    /// custom accessor, which may use any property, or its own initializer comes later.
    /// </summary>
    private bool CheckIsAssigned(TextSpan name, PropertySymbol property, BoundExpression receiver, bool isRead, BindingContext context)
    {
        if (context.InitializerOf is not { } initialized || receiver is not BoundSelfExpression)
            return true;
        if (property.HasCustomAccessor)
            return CheckObjectIsAssigned(name, property.Name, context);

        // One without an initializer is assigned by the constructor, or has been reported.
        if (!isRead || property.Declaration?.Initializer is null || property.DeclaredAt.Start < initialized.DeclaredAt.Start)
            return true;

        _diagnostics.Report(DiagnosticDescriptors.Binder.PropertyUsedBeforeAssigned, name, property.Name);
        return false;
    }

    /// <summary>
    /// Checks that every property of <c>self</c> is assigned, so that code may use
    /// <paramref name="member"/> of it, or <c>self</c> itself, in any way. In a property initializer
    /// at least that property is not (rule 4.6.3).
    /// </summary>
    private bool CheckObjectIsAssigned(TextSpan span, string member, BindingContext context)
    {
        if (context.InitializerOf is not { } initialized)
            return true;

        _diagnostics.Report(DiagnosticDescriptors.Binder.UsedBeforeObjectAssigned, span, member, initialized.Name);
        return false;
    }
}
