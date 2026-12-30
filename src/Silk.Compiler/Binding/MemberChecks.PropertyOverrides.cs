using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityChecks;

namespace Silk.Compiler.Binding;

/// <summary>
/// The setter of a property that overrides or implements another one, and what an <c>abstract</c> property cannot have.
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
    /// Checks that <paramref name="member"/>, an <c>override</c> in <paramref name="type"/>, has a setter if
    /// <paramref name="ofBase"/> or a member that it implements has one, or reports that it has none.
    /// </summary>
    private bool CheckHasSetter(MemberSymbol member, MemberSymbol? ofBase, DeclaredTypeSymbol type)
    {
        if (member is not PropertySymbol { HasSetter: false } property)
            return true;

        // A 'private' setter of the overridden property has been reported.
        var withSetter = ofBase is ValueMemberSymbol { HasSetter: true } inherited
            ? inherited.SetterVisibility == Visibility.Private ? null : inherited
            : property.Implemented.FirstOrDefault(other => other.HasSetter && !IsCheckedInBaseClass(property, other));
        if (withSetter is null)
            return true;

        ReportMissingSetter(property, withSetter, type);
        return false;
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
    /// Checks that a visibility that the setter of <paramref name="property"/>, an <c>override</c>, is given is that of the setter
    /// which it overrides. A new setter must not be <c>private</c> if a subclass can override the property.
    /// </summary>
    /// <returns>Whether nothing is reported.</returns>
    private bool CheckVisibilityOfOverridingSetter(PropertySymbol property)
    {
        var type = property.DeclaringType!;
        ValueMemberSymbol[] inherited = property.Overridden is { } ofBase ? [ofBase, .. property.Implemented] : [.. property.Implemented];
        if (inherited.FirstOrDefault(static other => other is { HasSetter: true, SetterVisibility: not Visibility.Private }) is not { } overridden)
        {
            if (inherited.Length > 0 && inherited.All(static other => !other.HasSetter) && property.CanBeOverridden && type is ClassSymbol { CanBeExtended: true })
                CheckSetterIsNotPrivate(property, property.Modifiers.First(static modifier => modifier.Kind is ModifierKind.Override or ModifierKind.Abstract));
            return true;
        }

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
            DiagnosticDescriptors.Binder.OverrideWithoutSetter, member.DeclaredAt!.Value, NotesAt(overridden, type), overridden.Name, missing, OwnerNameOf(overridden, type), given);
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
