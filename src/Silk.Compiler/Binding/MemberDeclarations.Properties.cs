using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberChecks;
using static Silk.Compiler.Binding.VisibilityChecks;

namespace Silk.Compiler.Binding;

/// <summary>
/// The properties that the body of a type, or the top level, declares.
/// </summary>
internal sealed partial class MemberDeclarations
{
    // The properties that the body of each type declares, in source order, also those whose name is
    // taken, whose initializers and accessors are still bound for their own errors.
    private readonly Dictionary<DeclaredTypeSymbol, List<PropertySymbol>> _bodyProperties = [];

    // Those that the top level declares.
    private readonly List<PropertySymbol> _topLevelProperties = [];

    /// <summary>
    /// Gets the properties that the body of <paramref name="type"/> declares, or the top level if it is <see langword="null"/>, in source
    /// order. Those whose name is taken are among them.
    /// </summary>
    public IReadOnlyList<PropertySymbol> PropertiesIn(DeclaredTypeSymbol? type)
        => type is null ? _topLevelProperties : _bodyProperties.GetValueOrDefault(type) ?? [];

    /// <summary>
    /// Finds the property <paramref name="name"/> that <paramref name="type"/> has declared so far, or
    /// the top level if it is <see langword="null"/>.
    /// </summary>
    private PropertySymbol? FindDeclaredProperty(DeclaredTypeSymbol? type, string name)
        => type is null ? topLevelScope.LookupLocalValueCandidates(name).OfType<PropertySymbol>().FirstOrDefault() : type.FindProperty(name);

    /// <summary>
    /// Declares the property <paramref name="syntax"/> in the body of <paramref name="type"/>, or at the
    /// top level if it is <see langword="null"/>, and reports what is wrong with its parts.
    /// Its initializer and accessors are bound later, once every declaration is known.
    /// </summary>
    private void DeclareProperty(PropertyDeclaration syntax, DeclaredTypeSymbol? type)
    {
        var (getter, setter) = (syntax.Accessors?.Getter, syntax.Accessors?.Setter);
        ExplicitTarget? explicitTarget = null;
        if (syntax.ExplicitInterface is { } explicitInterface && type is not null)
        {
            explicitTarget = BindExplicitInterface(explicitInterface, syntax.Name, syntax.Modifiers, "An extension property", type);
            if (explicitTarget is null)
                return;
        }

        var modifiers = modifierChecks.Check(diagnostics, syntax.Modifiers, DeclarationKind.Property, type, syntax.Name, explicitTarget?.Name);
        modifierChecks.Check(diagnostics, getter?.Modifiers ?? [], DeclarationKind.Getter, type, explicitName: explicitTarget?.Name);
        modifierChecks.Check(diagnostics, setter?.Modifiers ?? [], DeclarationKind.Setter, type, explicitName: explicitTarget?.Name);
        if (syntax.ByKeyword is { } by)
            ReportUnsupported(by.Span, "A delegated property ('by')");

        // An abstract property has neither a backing field nor bodies in which 'field' could mean one. One of an
        // interface never has the field, so there a use of 'field' is an error.
        var isInInterface = type is InterfaceSymbol;
        var isAbstract = isInInterface
            ? syntax.Accessors is null or { Getter.Body: null, Setter.Body: null } or { Getter: null, Setter.Body: null } or { Getter.Body: null, Setter: null }
            : type is ClassSymbol && explicitTarget is null && syntax.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Abstract);
        var fieldInGetter = isAbstract ? default : FieldUse.In(getter, broken);
        var fieldInSetter = isAbstract ? default : FieldUse.In(setter, broken);
        var isGetterGenerated = getter?.Body is null;
        var isStored = !isAbstract && !isInInterface && (isGetterGenerated || fieldInGetter.IsUsed || fieldInSetter.IsUsed || setter is { Body: null });
        var mayBeStored = !isAbstract && !isStored && (fieldInGetter.MayBeUsed || fieldInSetter.MayBeUsed);

        var mayBeLet = isAbstract || isStored || fieldInGetter.MayBeUsed || fieldInSetter.MayBeUsed;
        var isMutable = CheckKeyword(syntax, mayBeLet);
        var hasSetter = setter is not null || isMutable && (isGetterGenerated || fieldInGetter.MayBeUsed);
        var shape = new PropertyShape(isMutable, hasSetter, HasBackingField: isStored || mayBeStored, MayLackBackingField: mayBeStored);
        var property = CreateProperty(syntax, type, shape, explicitTarget?.Name);
        // In a struct or at the top level, the modifiers have been reported.
        var overridable = type is ClassSymbol ? modifiers.Find(static modifier => modifier.Kind is ModifierKind.Open or ModifierKind.Abstract) : null;
        if (overridable is { Kind: ModifierKind.Abstract })
            checks.CheckAbstractProperty(syntax, overridable);
        if (isInInterface)
            CheckInterfaceProperty(syntax, property, fieldInGetter.UsedAt ?? fieldInSetter.UsedAt);
        // What the setter of an override overrides is not known yet (see MemberChecks.BindOverrides).
        else if (explicitTarget is null && !property.IsMarkedOverride && CheckSetterVisibility(diagnostics, property) && overridable is not null)
            checks.CheckSetterIsNotPrivate(property, overridable);

        // What a declared 'field' would have been meant for is not known, nor is whether a property that only
        // such code or an accessor with a syntax error may store needs a value.
        property.HasUnknownInitialization = fieldInGetter.IsDeclared || fieldInSetter.IsDeclared || mayBeStored || !CheckInitializer(syntax, property);

        AddToBody(property, type);
        if (explicitTarget is { } target)
        {
            checks.AddExplicitMember(type!, property, target);
            return;
        }

        if (FindDeclaredProperty(type, property.Name) is not null || IsNameOfEarlierType(syntax.Name, type))
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, property.NameSpan, property.Name);
            return;
        }

        if (type is null)
        {
            topLevelScope.AddValueCandidate(property);
            return;
        }

        CheckPropertyName(property, type);
        type.AddProperty(property);
        types.MembersOf(type).AddValueCandidate(property);
    }

    private void AddToBody(PropertySymbol property, DeclaredTypeSymbol? type)
    {
        if (type is null)
        {
            _topLevelProperties.Add(property);
            return;
        }

        if (!_bodyProperties.TryGetValue(type, out var properties))
            _bodyProperties.Add(type, properties = []);
        properties.Add(property);
    }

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
                : new PropertySymbol(type, syntax, shape, inferType, explicitName);
        }

        var name = explicitName?.Name ?? syntax.Name.Value as string ?? "";
        var propertyType = writtenTypes.Bind(diagnostics, syntax.Type, types.BodyScopeOf(type));
        if (syntax.Type is null)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.MissingPropertyType, syntax.Name.Span, name);
        }
        else if (propertyType == TypeSymbol.Unit)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.UnitProperty, syntax.Name.Span, name);
            propertyType = TypeSymbol.Error;
        }

        var property = new PropertySymbol(type, syntax, shape, propertyType, explicitName);
        DeclareIfTypeUnknown(property);
        // An override has the visibility of what it overrides, which is not known yet (see MemberChecks.BindOverrides).
        if (!property.IsMarkedOverride)
            CheckWrittenType(diagnostics, unknown, property);
        return property;
    }

    /// <summary>
    /// Checks that a property may be a <c>let</c> if it is one: it has no <c>set</c> and it has a
    /// backing field.
    /// </summary>
    /// <returns>Whether it is a <c>var</c>, or must be one, which is reported if it is known.</returns>
    private bool CheckKeyword(PropertyDeclaration syntax, bool hasBackingField)
    {
        if (syntax.IsVar)
            return true;

        var name = syntax.Name.Value as string ?? "";
        if (syntax.Accessors?.Setter is { } setter)
            diagnostics.Report(DiagnosticDescriptors.Binder.LetWithSetter, setter.Keyword.Span, name);
        else if (!hasBackingField)
            diagnostics.Report(DiagnosticDescriptors.Binder.ComputedLet, syntax.Keyword.Span, name);
        else
            return false;

        return true;
    }

    /// <summary>
    /// Checks that <paramref name="property"/> has an initializer if nothing else can give it a value, and none if it has no backing
    /// field. Flow analysis checks the properties that a constructor may assign.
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
                diagnostics.Report(DiagnosticDescriptors.Binder.InitializerWithoutBackingField, initializer.Span, property.Name);
            return true;
        }

        if (!property.HasBackingField)
            return true;

        // Each of these has been reported.
        if (syntax.Type is null
            || syntax.ByKeyword is not null
            || syntax.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Abstract))
        {
            return false;
        }

        if (property.DeclaringType is null)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.TopLevelPropertyWithoutInitializer, property.NameSpan, property.Name);
            return false;
        }

        if (syntax.Accessors?.Setter is not { Body: not null })
        {
            if (property.ExplicitName is null)
                return true;

            diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitPropertyWithoutValue, property.NameSpan, property.Name);
            return false;
        }

        diagnostics.Report(DiagnosticDescriptors.Binder.CustomSetterWithoutInitializer, property.NameSpan, property.Name);
        return false;
    }

    /// <summary>
    /// Reports that <paramref name="property"/> has a name that no property of <paramref name="type"/> can
    /// have: that of the type, or of a member that every type of the kind has.
    /// </summary>
    private void CheckPropertyName(PropertySymbol property, DeclaredTypeSymbol type)
    {
        if (property.Name == type.Name)
            diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, property.NameSpan, type.Name);

        if (type.IsNameOfCommonMember(property.Name))
            diagnostics.Report(DiagnosticDescriptors.Binder.PropertyNamedLikeCommonMember, property.NameSpan, property.Name, type.KindName);
        else if (core.IsNameOfMethodOfAny(property.Name))
            diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, property.NameSpan, property.Name, "method", TypeSymbol.Any.Name);
    }

    /// <summary>
    /// Checks the parts of <paramref name="property"/>, one of an interface that <paramref name="syntax"/> declares: it has
    /// no initializer and no backing field, and a default one has a body for each of its accessors.
    /// </summary>
    /// <param name="fieldUse">Where an accessor uses <c>field</c>, or <see langword="null"/> if none does.</param>
    private void CheckInterfaceProperty(PropertyDeclaration syntax, PropertySymbol property, TextSpan? fieldUse)
    {
        if (syntax.Initializer is { Span: var initializer })
            ReportNotInInterface(initializer, "a property initializer");
        if (fieldUse is { } span)
            ReportNotInInterface(span, "a backing field");
        else if (property is { HasCustomAccessor: true } && (property.Getter.IsGenerated || property.Setter is { IsGenerated: true }))
            diagnostics.Report(DiagnosticDescriptors.Binder.DefaultPropertyWithoutBody, property.NameSpan, property.Name);
        if (property.ExplicitName is null)
        {
            CheckPrivateMember(syntax.Modifiers, property.HasCustomAccessor || syntax.Initializer is not null, syntax.Name.Span);
        }
        else if (property is { HasCustomAccessor: false } && syntax is { Initializer: null, Type: not null })
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.MissingBody, property.NameSpan, property.Name);
        }
    }
}
