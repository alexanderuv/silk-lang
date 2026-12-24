using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Binding;

/// <summary>
/// The properties that those of a class override or implement (rules 4.8 to 4.10.1), and what an <c>abstract</c> one cannot have.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds what <paramref name="property"/>, one of the class <paramref name="type"/>, overrides, and checks what
    /// depends on the visibility that it has from there (rule 4.9.2).
    /// </summary>
    private void BindPropertyOverride(PropertySymbol property, ClassSymbol type)
    {
        CheckPropertyOverride(property, type);
        if (!property.IsOverride)
            return;

        CheckWrittenType(property);
        if (!CheckSetterVisibility(property))
            return;

        ImmutableArray<PropertySymbol> inherited = property.Overridden is { } ofBase ? [ofBase, .. property.Implemented] : property.Implemented;
        if (inherited.FirstOrDefault(static other => other is { HasSetter: true, IsSetterPrivate: false }) is { } overridden)
            CheckVisibilityOfOverridingSetter(property, overridden, type);
        else if (!inherited.IsEmpty && inherited.All(static other => !other.HasSetter) && property.CanBeOverridden && type.CanBeExtended)
            CheckSetterIsNotPrivate(property, property.Modifiers.First(static modifier => modifier.Kind is ModifierKind.Override or ModifierKind.Abstract));
    }

    /// <summary>
    /// Checks that <paramref name="property"/>, one of the class <paramref name="type"/>, is marked <c>override</c>
    /// exactly when a base class or an interface has a property that it overrides or implements, and that it can and fits,
    /// or reports why not. An inferred type is checked when it is inferred.
    /// </summary>
    private void CheckPropertyOverride(PropertySymbol property, ClassSymbol type)
    {
        // A property named like a method that every class has is reported itself.
        if (IsNameOfMethodOfAny(property.Name))
            return;

        var span = property.DeclaredAt;
        var inherited = FindInheritedProperty(type, property.Name);
        var mayBeUnknown = inherited is null or MetadataProperty && MayInheritUnknownMember(type, property.Name, isStatic: false);
        var overridden = inherited as PropertySymbol;
        // One that inherits another visibility from its base class implements nothing (rule 4.9.2).
        if (overridden is null or { Visibility: Visibility.Public })
            property.Implement([.. InterfaceMembersLike(property, type).Cast<PropertySymbol>()]);
        if (inherited is null && property.Implemented is [var implemented, ..])
        {
            if (property.IsOverride)
                CheckImplementation(property, property.Modifiers, type);
            else
                ReportMissingOverride(property, implemented, span, type);
            return;
        }

        if (!property.IsOverride)
        {
            // One that hides a property that cannot be overridden is not an error yet.
            if (mayBeUnknown || inherited is null or MetadataProperty { Obstacle: not null })
                return;

            // With 'override', one that implements a member would be an error too.
            if (!property.Implemented.IsEmpty && FindReasonNotToOverride(inherited) is { } obstacle)
                ReportCannotOverride(obstacle);
            if (!CanBeOverridden(inherited))
                return;

            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingOverride, span, NotesAt(inherited, type), property.Name, OwnerNameOf(inherited, type));
            if (overridden is not null)
                property.Override(overridden);
            return;
        }

        if (mayBeUnknown)
            return;

        if (inherited is null)
        {
            // It may be meant to be only 'open', or to override a 'private' one that is 'open' or 'abstract'. Each has been reported.
            var isReported = property.IsOpen || HierarchyOf(NamedTypeOf(type)).Skip(1)
                .Any(declaring => (declaring.Type as ClassSymbol)?.FindProperty(property.Name) is { Visibility: Visibility.Private, CanBeOverridden: true });
            if (!isReported)
                ReportNothingToOverride(property.Name, type, span);
        }
        else if (FindReasonNotToOverride(inherited) is { } reason)
        {
            ReportCannotOverride(reason);
        }
        else if (overridden is null)
        {
            ReportUnsupported(span, "Overriding a property of a .NET class");
        }
        else
        {
            property.Override(overridden);
            CheckOverrideVisibility(property.Modifiers, overridden, overridden.Visibility, type);

            // A 'private' setter of the overridden property has been reported, and so has broken text that may be a setter.
            if (overridden is { HasSetter: true, IsSetterUnknown: false, IsSetterPrivate: false } && !property.HasSetter)
                _diagnostics.Report(DiagnosticDescriptors.Binder.OverrideWithoutSetter, span, NotesAt(overridden, type), property.Name, OwnerNameOf(overridden, type));
            if (CheckOverrideTypeOnceKnown(property, overridden))
                CheckTypeAgainst(property.Implemented, property);
        }

        void ReportCannotOverride(string reason)
            => _diagnostics.Report(DiagnosticDescriptors.Binder.CannotOverride, span, NotesAt(inherited, type), OwnerNameOf(inherited, type), property.Name, reason);
    }

    /// <summary>
    /// Checks that the property that <paramref name="syntax"/> declares, one of a class with the modifier
    /// <paramref name="abstract"/>, has no initializer and no accessor with a body, or reports each (rule 4.10.1).
    /// </summary>
    private void CheckAbstractProperty(PropertyDeclaration syntax, Modifier @abstract)
    {
        var name = syntax.Name.Value as string ?? "";
        if (syntax.Initializer is not null)
            _diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberWithPart, @abstract.Span, name, "an initializer");
        if (syntax.Accessors is { Getter.Body: not null } or { Setter.Body: not null })
            _diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberWithPart, @abstract.Span, name, "a body");
    }

    /// <summary>
    /// Reports a <c>private</c> setter of <paramref name="property"/>, which a subclass can override because of
    /// <paramref name="modifier"/>, but not its setter (rule 4.9.5). That of a <c>let</c> has been reported.
    /// </summary>
    private void CheckSetterIsNotPrivate(PropertySymbol property, Modifier modifier)
    {
        if (property.Declaration is { IsVar: true } && FindSetterVisibility(property) is { Kind: ModifierKind.Private, Span: var span })
            _diagnostics.Report(DiagnosticDescriptors.Binder.PrivateSetterOfOverridableProperty, span, _source.GetText(modifier.Span), property.Name);
    }

    /// <summary>
    /// Checks that a visibility that the setter of <paramref name="property"/> is given is that of the setter of
    /// <paramref name="overridden"/>, or reports that it is not (rule 4.9.5).
    /// </summary>
    private void CheckVisibilityOfOverridingSetter(PropertySymbol property, PropertySymbol overridden, ClassSymbol type)
    {
        if (FindSetterVisibility(property) is not { } modifier || modifier.Kind.Visibility == overridden.SetterVisibility)
            return;

        _diagnostics.Report(
            DiagnosticDescriptors.Binder.OverrideSetterVisibilityMismatch,
            modifier.Span,
            NotesAt(overridden, type),
            property.Name,
            overridden.SetterVisibility.Keyword,
            OwnerNameOf(overridden, type));
    }

    /// <summary>
    /// Finds the closest property <paramref name="name"/> that <paramref name="type"/> inherits: a
    /// <see cref="PropertySymbol"/> or a <see cref="MetadataProperty"/>. A <c>private</c> one, which no subclass sees, is
    /// passed over, and so is a .NET one that a subclass in another assembly cannot use.
    /// </summary>
    private ValueMemberSymbol? FindInheritedProperty(ClassSymbol type, string name)
    {
        foreach (var declaring in HierarchyOf(NamedTypeOf(type)).Skip(1))
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                if (declared.FindProperty(name) is { } property && property.Visibility != Visibility.Private)
                    return property;
            }
            else if (FindMember(declaring, name) is (var owner, { Kind: MetadataMemberKind.PropertyOrField })
                && owner.FindValueMember(name) is MetadataProperty { IsVisibleToDerivedTypes: true } dotNet)
            {
                return dotNet;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets why no class can override <paramref name="inherited"/>, a result of <see cref="FindInheritedProperty"/>
    /// (rule 4.8), or <see langword="null"/> if one can, or if that is not known because its accessors are not <c>public</c>.
    /// </summary>
    private static string? FindReasonNotToOverride(ValueMemberSymbol inherited) => inherited switch
    {
        PropertySymbol { CanBeOverridden: true } => null,
        PropertySymbol { IsFinal: true } => "it is marked 'final'",
        MetadataProperty property => AccessorOf(property) is { } accessor ? FindReasonNotToOverride(accessor) : null,
        _ => "it is not 'open'",
    };

    private static bool CanBeOverridden(ValueMemberSymbol inherited)
        => FindReasonNotToOverride(inherited) is null && !(inherited is MetadataProperty property && AccessorOf(property) is null);

    private static FunctionSymbol? AccessorOf(MetadataProperty property) => property.Getter?.Method ?? property.Setter?.Method;
}
