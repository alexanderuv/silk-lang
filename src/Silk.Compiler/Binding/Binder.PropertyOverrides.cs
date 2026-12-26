using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Binding;

/// <summary>
/// The properties that those of a class or struct override or implement (rules 4.8 to 4.10.1), and what an <c>abstract</c>
/// one cannot have.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds what <paramref name="property"/>, one of the class or struct <paramref name="type"/>, overrides, and checks what
    /// depends on the visibility that it has from there (rule 4.9.2).
    /// </summary>
    /// <returns>Whether nothing is reported, except about an inferred type or a hidden member (see <see cref="CheckHidingMembers"/>).</returns>
    private bool BindPropertyOverride(PropertySymbol property, DeclaredTypeSymbol type)
    {
        if (!CheckPropertyOverride(property, type, out var overridden))
            _failedOverrides.Add(property);
        if (!property.IsOverride)
            return !_failedOverrides.Contains(property);

        CheckWrittenType(property);
        if (!CheckSetterVisibility(property))
            return false;

        var known = property.Implemented.Where(implemented => !_failedOverrides.Contains(implemented));
        ValueMemberSymbol[] inherited = overridden is null ? [.. known] : [overridden, .. known];
        if (inherited.FirstOrDefault(static other => other is { HasSetter: true, SetterVisibility: not Visibility.Private }) is { } withSetter)
        {
            if (!CheckVisibilityOfOverridingSetter(property, withSetter, type))
                _failedOverrides.Add(property);
        }
        else if (inherited.Length > 0 && inherited.All(static other => !other.HasSetter) && property.CanBeOverridden && type is ClassSymbol { CanBeExtended: true })
        {
            CheckSetterIsNotPrivate(property, property.Modifiers.First(static modifier => modifier.Kind is ModifierKind.Override or ModifierKind.Abstract));
        }

        return !_failedOverrides.Contains(property);
    }

    /// <summary>
    /// Checks that <paramref name="property"/>, one of the class or struct <paramref name="type"/>, is marked <c>override</c>
    /// exactly when a base class or an interface has a property that it overrides or implements, and that it can and fits,
    /// or reports why not.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="type">Its type.</param>
    /// <param name="overridden">The property that an <c>override</c> is compared with (see <see cref="FindOverridden"/>), if there is one.</param>
    /// <returns>
    /// <see langword="false"/> if the overrides below the property cannot be compared with it, because it has an error here
    /// or could not be compared itself. An inferred type is checked when it is inferred, and a property that hides a member
    /// or is named like one that every class has is reported elsewhere.
    /// </returns>
    private bool CheckPropertyOverride(PropertySymbol property, DeclaredTypeSymbol type, out ValueMemberSymbol? overridden)
    {
        overridden = null;

        // A property named like a method that every class has is reported itself.
        if (IsNameOfMethodOfAny(property.Name))
            return true;

        var span = property.DeclaredAt;
        var (closest, inherited) = FindOverridden(InheritedPropertiesOf(type, property.Name));

        // One that inherits another visibility from its base class implements nothing (rule 4.9.2), and one that inherits
        // another only for its setter implements none that has a setter (rule 4.9.5).
        if (inherited is not { Visibility: not Visibility.Public })
        {
            var canBeAssigned = inherited is not { HasSetter: true, SetterVisibility: not Visibility.Public };
            var toImplement = FindMembersToImplement(property, type, closest, canBeAssigned);
            if (ReportUndeclarableDefault(property, InterfaceMembersLike(property, type).Concat(toImplement), span, type))
                return false;

            property.Implement([.. toImplement.Cast<ValueMemberSymbol>()]);
        }

        if (inherited is null && property.Implemented is [var implemented, ..])
        {
            if (!property.IsOverride)
            {
                ReportMissingOverride(property, implemented, type);
                return false;
            }

            // What the closest one hides has been reported there. It gives this one nothing, so the two are not linked.
            return (closest is not null || !ReportHidingMember(type, property, span)) && CheckImplementation(property, property.Modifiers, type);
        }

        if (!property.IsOverride)
        {
            if (inherited is null || !CanBeOverridden(inherited))
                inherited = closest;

            // One that hides another member is reported once the methods of the class are known (see 'CheckHidingMembers').
            if (inherited is null || !CanBeOverridden(inherited))
                return true;

            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingOverride, span, NotesAt(inherited, type), property.Name, OwnerNameOf(inherited, type));
            property.Override(inherited);
            return false;
        }

        if (closest is null or MetadataProperty && MayInheritUnknownMember(type, property.Name, isStatic: false))
            return true;

        if (closest is null)
        {
            // It may be meant to be only 'open', or to override a 'private' one that is 'open' or 'abstract'. Each has been reported.
            var isReported = property.IsOpen || HierarchyOf(NamedTypeOf(type)).Skip(1)
                .Any(declaring => (declaring.Type as ClassSymbol)?.FindProperty(property.Name) is { Visibility: Visibility.Private, CanBeOverridden: true });
            if (!isReported)
                ReportNothingToOverride(property, type, span);
            return false;
        }

        // The error at the closest one also explains why there is nothing that this one can override.
        if (inherited is null || inherited != closest && !CanBeOverridden(inherited))
        {
            property.Override(closest);
            return false;
        }

        if (FindReasonNotToOverride(inherited) is { } reason)
        {
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.CannotOverride, span, NotesAt(inherited, type), OwnerNameOf(inherited, type), property.Name, reason);
            return false;
        }

        overridden = inherited;

        // This gives it the visibility of the setter that it is compared with, not that of a property which failed.
        property.Override(overridden);
        var isValid = CheckOverrideVisibility(property.Modifiers, overridden, overridden.Visibility, type);

        // A 'private' setter of the overridden property has been reported, and so has broken text that may be a setter.
        if (overridden is { HasSetter: true, SetterVisibility: not Visibility.Private } and not PropertySymbol { IsSetterUnknown: true } && !property.HasSetter)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.OverrideWithoutSetter, span, NotesAt(overridden, type), property.Name, OwnerNameOf(overridden, type));
            isValid = false;
        }

        return CheckOverrideTypeOnceKnown(property, overridden) && CheckTypeAgainst(property.Implemented, property) && isValid;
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
    /// <returns>Whether nothing is reported.</returns>
    private bool CheckVisibilityOfOverridingSetter(PropertySymbol property, ValueMemberSymbol overridden, DeclaredTypeSymbol type)
    {
        if (FindSetterVisibility(property) is not { } modifier || modifier.Kind.Visibility == overridden.SetterVisibility)
            return true;

        _diagnostics.Report(
            DiagnosticDescriptors.Binder.OverrideSetterVisibilityMismatch,
            modifier.Span,
            NotesAt(overridden, type),
            property.Name,
            overridden.SetterVisibility.Keyword,
            OwnerNameOf(overridden, type));
        return false;
    }

    /// <summary>
    /// Gets the properties <paramref name="name"/> that <paramref name="type"/> inherits, from the closest base class out:
    /// each a <see cref="PropertySymbol"/>, or a <see cref="MetadataProperty"/>, which is the last. Those that it cannot
    /// use (see <see cref="IsInherited(PropertySymbol, DeclaredTypeSymbol)"/>) are not among them, and neither are the
    /// .NET ones that a subclass in another assembly cannot use.
    /// </summary>
    private IEnumerable<ValueMemberSymbol> InheritedPropertiesOf(DeclaredTypeSymbol type, string name)
    {
        foreach (var declaring in HierarchyOf(NamedTypeOf(type)).Skip(1))
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                if (declared.FindProperty(name) is { } property && IsInherited(property, type))
                    yield return property;
            }
            // A use means the property of an interface or a base class instead, but the override is one of both.
            else if (declaring.Definition?.LeftOutMembers.FirstOrDefault(member => member.Name == name && IsInheritedIfLeftOut(declaring, member)) is MetadataProperty leftOut)
            {
                yield return leftOut;
            }
            else if (FindMember(declaring, name, new UseSite(_memberScopes[type], type)) is { Declaring: var owner, Member.Kind: MetadataMemberKind.PropertyOrField }
                && owner.FindValueMember(name) is MetadataProperty { IsVisibleToDerivedTypes: true } dotNet)
            {
                yield return dotNet;
                yield break;
            }
        }
    }

    /// <summary>
    /// Gets why no class can override <paramref name="inherited"/>, one of <see cref="InheritedPropertiesOf"/>
    /// (rules 4.8 and 10.5.4), or <see langword="null"/> if one can.
    /// </summary>
    private static string? FindReasonNotToOverride(ValueMemberSymbol inherited) => inherited switch
    {
        PropertySymbol { CanBeOverridden: true } => null,
        PropertySymbol { IsFinal: true } => MarkedFinal,
        MetadataProperty property => FindReasonNotToOverride(AccessorOf(property)) ?? property.DeclarationObstacle,
        _ => NotOpen,
    };

    private static bool CanBeOverridden(ValueMemberSymbol inherited)
        => FindReasonNotToOverride(inherited) is null;

    private static MetadataMethod AccessorOf(MetadataProperty property)
        => property.Getter?.Method ?? property.Setter?.Method ?? throw new UnreachableException("A property that a class inherits has an accessor that it can use.");
}
