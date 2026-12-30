using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

/// <summary>
/// The checks that a declaration shows no type which is less visible than itself, and that a setter is less visible than its property. The
/// errors go to the diagnostics that each of them gets.
/// </summary>
internal static class VisibilityChecks
{
    /// <summary>
    /// Checks that <paramref name="function"/> is not more visible than the types that the program writes
    /// in its signature. An inferred return type is checked when it is inferred.
    /// </summary>
    /// <param name="diagnostics">Where the errors are reported.</param>
    /// <param name="unknown">The members that are not known because of an error.</param>
    /// <param name="function">The function, method or constructor.</param>
    /// <param name="modifiers">Its modifiers, of which the primary constructor has none.</param>
    /// <param name="parameterTypes">The type of each parameter.</param>
    /// <param name="returnType">The return type, or <see langword="null"/> if it is not written.</param>
    public static void CheckShownTypes(DiagnosticBag diagnostics, UnknownMembers unknown, FunctionSymbol function, IReadOnlyList<Modifier> modifiers, IEnumerable<TypeSyntax> parameterTypes, TypeSyntax? returnType)
    {
        var visibility = KnownVisibilityOf(unknown, function, modifiers);
        foreach (var (parameter, syntax) in function.Parameters.Zip(parameterTypes))
            CheckShownType(diagnostics, function.Name, visibility, function.EnclosingType, parameter.Type, syntax.Span);
        if (returnType is not null)
            CheckShownType(diagnostics, function.Name, visibility, function.EnclosingType, function.ReturnType, returnType.Span);
    }

    /// <summary>
    /// Checks <paramref name="function"/> as the other overload does, with the types that <paramref name="declaration"/> writes.
    /// </summary>
    public static void CheckShownTypes(DiagnosticBag diagnostics, UnknownMembers unknown, FunctionSymbol function, FunctionDeclaration declaration)
        => CheckShownTypes(diagnostics, unknown, function, declaration.Modifiers, declaration.Parameters.Select(static parameter => parameter.Type), declaration.ReturnType);

    /// <summary>
    /// Gets the visibility of <paramref name="function"/>, or <see langword="null"/> if <paramref name="modifiers"/>, its
    /// own, are errors that hide which one was meant, or if it has that of a member which is
    /// not known.
    /// </summary>
    public static Visibility? KnownVisibilityOf(UnknownMembers unknown, FunctionSymbol function, IReadOnlyList<Modifier> modifiers)
        => Visibility.IsUnknown(modifiers, function.EnclosingType)
            || function is MethodSymbol { IsOverride: true } && IsUncheckedOverride(unknown, function)
                ? null
                : function.Visibility;

    /// <summary>
    /// Gets the visibility of <paramref name="property"/>, or <see langword="null"/> if its modifiers are errors that hide
    /// which one was meant, or if it has that of a member which is not known.
    /// </summary>
    public static Visibility? KnownVisibilityOf(UnknownMembers unknown, PropertySymbol property)
        => HasUnknownVisibility(property) || property.IsOverride && IsUncheckedOverride(unknown, property) ? null : property.Visibility;

    /// <summary>
    /// Gets whether the modifiers of <paramref name="property"/> do not tell which visibility it was meant to have, because
    /// they have been reported.
    /// </summary>
    private static bool HasUnknownVisibility(PropertySymbol property)
        => Visibility.IsUnknown(property.Modifiers, property.DeclaringType);

    private static bool IsUncheckedOverride(UnknownMembers unknown, MemberSymbol member) => member.ContainingType is DeclaredTypeSymbol type && unknown.IsUnchecked(type, member.SimpleName);

    /// <summary>
    /// Checks that <paramref name="shown"/>, a type that a declaration shows, is visible everywhere the
    /// declaration can be used, or reports to <paramref name="diagnostics"/> that it is not.
    /// Nothing is reported for a visibility that is not known, because its modifiers are errors.
    /// </summary>
    /// <param name="diagnostics">Where the error is reported.</param>
    /// <param name="name">The name of the declaration.</param>
    /// <param name="visibility">Its visibility, or <see langword="null"/> if that is not known.</param>
    /// <param name="declaringType">The type that it is a member of, or <see langword="null"/> at the top level.</param>
    /// <param name="shown">The type.</param>
    /// <param name="span">Where the type is written, or the name of the declaration if the type is inferred.</param>
    public static void CheckShownType(
        DiagnosticBag diagnostics, string name, Visibility? visibility, DeclaredTypeSymbol? declaringType, TypeSymbol shown, TextSpan span)
    {
        if (shown.WithoutArrays is not NamedTypeSymbol type
            || type is DeclaredTypeSymbol { IsVisibilityKnown: false }
            || declaringType is { IsVisibilityKnown: false }
            || visibility is not { } known)
        {
            return;
        }

        if (FindLessVisible(type, known, declaringType) is var (limit, less))
            diagnostics.Report(DiagnosticDescriptors.Binder.ShowsLessVisibleType, span, name, known.Keyword, limit.Name, less.Keyword);
    }

    /// <summary>
    /// Checks that the visibility that the program writes on the setter of <paramref name="property"/> is
    /// less than that of the property, or reports that it is not.
    /// </summary>
    public static bool CheckSetterVisibility(DiagnosticBag diagnostics, PropertySymbol property)
    {
        if (HasUnknownVisibility(property)
            || FindSetterVisibility(property) is not { Kind.Visibility: { } visibility } modifier
            || visibility.IsLessThan(property.Visibility))
        {
            return true;
        }

        var canBeLess = property.Visibility != Visibility.Private;
        var advice = ModifierAdvice.RemoveFromSetter(property, visibility);
        diagnostics.Report(
            DiagnosticDescriptors.Binder.SetterNotLessVisible,
            modifier.Span,
            property.Name,
            canBeLess ? "must be" : "cannot be",
            property.Visibility.Keyword,
            canBeLess && advice.Length > 0 ? $", or have no visibility of its own{advice}" : advice);
        return false;
    }

    /// <summary>
    /// Finds the modifier that gives the setter of <paramref name="property"/> a visibility of its own, or
    /// <see langword="null"/> if there is none.
    /// </summary>
    public static Modifier? FindSetterVisibility(PropertySymbol property)
        => Visibility.FindModifier(property.Declaration?.Accessors?.Setter?.Modifiers ?? [], property.DeclaringType);

    /// <summary>
    /// Checks that <paramref name="property"/> is not more visible than its type, if the program writes that. An
    /// inferred one is checked when it is inferred.
    /// </summary>
    public static void CheckWrittenType(DiagnosticBag diagnostics, UnknownMembers unknown, PropertySymbol property)
    {
        if (property.Declaration is { Type.Span: var span })
            CheckShownType(diagnostics, property.Name, KnownVisibilityOf(unknown, property), property.DeclaringType, property.Type, span);
    }
}
