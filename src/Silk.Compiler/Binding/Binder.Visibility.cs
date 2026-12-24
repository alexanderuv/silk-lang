using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Visibility: which declarations of the program the code at a place can use, and which types a
/// declaration may show (rules 4.5.1 to 4.5.7).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether the code in <paramref name="scope"/> can use a declaration of the program. The
    /// program is one file, so it can use every top-level declaration (rule 4.5.2). A
    /// <c>protected</c> member cannot be used in subclasses yet, so it is like a <c>private</c> one (rule 4.5.6).
    /// </summary>
    /// <param name="visibility">The visibility of the declaration.</param>
    /// <param name="declaringType">The type that it is a member of, or <see langword="null"/> at the top level.</param>
    /// <param name="scope">The scope of the code.</param>
    private static bool IsVisible(Visibility visibility, DeclaredTypeSymbol? declaringType, Scope scope)
    {
        // A class can list an interface that is less visible than itself, whose members are no more visible (rule 4.5.1).
        if (declaringType is InterfaceSymbol && FindHiddenAround(declaringType, scope) is not null)
            return false;
        if (declaringType is null || visibility is Visibility.Public or Visibility.Internal)
            return true;

        for (var current = scope; current is not null; current = current.Parent)
        {
            if (current is TypeScope { Type: var around } && around == declaringType)
                return true;
        }

        return false;
    }

    private static bool IsVisible(FunctionSymbol function, Scope scope) => IsVisible(function.Visibility, function.EnclosingType, scope);

    /// <summary>
    /// Gets whether the code in <paramref name="scope"/> can use <paramref name="type"/>, if it can use
    /// the type that it is nested in.
    /// </summary>
    private static bool IsVisible(TypeSymbol type, Scope scope)
        => type is not DeclaredTypeSymbol declared || IsVisible(declared.Visibility, declared.DeclaringType, scope);

    /// <summary>
    /// Finds the closest of <paramref name="type"/> and the types that it is nested in that the code in
    /// <paramref name="scope"/> cannot use, or returns <see langword="null"/> if it can use all of them.
    /// </summary>
    private static DeclaredTypeSymbol? FindHiddenAround(DeclaredTypeSymbol type, Scope scope)
    {
        for (var around = type; around is not null; around = around.DeclaringType)
        {
            if (!IsVisible(around, scope))
                return around;
        }

        return null;
    }

    /// <summary>
    /// Reports that <paramref name="name"/>, of which <paramref name="type"/> has no member that the code
    /// in <paramref name="scope"/> can use, is that of a member, its own or an inherited one, that is not
    /// visible there (rule 4.5.7). It is used through the type itself if <paramref name="isStatic"/>.
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportHiddenMember(DeclaredTypeSymbol type, string name, TextSpan span, bool isStatic, Scope scope)
    {
        var named = NamedTypeOf(type);
        if (ReportProtectedMember(named, name, span, isStatic, scope))
            return true;

        if (HierarchyOf(named).Concat(type.AllInterfaces.Select(NamedTypeOf))
            .Select(declaring => FindHiddenVisibility(declaring, name, scope))
            .FirstOrDefault(static hidden => hidden is not null) is not { } visibility)
            return false;

        _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, name, visibility);
        return true;
    }

    /// <summary>
    /// Gets the visibility, as Silk writes it, of the property, method or nested type <paramref name="name"/>
    /// that <paramref name="type"/> itself has and that the code in <paramref name="scope"/> cannot use, or
    /// <see langword="null"/> if there is none. That of a type that the code cannot use is the one of the type. A .NET type
    /// also has those that it inherits.
    /// </summary>
    private string? FindHiddenVisibility(NamedType type, string name, Scope scope)
    {
        if (type.Type is not DeclaredTypeSymbol declared)
            return FindMember(type, name) is (_, { IsPublic: false } member) ? member.Visibility : null;

        if (declared is InterfaceSymbol && FindHiddenAround(declared, scope) is { } hidden)
            return declared.FindProperty(name) is not null || declared.FindMethods(name).Any() ? hidden.Visibility.Keyword : null;

        if (_bodyScopes[declared].LookupLocalType(name) is DeclaredTypeSymbol nested && !IsVisible(nested, scope))
            return nested.Visibility.Keyword;
        if (declared.FindProperty(name) is { } property && !IsVisible(property.Visibility, declared, scope))
            return property.Visibility.Keyword;
        return declared.FindMethods(name).FirstOrDefault(method => !IsVisible(method, scope))?.Visibility.Keyword;
    }

    private void ReportInaccessible(TextSpan span, string name, Visibility visibility)
        => _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, name, visibility.Keyword);

    /// <summary>
    /// Checks that <paramref name="function"/> is not more visible than the types that the program writes
    /// in its signature. An inferred return type is checked when it is inferred.
    /// </summary>
    /// <param name="function">The function, method or constructor.</param>
    /// <param name="modifiers">Its modifiers, of which the primary constructor has none.</param>
    /// <param name="parameterTypes">The type of each parameter.</param>
    /// <param name="returnType">The return type, or <see langword="null"/> if it is not written.</param>
    private void CheckShownTypes(FunctionSymbol function, IReadOnlyList<Modifier> modifiers, IEnumerable<TypeSyntax> parameterTypes, TypeSyntax? returnType)
    {
        var visibility = KnownVisibilityOf(function, modifiers);
        foreach (var (parameter, syntax) in function.Parameters.Zip(parameterTypes))
            CheckShownType(_diagnostics, function.Name, visibility, function.EnclosingType, parameter.Type, syntax.Span);
        if (returnType is not null)
            CheckShownType(_diagnostics, function.Name, visibility, function.EnclosingType, function.ReturnType, returnType.Span);
    }

    /// <summary>
    /// Checks <paramref name="function"/> as the other overload does, with the types that <paramref name="declaration"/> writes.
    /// </summary>
    private void CheckShownTypes(FunctionSymbol function, FunctionDeclaration declaration)
        => CheckShownTypes(function, declaration.Modifiers, declaration.Parameters.Select(static parameter => parameter.Type), declaration.ReturnType);

    /// <summary>
    /// Gets the visibility of <paramref name="function"/>, or <see langword="null"/> if <paramref name="modifiers"/>, its
    /// own, are errors that hide which one was meant, or what it should override is.
    /// </summary>
    private static Visibility? KnownVisibilityOf(FunctionSymbol function, IReadOnlyList<Modifier> modifiers)
        => Visibility.IsUnknown(modifiers, function.EnclosingType) || function is MethodSymbol { IsVisibilityKnown: false } ? null : function.Visibility;

    /// <summary>
    /// Gets the visibility of <paramref name="property"/>, or <see langword="null"/> if its modifiers are errors that hide
    /// which one was meant.
    /// </summary>
    private static Visibility? KnownVisibilityOf(PropertySymbol property)
        => Visibility.IsUnknown(property.Modifiers, property.DeclaringType) ? null : property.Visibility;

    /// <summary>
    /// Checks that <paramref name="shown"/>, a type that a declaration shows, is visible everywhere the
    /// declaration can be used, or reports to <paramref name="diagnostics"/> that it is not (rule 4.5.3).
    /// Every type of .NET that a program can name is <c>public</c>. Nothing is reported for a visibility
    /// that is not known, because its modifiers are errors.
    /// </summary>
    /// <param name="diagnostics">Where the error is reported.</param>
    /// <param name="name">The name of the declaration.</param>
    /// <param name="visibility">Its visibility, or <see langword="null"/> if that is not known.</param>
    /// <param name="declaringType">The type that it is a member of, or <see langword="null"/> at the top level.</param>
    /// <param name="shown">The type.</param>
    /// <param name="span">Where the type is written, or the name of the declaration if the type is inferred.</param>
    private static void CheckShownType(
        DiagnosticBag diagnostics, string name, Visibility? visibility, DeclaredTypeSymbol? declaringType, TypeSymbol shown, TextSpan span)
    {
        if (shown is not DeclaredTypeSymbol { IsVisibilityKnown: true } type
            || declaringType is { IsVisibilityKnown: false }
            || visibility is not { } known)
        {
            return;
        }

        if (FindLessVisible(type, known, declaringType) is { } limit)
            diagnostics.Report(DiagnosticDescriptors.Binder.ShowsLessVisibleType, span, name, known.Keyword, limit.Name, limit.Visibility.Keyword);
    }

    /// <summary>
    /// Finds <paramref name="shown"/>, or the type around it, that is not visible everywhere a declaration
    /// that shows it can be used. A nested type is visible only where the types around it are too.
    /// </summary>
    /// <param name="shown">The type that is shown.</param>
    /// <param name="visibility">The visibility of the declaration.</param>
    /// <param name="declaringType">The type that the declaration is a member of, or <see langword="null"/> at the top level.</param>
    /// <returns>The innermost type that is not, or <see langword="null"/> if they all are.</returns>
    private static DeclaredTypeSymbol? FindLessVisible(DeclaredTypeSymbol shown, Visibility visibility, DeclaredTypeSymbol? declaringType)
    {
        for (var limit = shown; limit is not null; limit = limit.DeclaringType)
        {
            if (!IsLimitedBy(limit, visibility, declaringType))
                return limit;
        }

        return null;
    }

    /// <summary>
    /// Gets whether the visibility of <paramref name="limit"/> covers every place where a declaration can
    /// be used, because its own visibility, or that of a type around it, ends there or before.
    /// </summary>
    private static bool IsLimitedBy(DeclaredTypeSymbol limit, Visibility visibility, DeclaredTypeSymbol? declaringType)
    {
        while (true)
        {
            var isCovered = (limit.Visibility, visibility) switch
            {
                (Visibility.Public, _) => true,
                (Visibility.Internal, Visibility.Internal or Visibility.Private) => true,
                (Visibility.Protected, Visibility.Protected) => declaringType == limit.DeclaringType,
                // A top-level 'private' type is visible in the file that names it.
                (Visibility.Protected or Visibility.Private, Visibility.Private) => limit.DeclaringType is null || IsInside(declaringType, limit.DeclaringType),
                _ => false,
            };
            if (isCovered || declaringType is null)
                return isCovered;

            (visibility, declaringType) = (declaringType.Visibility, declaringType.DeclaringType);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> is <paramref name="outer"/> or is nested in it, at any depth.
    /// </summary>
    private static bool IsInside(DeclaredTypeSymbol? type, DeclaredTypeSymbol outer)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            if (current == outer)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Checks that the visibility that the program writes on the setter of <paramref name="property"/> is
    /// less than that of the property (rule 4.22.6), or reports that it is not.
    /// </summary>
    private bool CheckSetterVisibility(PropertySymbol property)
    {
        // Which visibility the property was meant to have may not be known, because its modifiers have been reported.
        if (Visibility.IsUnknown(property.Modifiers, property.DeclaringType)
            || FindSetterVisibility(property) is not { Kind.Visibility: { } visibility } modifier
            || visibility.IsLessThan(property.Visibility))
        {
            return true;
        }

        _diagnostics.Report(DiagnosticDescriptors.Binder.SetterNotLessVisible, modifier.Span, property.Name, property.Visibility.Keyword);
        return false;
    }

    /// <summary>
    /// Finds the modifier that gives the setter of <paramref name="property"/> a visibility of its own, or
    /// <see langword="null"/> if there is none.
    /// </summary>
    private static Modifier? FindSetterVisibility(PropertySymbol property)
        => Visibility.FindModifier(property.Declaration?.Accessors?.Setter?.Modifiers ?? [], property.DeclaringType);

    /// <summary>
    /// Checks that <paramref name="property"/> is not more visible than its type, if the program writes that. An
    /// inferred one is checked when it is inferred.
    /// </summary>
    private void CheckWrittenType(PropertySymbol property)
    {
        if (property.Declaration is { Type.Span: var span })
            CheckShownType(_diagnostics, property.Name, KnownVisibilityOf(property), property.DeclaringType, property.Type, span);
    }
}
