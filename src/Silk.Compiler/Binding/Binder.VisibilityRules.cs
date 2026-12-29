using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether the code in <paramref name="scope"/> can use a declaration of the program, apart from what a
    /// subclass can use of a base class. The program is one file, so it can use every top-level declaration.
    /// </summary>
    /// <param name="visibility">The visibility of the declaration.</param>
    /// <param name="declaringType">The type that it is a member of, or <see langword="null"/> at the top level.</param>
    /// <param name="scope">The scope of the code.</param>
    private static bool IsVisibleWithoutInheritance(Visibility visibility, DeclaredTypeSymbol? declaringType, Scope scope)
    {
        // A class can list an interface that is less visible than itself, whose members are no more visible.
        if (declaringType is InterfaceSymbol && FindHiddenAround(declaringType, scope) is not null)
            return false;
        return declaringType is null || visibility is Visibility.Public or Visibility.Internal || IsIn(declaringType, scope);
    }

    /// <summary>
    /// Gets whether <paramref name="scope"/> is that of code in <paramref name="type"/>, or in a type nested in it.
    /// </summary>
    private static bool IsIn(DeclaredTypeSymbol type, Scope scope)
    {
        for (var current = scope; current is not null; current = current.Parent)
        {
            if (current is TypeScope { Type: var around } && around == type)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether the code at <paramref name="site"/> can use a member of the program that is not a constructor: it is
    /// visible there, or it is a <c>protected</c> one that the code can use as that of a subclass.
    /// </summary>
    /// <param name="visibility">The visibility of the member.</param>
    /// <param name="declaringType">The type that declares it, or <see langword="null"/> at the top level.</param>
    /// <param name="site">The use.</param>
    private static bool IsVisible(Visibility visibility, DeclaredTypeSymbol? declaringType, UseSite site)
        => IsVisibleWithoutInheritance(visibility, declaringType, site.Scope)
            || visibility == Visibility.Protected && declaringType is not null && IsUsableInSubclass(declaringType, site);

    private static bool IsVisible(FunctionSymbol method, UseSite site) => IsVisible(method.Visibility, method.EnclosingType, site);

    private static bool IsVisible(PropertySymbol property, UseSite site) => IsVisible(property.Visibility, property.DeclaringType, site);

    /// <summary>
    /// Gets whether the code in <paramref name="scope"/> can create an object with <paramref name="constructor"/>. A
    /// subclass can call a <c>protected</c> one only for the base part of its objects.
    /// </summary>
    private static bool IsConstructorVisible(FunctionSymbol constructor, Scope scope)
        => IsVisibleWithoutInheritance(constructor.Visibility, constructor.EnclosingType, scope);

    /// <summary>
    /// Gets whether the code in <paramref name="scope"/> can use <paramref name="type"/>, if it can use
    /// the type that it is nested in.
    /// </summary>
    private static bool IsVisible(TypeSymbol type, Scope scope)
        => type is not DeclaredTypeSymbol declared || IsVisible(declared.Visibility, declared.DeclaringType, new UseSite(scope, Receiver: null));

    /// <summary>
    /// Gets whether the code in <paramref name="scope"/> can use <paramref name="type"/>, one of .NET: it, and each type that it
    /// is nested in, is public, or <c>protected</c> and the code is in a subclass of the type around it.
    /// </summary>
    private static bool IsVisible(MetadataTypeSymbol type, Scope scope)
    {
        for (var around = type; around is not null; around = around.DeclaringType)
        {
            if (around is { Visibility: Visibility.Protected, DeclaringType: { } outer } && !SubclassesAround(outer, scope).Any())
                return false;
        }

        return type.CanBeNamed;
    }

    /// <summary>
    /// Gets whether the code at <paramref name="site"/> can use <paramref name="accessor"/> of a .NET property.
    /// </summary>
    private static bool IsVisible(MetadataAccessor accessor, UseSite site)
        => accessor.Method is { } method && (!method.IsProtected || IsUsableInSubclass(method.DeclaringType, site));

    /// <summary>
    /// Gets whether the code at <paramref name="site"/> is in a subclass of <paramref name="declaring"/> and can use
    /// the <c>protected</c> members of that class there: it needs none of its objects, or it uses one that is
    /// of the subclass.
    /// </summary>
    private static bool IsUsableInSubclass(TypeSymbol declaring, UseSite site)
        => SubclassesAround(declaring, site.Scope).Any(around => site.Receiver is null || site.Receiver is ClassSymbol receiver && receiver.IsOrExtends(around));

    /// <summary>
    /// Gets the classes around <paramref name="scope"/>, innermost first, that extend <paramref name="declaring"/>.
    /// </summary>
    private static IEnumerable<ClassSymbol> SubclassesAround(TypeSymbol declaring, Scope scope)
    {
        for (var current = scope; current is not null; current = current.Parent)
        {
            if (current is TypeScope { Type: ClassSymbol around } && around.Extends(declaring))
                yield return around;
        }
    }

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
    /// Finds the class that the receiver must be of for the code at <paramref name="site"/> to use
    /// <paramref name="member"/>: the innermost class around it that extends the one that declares the member. There is
    /// none if another receiver would not help.
    /// </summary>
    private static ClassSymbol? FindClassOfReceiver(HiddenMember member, UseSite site)
        => member.Visibility == Visibility.Protected.Keyword && !IsUsableInSubclass(member.Declaring, site)
            ? SubclassesAround(member.Declaring, site.Scope).FirstOrDefault()
            : null;

    /// <summary>
    /// Finds <paramref name="shown"/>, or the type around it, that is not visible everywhere a declaration
    /// that shows it can be used. A nested type is visible only where the types around it are too. A .NET type that is neither
    /// public nor <c>protected</c> is never shown, because no program can name it.
    /// </summary>
    /// <param name="shown">The type that is shown.</param>
    /// <param name="visibility">The visibility of the declaration.</param>
    /// <param name="declaringType">The type that the declaration is a member of, or <see langword="null"/> at the top level.</param>
    /// <returns>The innermost type that is not and its visibility, or <see langword="null"/> if they all are.</returns>
    private static (NamedTypeSymbol Type, Visibility Visibility)? FindLessVisible(NamedTypeSymbol shown, Visibility visibility, DeclaredTypeSymbol? declaringType)
    {
        for (var limit = shown; limit is not null;)
        {
            if (!IsLimitedBy(limit.Visibility, limit.DeclaringType, visibility, declaringType))
                return (limit, limit.Visibility);

            limit = limit.DeclaringType;
        }

        return null;
    }

    /// <summary>
    /// Gets whether the visibility <paramref name="limit"/> of a type that <paramref name="outer"/> declares covers
    /// every place where a declaration can be used, because its own visibility, or that of a type around it, ends there
    /// or before.
    /// </summary>
    private static bool IsLimitedBy(Visibility limit, NamedTypeSymbol? outer, Visibility visibility, DeclaredTypeSymbol? declaringType)
    {
        while (true)
        {
            var isCovered = (limit, visibility) switch
            {
                (Visibility.Public, _) => true,
                (Visibility.Internal, Visibility.Internal or Visibility.Private) => true,
                (Visibility.Protected, Visibility.Protected) => IsOrExtends(declaringType, outer),
                // A top-level 'private' type is visible in the file that names it.
                (Visibility.Private, Visibility.Private) => outer is null || TypesAround(declaringType).Contains(outer),
                (Visibility.Protected, Visibility.Private) => TypesAround(declaringType).Any(around => IsOrExtends(around, outer)),
                _ => false,
            };
            if (isCovered || declaringType is null)
                return isCovered;

            (visibility, declaringType) = (declaringType.Visibility, declaringType.DeclaringType);
        }

        static bool IsOrExtends(DeclaredTypeSymbol? type, NamedTypeSymbol? other) => type == other || other is not null && type is ClassSymbol @class && @class.Extends(other);
    }

    /// <summary>
    /// Gets <paramref name="type"/> and the types that it is nested in, innermost first.
    /// </summary>
    private static IEnumerable<DeclaredTypeSymbol> TypesAround(DeclaredTypeSymbol? type)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
            yield return current;
    }
}
