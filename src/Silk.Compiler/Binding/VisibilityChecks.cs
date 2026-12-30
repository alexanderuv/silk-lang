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
    /// Checks that <paramref name="member"/> is not more visible than <paramref name="type"/>, its own, or reports that at
    /// <paramref name="span"/>.
    /// </summary>
    public static void CheckShownType(DiagnosticBag diagnostics, UnknownMembers unknown, MemberSymbol member, TypeSymbol type, TextSpan span)
        => CheckShownType(diagnostics, member.Name, KnownVisibilityOf(unknown, member, member.Modifiers), member.ContainingType as DeclaredTypeSymbol, type, span);

    /// <summary>
    /// Gets the visibility of <paramref name="member"/>, or <see langword="null"/> if an error in its <paramref name="modifiers"/> or in
    /// what it overrides hides which one was meant.
    /// </summary>
    private static Visibility? KnownVisibilityOf(UnknownMembers unknown, MemberSymbol member, IReadOnlyList<Modifier> modifiers)
    {
        var type = member.ContainingType as DeclaredTypeSymbol;
        return Visibility.IsUnknown(modifiers, type) || type is not null && member.IsMarkedOverride && unknown.IsUnchecked(type, member.SimpleName)
            ? null
            : member.Visibility;
    }

    /// <summary>
    /// Checks that <paramref name="shown"/>, a type that a declaration shows, is visible everywhere the
    /// declaration can be used, or reports to <paramref name="diagnostics"/> that it is not.
    /// </summary>
    /// <param name="diagnostics">Where the error is reported.</param>
    /// <param name="name">The name of the declaration.</param>
    /// <param name="visibility">Its visibility, or <see langword="null"/> if an error hides it, and then nothing is reported.</param>
    /// <param name="declaringType">The type that it is a member of, or <see langword="null"/> at the top level.</param>
    /// <param name="shown">The type.</param>
    /// <param name="span">Where the type is written, or the name of the declaration if the type is inferred.</param>
    private static void CheckShownType(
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
        if (Visibility.IsUnknown(property.Modifiers, property.DeclaringType)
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
            CheckShownType(diagnostics, unknown, property, property.Type, span);
    }
}
