using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityChecks;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The properties that those of a class or struct override or implement, and what an <c>abstract</c>
/// one cannot have.
/// </summary>
internal sealed partial class MemberChecks
{
    // What BoundProgram.OverridesOfUnassigned has.
    private readonly List<(PropertySymbol Property, Diagnostic Error)> _overridesOfUnassigned = [];

    /// <summary>
    /// Gets the properties without a first value that another one cannot override, each with that error.
    /// </summary>
    public IReadOnlyList<(PropertySymbol Property, Diagnostic Error)> OverridesOfUnassigned => _overridesOfUnassigned;

    /// <summary>
    /// Finds what <paramref name="property"/>, one of the class or struct <paramref name="type"/>, overrides, and checks what
    /// depends on the visibility that it has from there.
    /// </summary>
    /// <returns><inheritdoc cref="CheckPropertyOverride" path="/returns"/></returns>
    private bool BindPropertyOverride(PropertySymbol property, DeclaredTypeSymbol type)
    {
        var isValid = CheckPropertyOverride(property, type, out var overridden);
        if (!property.IsMarkedOverride)
            return isValid;

        CheckWrittenType(Diagnostics, unknown, property);
        if (!CheckSetterVisibility(Diagnostics, property))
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
        var inherited = membersOfTypes.InheritedPropertiesOf(type, property.Name).FirstOrDefault();

        // One that inherits another visibility from its base class implements nothing, and one that inherits
        // another only for its setter implements none that has a setter.
        if (inherited is not { Visibility: not Visibility.Public })
        {
            var canBeAssigned = inherited is not { HasSetter: true, SetterVisibility: not Visibility.Public };
            var toImplement = FindMembersToImplement(property, type, inherited, canBeAssigned);
            if (ReportUndeclarableDefault(property, inheritedMembers.InterfaceMembersLike(property, type).Concat(toImplement), span, type))
                return false;

            property.Implement([.. toImplement.Cast<ValueMemberSymbol>()]);
        }

        if (inherited is null && property.Implemented is [var implemented, ..])
        {
            if (property.IsMarkedOverride)
                return !ReportHidingMember(type, property, span) && CheckImplementation(property, property.Modifiers, type);

            ReportMissingOverride(property, implemented, type);
            return false;
        }

        if (!property.IsMarkedOverride)
        {
            // One that hides another member is reported once the methods of the class are known (see 'CheckHidingMembers').
            if (inherited is null || FindReasonNotToOverride(inherited) is not null)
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
            var error = Diagnostics.Report(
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
    public void CheckAbstractProperty(PropertyDeclaration syntax, Modifier @abstract)
    {
        var name = syntax.Name.Value as string ?? "";
        if (syntax.Initializer is not null)
            Diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberWithPart, @abstract.Span, name, "an initializer");
        if (syntax.Accessors is { Getter.Body: not null } or { Setter.Body: not null })
            Diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberWithPart, @abstract.Span, name, "a body");
    }

    /// <summary>
    /// Reports a <c>private</c> setter of <paramref name="property"/>, which a subclass can override because of
    /// <paramref name="modifier"/>, but not its setter. That of a <c>let</c> has been reported.
    /// </summary>
    public void CheckSetterIsNotPrivate(PropertySymbol property, Modifier modifier)
    {
        if (property.Declaration is { IsVar: true } && FindSetterVisibility(property) is { Kind: ModifierKind.Private, Span: var span })
            Diagnostics.Report(DiagnosticDescriptors.Binder.PrivateSetterOfOverridableProperty, span, source.GetText(modifier.Span), property.Name);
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

        Diagnostics.Report(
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
    private void ReportMissingSetter(MemberSymbol member, MemberSymbol overridden, DeclaredTypeSymbol type)
    {
        var (missing, given) = member is PropertySymbol { IsMutable: false } ? ("be declared with 'var'", "a setter") : ("have a setter", "one");
        Diagnostics.Report(
            DiagnosticDescriptors.Binder.OverrideWithoutSetter, DeclaredAtOf(member)!.Value, NotesAt(overridden, type), overridden.Name, missing, OwnerNameOf(overridden, type), given);
    }

    /// <summary>
    /// Gets whether a constructor or an <c>init</c> block of <paramref name="type"/> assigns
    /// <paramref name="name"/>, alone or after <c>self.</c>. A compound assignment reads it first, so it
    /// does not give it its first value.
    /// </summary>
    private static bool MayAssignInConstruction(DeclaredTypeSymbol type, string name)
    {
        return type.Declaration.Members.Any(member
            => member is ConstructorDeclaration or InitializerBlock && member.Contains(IsAssignment));

        bool IsAssignment(SyntaxNode syntax) => syntax is AssignmentStatement { Kind: AssignmentOperatorKind.Assign, Target: var assigned } && assigned switch
        {
            IdentifierExpression identifier => identifier.Name == name,
            MemberAccessExpression { Name: var member, Target: var target } => member == name && target.WithoutParentheses() is SelfExpression,
            _ => false,
        };
    }
}
