using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The properties that those of a class or struct override or implement, and what an <c>abstract</c>
/// one cannot have.
/// </summary>
internal sealed partial class Binder
{
    // What BoundProgram.OverridesOfUnassigned has.
    private readonly List<(PropertySymbol Property, Diagnostic Error)> _overridesOfUnassigned = [];

    /// <summary>
    /// Finds what <paramref name="property"/>, one of the class or struct <paramref name="type"/>, overrides, and checks what
    /// depends on the visibility that it has from there.
    /// </summary>
    /// <returns><inheritdoc cref="CheckPropertyOverride" path="/returns"/></returns>
    private bool BindPropertyOverride(PropertySymbol property, DeclaredTypeSymbol type)
    {
        var isValid = CheckPropertyOverride(property, type, out var overridden);
        if (!property.IsOverride)
            return isValid;

        CheckWrittenType(property);
        if (!CheckSetterVisibility(property))
            return false;

        ValueMemberSymbol[] inherited = overridden is null ? [.. property.Implemented] : [overridden, .. property.Implemented];
        if (inherited.FirstOrDefault(static other => other is { HasSetter: true, SetterVisibility: not Visibility.Private }) is { } withSetter)
            return CheckVisibilityOfOverridingSetter(property, withSetter, type) && isValid;

        if (inherited.Length > 0 && inherited.All(static other => !other.HasSetter) && property.CanBeOverridden && type is ClassSymbol { CanBeExtended: true })
            CheckSetterIsNotPrivate(property, property.Modifiers.First(static modifier => modifier.Kind is ModifierKind.Override or ModifierKind.Abstract));
        return isValid;
    }

    /// <summary>
    /// Checks that <paramref name="property"/>, one of the class or struct <paramref name="type"/>, is marked <c>override</c>
    /// exactly when a base class or an interface has a property that it overrides or implements, and that it can and fits,
    /// or reports why not.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="type">Its type.</param>
    /// <param name="overridden">The property that an <c>override</c> is compared with, if there is one.</param>
    /// <returns>
    /// Whether nothing is reported. An inferred type is checked when it is inferred, and a property that hides a member is
    /// reported elsewhere (see <see cref="CheckHidingMembers"/>).
    /// </returns>
    private bool CheckPropertyOverride(PropertySymbol property, DeclaredTypeSymbol type, out ValueMemberSymbol? overridden)
    {
        overridden = null;
        var span = property.DeclaredAt;
        var inherited = InheritedPropertiesOf(type, property.Name).FirstOrDefault();

        // One that inherits another visibility from its base class implements nothing, and one that inherits
        // another only for its setter implements none that has a setter.
        if (inherited is not { Visibility: not Visibility.Public })
        {
            var canBeAssigned = inherited is not { HasSetter: true, SetterVisibility: not Visibility.Public };
            var toImplement = FindMembersToImplement(property, type, inherited, canBeAssigned);
            if (ReportUndeclarableDefault(property, InterfaceMembersLike(property, type).Concat(toImplement), span, type))
                return false;

            property.Implement([.. toImplement.Cast<ValueMemberSymbol>()]);
        }

        if (inherited is null && property.Implemented is [var implemented, ..])
        {
            if (property.IsOverride)
                return !ReportHidingMember(type, property, span) && CheckImplementation(property, property.Modifiers, type);

            ReportMissingOverride(property, implemented, type);
            return false;
        }

        if (!property.IsOverride)
        {
            // One that hides another member is reported once the methods of the class are known (see 'CheckHidingMembers').
            if (inherited is null || !CanProgramOverride(inherited))
                return true;

            ReportMissingOverride(property, inherited, type);
            property.Override(inherited);
            return false;
        }

        if (inherited is null)
        {
            ReportNothingToOverride(property, type, span);
            return false;
        }

        if (FindReasonNotToOverride(inherited) is { } reason)
        {
            var error = _diagnostics.Report(
                DiagnosticDescriptors.Binder.CannotOverride, span, NotesAt(inherited, type), OwnerNameOf(inherited, type), property.Name, reason);
            if (inherited is PropertySymbol { DeclaringType: { } owner, HasBackingField: true, Declaration.Initializer: null } declared
                && reason == ModifierAdvice.NotOpen
                && !MayAssignInConstruction(owner, declared.Name))
            {
                _overridesOfUnassigned.Add((declared, error));
            }

            return false;
        }

        overridden = inherited;
        property.Override(overridden);
        var isValid = CheckOverrideVisibility(property.Modifiers, overridden, overridden.Visibility, type);

        // A 'private' setter of the overridden property has been reported.
        if (overridden is { HasSetter: true, SetterVisibility: not Visibility.Private } && !property.HasSetter)
        {
            ReportMissingSetter(property, overridden, type);
            isValid = false;
        }

        return CheckOverrideTypeOnceKnown(property, overridden) && CheckTypeAgainst(property.Implemented, property) && isValid;
    }

    /// <summary>
    /// Checks that the property that <paramref name="syntax"/> declares, one of a class with the modifier
    /// <paramref name="abstract"/>, has no initializer and no accessor with a body, or reports each.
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
    /// <paramref name="modifier"/>, but not its setter. That of a <c>let</c> has been reported.
    /// </summary>
    private void CheckSetterIsNotPrivate(PropertySymbol property, Modifier modifier)
    {
        if (property.Declaration is { IsVar: true } && FindSetterVisibility(property) is { Kind: ModifierKind.Private, Span: var span })
            _diagnostics.Report(DiagnosticDescriptors.Binder.PrivateSetterOfOverridableProperty, span, _source.GetText(modifier.Span), property.Name);
    }

    /// <summary>
    /// Checks that a visibility that the setter of <paramref name="property"/> is given is that of the setter of
    /// <paramref name="overridden"/>, or reports that it is not.
    /// </summary>
    /// <returns>Whether nothing is reported.</returns>
    private bool CheckVisibilityOfOverridingSetter(PropertySymbol property, ValueMemberSymbol overridden, DeclaredTypeSymbol type)
    {
        if (FindSetterVisibility(property) is not { Kind.Visibility: { } visibility } modifier || visibility == overridden.SetterVisibility)
            return true;

        _diagnostics.Report(
            DiagnosticDescriptors.Binder.OverrideSetterVisibilityMismatch,
            modifier.Span,
            NotesAt(overridden, type),
            property.Name,
            overridden.SetterVisibility.Keyword,
            OwnerNameOf(overridden, type),
            ModifierAdvice.RemoveFromSetter(property, visibility, overridden.SetterVisibility));
        return false;
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, one of <paramref name="type"/>, has no setter though
    /// <paramref name="overridden"/>, which it overrides or implements, has one. Only a <c>var</c> can have one.
    /// </summary>
    private void ReportMissingSetter(ValueSymbol member, ValueSymbol overridden, DeclaredTypeSymbol type)
    {
        var (missing, given) = member is PropertySymbol { IsMutable: false } ? ("be declared with 'var'", "a setter") : ("have a setter", "one");
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.OverrideWithoutSetter, DeclaredAtOf(member)!.Value, NotesAt(overridden, type), overridden.Name, missing, OwnerNameOf(overridden, type), given);
    }

    /// <summary>
    /// Gets the properties <paramref name="name"/> that <paramref name="type"/> inherits, from the closest base class out:
    /// each a <see cref="PropertySymbol"/>, or a <see cref="MetadataProperty"/>, which is the last. Those that it cannot
    /// use (see <see cref="IsInherited(PropertySymbol, DeclaredTypeSymbol)"/>) are not among them, and neither are the
    /// .NET ones that a subclass in another assembly cannot use.
    /// </summary>
    private IEnumerable<ValueMemberSymbol> InheritedPropertiesOf(DeclaredTypeSymbol type, string name)
    {
        foreach (var declaring in _types.HierarchyOf(NamedTypeOf(type)).Skip(1))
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
            else if (_members.FindMember(declaring, name, new UseSite(_types.MembersOf(type), type)) is { Declaring: var owner, Member.Kind: MetadataMemberKind.PropertyOrField }
                && owner.FindValueMember(name) is MetadataProperty { IsVisibleToDerivedTypes: true } dotNet)
            {
                yield return dotNet;
                yield break;
            }
        }
    }

    /// <summary>
    /// Gets why no class can override <paramref name="inherited"/>, one of <see cref="InheritedPropertiesOf"/>,
    /// or <see langword="null"/> if one can.
    /// </summary>
    private static string? FindReasonNotToOverride(ValueMemberSymbol inherited) => inherited switch
    {
        PropertySymbol { CanBeOverridden: true } => null,
        PropertySymbol { IsFinal: true } => ModifierAdvice.MarkedFinal,
        MetadataProperty property => FindReasonNotToOverride(AccessorOf(property)) ?? property.DeclarationObstacle,
        _ => ModifierAdvice.NotOpen,
    };

    /// <summary>
    /// Gets whether a property of the program can override <paramref name="inherited"/>, which also takes that it can declare one
    /// like it.
    /// </summary>
    private static bool CanProgramOverride(ValueMemberSymbol inherited)
        => FindReasonNotToOverride(inherited) is null;

    private static MetadataMethod AccessorOf(MetadataProperty property)
        => property.Getter?.Method ?? property.Setter?.Method ?? throw new UnreachableException("A property that a class inherits has an accessor that it can use.");
}
