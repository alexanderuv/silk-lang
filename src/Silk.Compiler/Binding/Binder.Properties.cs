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
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The properties that the body of a type, or the top level, declares: their types,
/// their initializers, and the accessors that the program writes, where <c>field</c> is the backing field.
/// </summary>
internal sealed partial class Binder
{
    private const string FieldName = "field";

    // The properties that the body of each type declares, in source order, also those whose name is
    // taken, whose initializers and accessors are still bound for their own errors.
    private readonly Dictionary<DeclaredTypeSymbol, List<PropertySymbol>> _bodyProperties = [];
    // Those that the top level declares.
    private readonly List<PropertySymbol> _topLevelProperties = [];
    // The properties that have an error which hides how they get their value.
    private readonly HashSet<PropertySymbol> _propertiesWithUnknownValues = [];
    // The initializers bound to infer the types of properties, kept for the constructors.
    private readonly Dictionary<PropertySymbol, BoundExpression> _boundInitializers = [];
    // The methods and functions named like the setter of a property whose type is inferred, which is
    // known only once every declaration is.
    private readonly List<(FunctionSymbol Function, PropertySymbol Property)> _possibleSetterClashes = [];
    // The setters that change their struct and are not 'mutating'.
    private readonly HashSet<AccessorSymbol> _settersMissingMutating = [];

    /// <summary>
    /// Declares the property <paramref name="syntax"/> in the body of <paramref name="type"/>, or at the
    /// top level if it is <see langword="null"/>, and reports what is wrong with its parts.
    /// Its initializer and accessors are bound later, once every declaration is known.
    /// </summary>
    private void BindPropertyDeclaration(PropertyDeclaration syntax, DeclaredTypeSymbol? type)
    {
        var (getter, setter) = (syntax.Accessors?.Getter, syntax.Accessors?.Setter);
        ExplicitTarget? explicitTarget = null;
        if (syntax.ExplicitInterface is { } explicitInterface && type is not null)
        {
            explicitTarget = BindExplicitInterface(explicitInterface, syntax.Name, syntax.Modifiers, "An extension property", type);
            if (explicitTarget is null)
                return;
        }

        var modifiers = CheckModifiers(syntax.Modifiers, ModifierTarget.Property, type, syntax.Name, explicitTarget?.Name);
        CheckModifiers(getter?.Modifiers ?? [], ModifierTarget.Getter, type, explicitName: explicitTarget?.Name);
        CheckModifiers(setter?.Modifiers ?? [], ModifierTarget.Setter, type, explicitName: explicitTarget?.Name);
        if (syntax.ByKeyword is { } by)
            ReportUnsupported(by.Span, "A delegated property ('by')");

        // An abstract property has neither a backing field nor bodies in which 'field' could mean one. One of an
        // interface never has the field, so there a use of 'field' is an error.
        var isInInterface = type is InterfaceSymbol;
        var isAbstract = isInInterface
            ? syntax.Accessors is null or { Getter.Body: null, Setter.Body: null } or { Getter: null, Setter.Body: null } or { Getter.Body: null, Setter: null }
            : type is ClassSymbol && explicitTarget is null && syntax.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Abstract);
        var fieldInGetter = isAbstract ? default : FindField(getter);
        var fieldInSetter = isAbstract ? default : FindField(setter);
        var hasUnknownAccessors = syntax.HasUnknownAccessors;
        var isGetterGenerated = getter is null ? !hasUnknownAccessors : getter.Body is null;
        var isStored = !isAbstract && !isInInterface && (isGetterGenerated || fieldInGetter.IsUsed || fieldInSetter.IsUsed || setter is { Body: null });
        var mayBeStored = !isAbstract && !isStored && (hasUnknownAccessors || fieldInGetter.MayBeUsed || fieldInSetter.MayBeUsed);

        // An unknown setter cannot give a backing field to a 'let' with a getter, because a 'let' has no setter.
        var mayBeLet = isAbstract || isStored || fieldInGetter.MayBeUsed || fieldInSetter.MayBeUsed || (hasUnknownAccessors && getter is null);
        var isMutable = CheckKeyword(syntax, mayBeLet);
        var hasSetter = setter is not null || isMutable && (hasUnknownAccessors || isGetterGenerated || fieldInGetter.MayBeUsed);
        var shape = new PropertyShape(isMutable, hasSetter, HasBackingField: isStored || mayBeStored, MayLackBackingField: mayBeStored);
        var property = CreateProperty(syntax, type, shape, explicitTarget?.Name);
        // In a struct or at the top level, the modifiers have been reported.
        var overridable = type is ClassSymbol ? modifiers.Find(static modifier => modifier.Kind is ModifierKind.Open or ModifierKind.Abstract) : null;
        if (overridable is { Kind: ModifierKind.Abstract })
            CheckAbstractProperty(syntax, overridable);
        if (isInInterface)
            CheckInterfaceProperty(syntax, property, fieldInGetter.UsedAt ?? fieldInSetter.UsedAt);
        // What the setter of an override overrides is not known yet (see BindPropertyOverride).
        else if (explicitTarget is null && !property.IsOverride && CheckSetterVisibility(property) && overridable is not null)
            CheckSetterIsNotPrivate(property, overridable);

        // What a declared 'field' would have been meant for is not known, nor is whether a property that only
        // such code or code that the parser abandoned may store needs a value. One with unknown accessors may
        // have a setter that uses 'field'.
        if (fieldInGetter.IsDeclared || fieldInSetter.IsDeclared || mayBeStored || hasUnknownAccessors || !CheckInitializer(syntax, property))
            _propertiesWithUnknownValues.Add(property);

        BodyPropertiesOf(type).Add(property);
        if (explicitTarget is { } target)
        {
            AddExplicitMember(type!, property, target);
            return;
        }

        if (FindDeclaredProperty(type, property.Name) is not null || IsNameOfEarlierType(syntax.Name, type))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, property.DeclaredAt, property.Name);
            return;
        }

        if (type is null)
        {
            _topLevelScope.AddValueCandidate(property);
            return;
        }

        CheckPropertyName(property, type);
        type.AddProperty(property);
        _memberScopes[type].AddValueCandidate(property);
    }

    /// <summary>
    /// Gets the properties that the body of <paramref name="type"/> declares, or the top level if it is
    /// <see langword="null"/>, to which others can be added.
    /// </summary>
    private List<PropertySymbol> BodyPropertiesOf(DeclaredTypeSymbol? type)
    {
        if (type is null)
            return _topLevelProperties;

        if (!_bodyProperties.TryGetValue(type, out var properties))
            _bodyProperties.Add(type, properties = []);
        return properties;
    }

    /// <summary>
    /// Finds the property <paramref name="name"/> that <paramref name="type"/> has declared so far, or
    /// the top level if it is <see langword="null"/>.
    /// </summary>
    private PropertySymbol? FindDeclaredProperty(DeclaredTypeSymbol? type, string name)
        => type is null ? _topLevelScope.LookupLocalValueCandidates(name).OfType<PropertySymbol>().FirstOrDefault() : type.FindProperty(name);

    /// <summary>
    /// Creates the symbol of the property <paramref name="syntax"/>, whose type is written or inferred
    /// from its initializer, or reports that there is neither. It has <paramref name="explicitName"/> if it
    /// implements one of an interface explicitly.
    /// </summary>
    private PropertySymbol CreateProperty(PropertyDeclaration syntax, DeclaredTypeSymbol? type, PropertyShape shape, ExplicitName? explicitName)
    {
        if (syntax is { Type: null, Initializer: not null })
        {
            // The initializer is an error in an interface, so what it means does not matter.
            return type is InterfaceSymbol
                ? new PropertySymbol(type, syntax, shape, TypeSymbol.Error, explicitName)
                : new PropertySymbol(type, syntax, shape, InferPropertyType, explicitName);
        }

        var name = explicitName?.Name ?? syntax.Name.Value as string ?? "";
        var propertyType = BindType(syntax.Type, BodyScopeOf(type));
        if (syntax.Type is null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingPropertyType, syntax.Name.Span, name);
        }
        else if (propertyType == TypeSymbol.Unit)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnitProperty, syntax.Name.Span, name);
            propertyType = TypeSymbol.Error;
        }

        var property = new PropertySymbol(type, syntax, shape, propertyType, explicitName);
        DeclareIfTypeUnknown(property);
        // An override has the visibility of what it overrides, which is not known yet (see BindPropertyOverride).
        if (!property.IsOverride)
            CheckWrittenType(property);
        return property;
    }

    /// <summary>
    /// Checks that a property may be a <c>let</c> if it is one: it has no <c>set</c> and it has a
    /// backing field. A <c>let</c> whose <c>set</c> may be in broken text may have to
    /// be a <c>var</c>.
    /// </summary>
    /// <returns>Whether it is a <c>var</c>, or must be one, which is reported if it is known.</returns>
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
            return syntax.HasUnknownAccessors;

        return true;
    }

    /// <summary>
    /// Checks that <paramref name="property"/> has an initializer exactly when it needs one: not
    /// without a backing field, and always with one and a custom setter or at
    /// the top level. Any other property may be assigned by an <c>init</c> block or a
    /// constructor instead, which flow analysis checks.
    /// </summary>
    /// <returns>Whether it is known how the property gets its value; if not, an error has been reported.</returns>
    private bool CheckInitializer(PropertyDeclaration syntax, PropertySymbol property)
    {
        // A constant has its value before anything runs, but is not supported yet, which has been reported.
        if (syntax.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Const))
            return false;

        if (syntax.Initializer is { } initializer)
        {
            if (!property.HasBackingField && !property.IsAbstract && property.DeclaringType is not InterfaceSymbol)
                _diagnostics.Report(DiagnosticDescriptors.Binder.InitializerWithoutBackingField, initializer.Span, property.Name);
            return true;
        }

        if (!property.HasBackingField)
            return true;

        // Each of these has been reported.
        if (syntax.Type is null
            || syntax.ByKeyword is not null
            || syntax.HasUnknownModifier
            || syntax.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Abstract))
        {
            return false;
        }

        if (property.DeclaringType is null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.TopLevelPropertyWithoutInitializer, property.DeclaredAt, property.Name);
            return false;
        }

        if (syntax.Accessors?.Setter is not { Body: not null })
        {
            if (property.ExplicitName is null)
                return true;

            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitPropertyWithoutValue, property.DeclaredAt, property.Name);
            return false;
        }

        _diagnostics.Report(DiagnosticDescriptors.Binder.CustomSetterWithoutInitializer, property.DeclaredAt, property.Name);
        return false;
    }

    /// <summary>
    /// Reports that <paramref name="property"/> has a name that no property of <paramref name="type"/> can
    /// have: that of the type, or of a member that every type of the kind has.
    /// </summary>
    private void CheckPropertyName(PropertySymbol property, DeclaredTypeSymbol type)
    {
        if (property.Name == type.Name)
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, property.DeclaredAt, type.Name);

        if (IsNameOfCommonMember(property.Name, type))
            _diagnostics.Report(DiagnosticDescriptors.Binder.PropertyNamedLikeCommonMember, property.DeclaredAt, property.Name, type.KindName);
        else if (IsNameOfMethodOfAny(property.Name))
            _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, property.DeclaredAt, property.Name, "method", TypeSymbol.Any.Name);
    }

    /// <summary>
    /// Finds out where the program first uses <c>field</c> in <paramref name="accessor"/>, whether it may do so,
    /// and whether it declares a local or parameter of that name there, which is an error. In code that the
    /// parser abandoned, and in an accessor that declares the name, it only may use it.
    /// </summary>
    private static FieldUse FindField(PropertyAccessor? accessor)
    {
        if (accessor?.Body is not { } body)
            return default;

        TextSpan? usedAt = null;
        var mayBeUsed = false;
        var isDeclared = accessor.Parameter?.Name.Value is FieldName;
        Stack<SyntaxNode> pending = new([body]);
        while (pending.TryPop(out var node))
        {
            switch (node)
            {
                case IdentifierExpression identifier:
                    if (IsFieldKeyword(identifier.Identifier) && !(usedAt?.Start < identifier.Identifier.Span.Start))
                        usedAt = identifier.Identifier.Span;
                    break;
                case LocalDeclarationStatement local:
                    isDeclared |= local.Name.Value is FieldName;
                    break;
                case ForStatement loop:
                    isDeclared |= loop.Variable.Value is FieldName;
                    break;
                // What the parser abandoned has been reported. It may use it, or have a local or member of that name.
                case ErrorExpression abandoned:
                    mayBeUsed |= abandoned.SkippedTokens.Any(IsFieldKeyword);
                    isDeclared |= abandoned.Declaration?.MayDeclare(FieldName) is true
                        || abandoned.SkippedTokens is [{ Kind: TokenKind.ForKeyword }, { Value: FieldName }, ..];
                    break;
                case ErrorNode abandoned:
                    mayBeUsed |= abandoned.SkippedTokens.Any(IsFieldKeyword);
                    break;
            }

            foreach (var child in node.Children)
                pending.Push(child);
        }

        return new(isDeclared ? null : usedAt, mayBeUsed || usedAt is not null, isDeclared);
    }

    /// <summary>
    /// How an accessor uses <c>field</c> (see <see cref="FindField"/>).
    /// </summary>
    /// <param name="UsedAt">Where it first uses the backing field, or <see langword="null"/> if it does not.</param>
    /// <param name="MayBeUsed">Whether it may use it.</param>
    /// <param name="IsDeclared">Whether it declares a local or parameter of that name, which is an error.</param>
    private readonly record struct FieldUse(TextSpan? UsedAt, bool MayBeUsed, bool IsDeclared)
    {
        /// <summary>Gets whether the accessor uses the backing field.</summary>
        public bool IsUsed => UsedAt is not null;
    }

    /// <summary>
    /// Gets whether <paramref name="token"/>, a name in an accessor, is the keyword <c>field</c>, also as
    /// <c>$field</c> in a string. In backticks it is an ordinary name.
    /// </summary>
    private static bool IsFieldKeyword(Token token)
        => token.Kind == TokenKind.FieldKeyword || token is { Kind: TokenKind.InterpolatedIdentifier, Value: FieldName };

    /// <summary>
    /// Finds the value that <paramref name="syntax"/> names: in an accessor, <c>field</c> is the
    /// backing field of the property, unless a local or parameter is declared with that name (see
    /// <see cref="TryDeclareLocal"/>). A name of a property or method that may mean a member that is not known,
    /// or one that failed, is a variable of the error type, so that its uses report nothing more.
    /// </summary>
    private ValueSymbol? LookUpValue(IdentifierExpression syntax, BindingContext context)
    {
        if (context.Function is AccessorSymbol { Property: var property } && IsFieldKeyword(syntax.Identifier))
            return LookUpLocal(syntax.Name, context.Scope) ?? property.BackingField;

        var value = LookUpName(syntax.Name, context);
        var isUnknown = value switch
        {
            PropertySymbol { DeclaringType: null } => MayMeanUnknownMember(syntax.Name, context),
            PropertySymbol or MethodSymbol or MetadataValueMember or MetadataMethod => MayMeanFailed(context.EnclosingType) || MayMeanFailed(DeclaringTypeOfMember(value)),
            _ => false,
        };
        return isUnknown ? VariableSymbol.OfFailedDeclaration(syntax.Name) : value;

        bool MayMeanFailed(DeclaredTypeSymbol? type) => type is not null && MayMeanFailedMember(type, syntax.Name);
    }

    /// <summary>
    /// Finds the value <paramref name="name"/> in the levels around the code, innermost first: a local or parameter, a member of
    /// the type that the code is in, its own or an inherited one, and what the top level declares.
    /// </summary>
    private ValueSymbol? LookUpName(string name, BindingContext context)
        => LookUpLocal(name, context.Scope)
            ?? (context.EnclosingType is { } type ? LookUpMember(type, name, context.Scope) : null)
            ?? _topLevelScope.LookupValue(name);

    /// <summary>
    /// Gets the local or parameter <paramref name="name"/> of the function that <paramref name="scope"/> is
    /// in, or <see langword="null"/> if it has none.
    /// </summary>
    private static ValueSymbol? LookUpLocal(string name, Scope scope)
    {
        for (var inner = scope; inner is BlockScope or FunctionScope; inner = inner.Parent)
        {
            if (inner.LookupLocalValueCandidates(name) is [var local, ..])
                return local;
        }

        return null;
    }

    /// <summary>
    /// Gets whether <paramref name="name"/>, which means nothing in the type around
    /// <paramref name="context"/>, may still mean a member that is not known there: one that the type
    /// inherits, or one of a class around it that has been reported itself.
    /// </summary>
    private bool MayMeanUnknownMember(string name, BindingContext context)
    {
        if (MayInheritUnknownMember(name, context))
            return true;

        for (var outer = context.EnclosingType?.DeclaringType; outer is not null; outer = outer.DeclaringType)
        {
            if (HasFailedMember(outer, name))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Declares <paramref name="value"/>, a local or the parameter of a setter, in the scope of
    /// <paramref name="context"/>. Reports the name <c>field</c> in an accessor, where nothing can have it,
    /// and declares it as a variable of the error type, so that its uses report nothing more.
    /// </summary>
    /// <returns>Whether the name was free, or is reported here.</returns>
    private bool TryDeclareLocal(Token name, ValueSymbol value, BindingContext context)
    {
        if (context.Function is not AccessorSymbol || name.Value is not FieldName)
            return context.Scope.TryDeclareValue(value);

        _diagnostics.Report(DiagnosticDescriptors.Binder.FieldDeclared, name.Span);
        context.Scope.TryDeclareValue(VariableSymbol.OfFailedDeclaration(FieldName));
        return true;
    }

    /// <summary>
    /// Gets the type of <paramref name="property"/>, which the program uses at <paramref name="use"/>,
    /// and infers it if this is the first use.
    /// </summary>
    private TypeSymbol TypeOf(PropertySymbol property, TextSpan use)
    {
        if (property.IsTypeInferred)
            _inference.AddUse(use, property, _defaultsBeingBoundOf, isTrial: _trialDepth > 0);
        var type = property.Type;
        if (property.IsTypeInferred && type == TypeSymbol.Error)
            _unknownUses.AddOfInferred(use.Start, NameSpanOf(property).Start);
        return type;
    }

    /// <summary>
    /// Infers the type of <paramref name="property"/> by binding its initializer. The symbol calls
    /// this on the first read of its type, which may come from inside another body being bound.
    /// </summary>
    /// <returns>The type, as <see cref="TypeInference.Infer"/> returns it.</returns>
    private TypeSymbol? InferPropertyType(PropertySymbol property)
    {
        return _inference.Infer(property, Bind, TypeOfInitializer);

        (BoundExpression? Value, DiagnosticBag Diagnostics) Bind()
        {
            if (IsTooDeepToInfer(DeclarationOf(property).NestingDepth))
            {
                _programDiagnostics.Report(DiagnosticDescriptors.Binder.PropertyTypeInferenceTooDeep, property.DeclaredAt, property.Name);
                return (null, _programDiagnostics);
            }

            var bound = BindInitializer(property);
            _boundInitializers.Add(property, bound.Value);
            return bound;
        }

        TypeSymbol TypeOfInitializer((BoundExpression? Value, DiagnosticBag Diagnostics) initializer)
        {
            var (value, diagnostics) = initializer;
            if (value is null)
                return TypeSymbol.Error;

            if (value.Type is ArrayTypeSymbol && property is { DeclaringType: StructSymbol, HasBackingField: true, MayLackBackingField: false })
            {
                // Two of them would be compared by reference.
                diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, property.DeclaredAt, "An array property in a struct body");
                return TypeSymbol.Error;
            }

            if (!CheckCanInferFrom(value, property.Name, diagnostics))
                return TypeSymbol.Error;

            if (value.Type == TypeSymbol.Nothing)
            {
                diagnostics.Report(DiagnosticDescriptors.Binder.ExpressionHasNoValue, value.Syntax!.Span, value.Type.Name);
                return TypeSymbol.Error;
            }

            if (value.Type == TypeSymbol.Unit)
            {
                diagnostics.Report(DiagnosticDescriptors.Binder.UnitProperty, property.DeclaredAt, property.Name);
                return TypeSymbol.Error;
            }

            if (property is { IsMutable: false, HasCustomAccessor: false })
                property.NoteOnNull = NotesOnUnannotated(value).FirstOrDefault();
            RecordInferred(property, value);
            CheckShownType(diagnostics, property.Name, KnownVisibilityOf(property), property.DeclaringType, value.Type, property.DeclaredAt);
            return FitsOverridden(property, value.Type, diagnostics) ? value.Type : TypeSymbol.Error;
        }
    }

    /// <summary>
    /// Binds the initializer of <paramref name="property"/>.
    /// </summary>
    private (BoundExpression Value, DiagnosticBag Diagnostics) BindInitializer(PropertySymbol property)
    {
        var syntax = DeclarationOf(property).Initializer ?? throw new UnreachableException($"Property '{property.Name}' has no initializer.");
        const string Place = "a property initializer";
        var context = property.DeclaringType is { } type
            ? CreateInitializerContext(type, Place, property)
            : BindingContext.ForTopLevelInitializer(property, new FunctionScope(_topLevelScope), Place);
        return BindBody(DeclarationOf(property), () => property.IsTypeInferred
            ? BindExpression(syntax, context, ExpressionUse.Inferring(property) with { IsInitializer = IsLogical(syntax) })
            : BindConversion(BindExpression(syntax, context, ExpressionUse.Expecting(property.Type)), property.Type));
    }

    private static PropertyDeclaration DeclarationOf(PropertySymbol property)
        => property.Declaration ?? throw new UnreachableException($"Property '{property.Name}' is a constructor parameter.");

    /// <summary>
    /// Binds the accessors that the program writes for the properties of <paramref name="type"/>, or for
    /// those at the top level if it is <see langword="null"/>. Those of an <c>abstract</c> property have no body.
    /// </summary>
    private IEnumerable<BoundFunction> BindAccessors(DeclaredTypeSymbol? type)
    {
        foreach (var property in BodyPropertiesOf(type).Where(static property => property.HasCustomAccessor || property.IsAbstract))
        {
            // The accessors have the type of the property.
            _ = property.Type;
            foreach (var accessor in new[] { property.Getter, property.Setter })
            {
                if (accessor?.Syntax is { } syntax)
                    yield return BindBody(syntax, () => BindAccessor(accessor, syntax)).Bound;
                else if (accessor is not null && property.IsAbstract)
                    yield return CreateFunction(accessor, body: null);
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
        if (_settersMissingMutating.Contains(accessor))
            _diagnostics.Report(DiagnosticDescriptors.Binder.SetterMissingMutating, syntax.Keyword.Span, accessor.Property.Name);

        return CreateFunction(accessor, body);
    }

    private BoundFunction CreateFunction(AccessorSymbol accessor, BoundBlockStatement? body)
    {
        var parameters = accessor.Parameters;
        return new BoundFunction(accessor, parameters, body, new BoundExpression?[parameters.Count], new ConstantValue?[parameters.Count])
        {
            MissingReturn = FindMissingReturn(body, accessor.ReturnType),
        };
    }

    /// <summary>
    /// Checks that the type of <paramref name="parameter"/>, if it is written, is that of
    /// <paramref name="property"/>.
    /// </summary>
    private void CheckSetterParameterType(SetterParameter parameter, PropertySymbol property)
    {
        if (parameter.Type is null)
            return;

        var type = BindType(parameter.Type, BodyScopeOf(property.DeclaringType));
        if (type == property.Type || type == TypeSymbol.Error || property.Type == TypeSymbol.Error)
            return;

        _diagnostics.Report(DiagnosticDescriptors.Binder.SetterParameterType, parameter.Type.Span, InCode(property.Type, BodyScopeOf(property.DeclaringType)));
    }

    /// <summary>
    /// Binds what <paramref name="property"/>, whose type is known, belongs to where
    /// <paramref name="syntax"/> uses it by its name alone: <c>self</c>, or nothing if it is one at the
    /// top level. Reports why it cannot be used there: there is no <c>self</c>, or an initializer names
    /// itself or a stored property after it, the type inherits another property that the name can mean, or
    /// the property is a default one that would change a copy of a struct.
    /// </summary>
    /// <returns>Whether the property can be used.</returns>
    private bool TryBindOwner(PropertySymbol property, IdentifierExpression syntax, BindingContext context, out BoundSelfExpression? owner)
    {
        if (property.DeclaringType is not null)
        {
            owner = BindSelfExpression(syntax, context, usedByName: property) as BoundSelfExpression;
            return owner is { Type: DeclaredTypeSymbol type }
                && !ReportAmbiguousProperty(type, property, syntax.Identifier.Span, new UseSite(context.Scope, type))
                && CheckDefaultOnStruct(property, owner, syntax.Identifier.Span, context);
        }

        // Nothing more is reported about a property whose own error says that its type or value is not known.
        owner = null;
        if (context.InitializerOf is not { DeclaringType: null } initialized
            || !property.HasBackingField
            || property.Type == TypeSymbol.Error
            || _propertiesWithUnknownValues.Contains(property)
            || property.DeclaredAt.Start < initialized.DeclaredAt.Start)
        {
            return true;
        }

        _earlyUses.Add((property, initialized, _diagnostics.Report(DiagnosticDescriptors.Binder.TopLevelPropertyUsedBeforeInitialized, syntax.Identifier.Span, property.Name)));
        return false;
    }

    /// <summary>
    /// Gets what the backing field of <paramref name="property"/> belongs to in one of its accessors,
    /// where <paramref name="syntax"/> names it: <c>self</c>, or nothing at the top level.
    /// </summary>
    private BoundSelfExpression? OwnerOfField(PropertySymbol property, SyntaxNode syntax, BindingContext context)
        => property.DeclaringType is { } type ? SelfAt(syntax, type, context) : null;

    /// <summary>
    /// Reads <paramref name="property"/>, whose type is known, of <paramref name="receiver"/>, which is
    /// <see langword="null"/> for one at the top level. Flow analysis checks that one of an object is
    /// assigned before.
    /// </summary>
    private BoundExpression BindPropertyRead(Expression syntax, PropertySymbol property, BoundExpression? receiver, BindingContext context)
        => property.Type == TypeSymbol.Error ? new BoundErrorExpression(syntax) : SmartCast(syntax, ReadMember(syntax, StorageOf(property, receiver, context), receiver), context);
}
