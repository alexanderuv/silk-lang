using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Visibility: which declarations of the program and members of .NET types the code at a place can use, and which types
/// a declaration may show (rules 4.5.1 to 4.5.7).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether the code in <paramref name="scope"/> can use a declaration of the program, apart from what a
    /// subclass can use of a base class. The program is one file, so it can use every top-level declaration (rule 4.5.2).
    /// </summary>
    /// <param name="visibility">The visibility of the declaration.</param>
    /// <param name="declaringType">The type that it is a member of, or <see langword="null"/> at the top level.</param>
    /// <param name="scope">The scope of the code.</param>
    private static bool IsVisibleWithoutInheritance(Visibility visibility, DeclaredTypeSymbol? declaringType, Scope scope)
    {
        // A class can list an interface that is less visible than itself, whose members are no more visible (rule 4.5.1).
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
    /// visible there, or it is a <c>protected</c> one that the code can use as that of a subclass (rule 4.5.6).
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
    /// subclass can call a <c>protected</c> one only for the base part of its objects (rule 4.5.6).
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
            if (around is { IsProtected: true, DeclaringType: { } outer } && !SubclassesAround(outer, scope).Any())
                return false;
        }

        return type.IsVisibleToSubclasses;
    }

    /// <summary>
    /// Gets whether the code at <paramref name="site"/> can use <paramref name="accessor"/> of a .NET property.
    /// </summary>
    private static bool IsVisible(MetadataAccessor accessor, UseSite site)
        => accessor.Method is { } method && (!method.IsProtected || IsUsableInSubclass(method.DeclaringType, site));

    /// <summary>
    /// Gets whether the code at <paramref name="site"/> is in a subclass of <paramref name="declaring"/> and can use
    /// the <c>protected</c> members of that class there (rule 4.5.6): it needs none of its objects, or it uses one that is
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
    /// Finds the interfaces that a class or struct lists although they are less visible than itself, the types that their
    /// overrides show, and the types around them. The subclasses of a class list the interfaces again in .NET, calls of its
    /// methods use their default values, and calls on <c>super</c> run their overrides (see
    /// <see cref="DeclaredTypeSymbol.IsNeededInAssembly"/>).
    /// </summary>
    private void FindTypesNeededInAssembly()
    {
        foreach (var type in _typesInOrder.Where(static type => type is not InterfaceSymbol))
        {
            var hidden = type.AllInterfaces.OfType<InterfaceSymbol>().SelectMany(static inherited => ShownByOverrides(inherited).Prepend(inherited));
            foreach (var around in hidden.SelectMany(TypesAround))
                around.IsNeededInAssembly |= !IsLimitedBy(around.Visibility, around.DeclaringType, type.Visibility, type.DeclaringType);
        }

        // The parameters have the types of those of the overridden member.
        static IEnumerable<DeclaredTypeSymbol> ShownByOverrides(InterfaceSymbol type)
            => type.Methods.Where(IsOverrideInInterface).Select(static method => method.ReturnType)
                .Concat(type.Properties.Where(static property => !property.Implemented.IsEmpty).Select(static property => property.Type))
                .Select(WithoutArrays)
                .OfType<DeclaredTypeSymbol>();
    }

    /// <summary>
    /// Reports that <paramref name="name"/>, of which <paramref name="type"/> has no member that the code
    /// at <paramref name="site"/> can use, is that of a member, its own or an inherited one, that is not
    /// visible there (rule 4.5.7).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportHiddenMember(DeclaredTypeSymbol type, string name, TextSpan span, UseSite site)
    {
        var hidden = HierarchyOf(NamedTypeOf(type)).SelectMany(declaring => FindHiddenMembers(declaring, name, site));
        if (ClosestToUsable(hidden.Concat(FindHiddenInInterfaces(type, name, site)), site) is not { } closest)
            return false;

        ReportInaccessible(span, name, closest, site);
        return true;
    }

    /// <summary>
    /// Finds the property, methods or nested type <paramref name="name"/> that <paramref name="type"/> itself has and that
    /// the code at <paramref name="site"/> cannot use. In an interface that the code cannot use, that is every one, and its
    /// visibility is the one of the interface. A .NET type also has those that it inherits, and gives only one of them.
    /// </summary>
    private IEnumerable<HiddenMember> FindHiddenMembers(NamedType type, string name, UseSite site)
    {
        if (type.Type is not DeclaredTypeSymbol declared)
            return FindMember(type, name, site) is { IsUsable: false } found ? [found.AsHidden()] : [];

        var (property, methods) = (declared.FindProperty(name), declared.FindMethods(name));
        if (declared is InterfaceSymbol && FindHiddenAround(declared, site.Scope) is { } around)
        {
            return (property is null ? methods : methods.Prepend<ValueSymbol>(property))
                .Select(member => new HiddenMember(declared, around.Visibility.Keyword, member));
        }

        if (_bodyScopes[declared].LookupLocalType(name) is DeclaredTypeSymbol nested && !IsVisible(nested, site.Scope))
            return [new HiddenMember(declared, nested.Visibility.Keyword, nested)];
        if (property is not null && !IsVisible(property, site))
            return [new HiddenMember(declared, property.Visibility.Keyword, property)];

        return methods.Where(method => !IsVisible(method, site)).Select(method => new HiddenMember(declared, method.Visibility.Keyword, method));
    }

    /// <summary>
    /// Finds the members <paramref name="name"/> of the interfaces that <paramref name="type"/> has, as
    /// <see cref="FindHiddenMembers"/> does. Only an interface inherits those that are static or types (rule 4.10.3).
    /// </summary>
    private IEnumerable<HiddenMember> FindHiddenInInterfaces(DeclaredTypeSymbol type, string name, UseSite site)
        => type.AllInterfaces.Select(NamedTypeOf)
            .Where(inherited => type is InterfaceSymbol || inherited.Type is DeclaredTypeSymbol || FindMember(inherited, name, site) is { Member.IsStatic: false })
            .SelectMany(inherited => FindHiddenMembers(inherited, name, site));

    /// <summary>
    /// Gets the first of <paramref name="hidden"/>, members that the code at <paramref name="site"/> cannot use, that it
    /// could use on another object, which says more than one that it cannot use at all. If there is none, it is the first.
    /// </summary>
    private static HiddenMember? ClosestToUsable(IEnumerable<HiddenMember> hidden, UseSite site)
        => hidden.OrderByDescending(member => FindClassOfReceiver(member, site) is not null).FirstOrDefault();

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
    /// Says why the code at <paramref name="site"/> cannot use an accessor: its visibility, with the receiver that it needs
    /// if another one would help. If the accessor overrides one in another class, that may be so only for the other one.
    /// </summary>
    /// <param name="accessor">The accessor, and then those that it overrides, innermost first.</param>
    /// <param name="site">The use.</param>
    private static string DescribeVisibility(IEnumerable<HiddenMember> accessor, UseSite site)
    {
        var closest = ClosestToUsable(accessor, site) ?? throw new UnreachableException("There is at least the accessor itself.");
        return FindClassOfReceiver(closest, site) is { Name: var name } ? $"{closest.Visibility}; in '{name}' it needs a receiver of type '{name}'" : closest.Visibility;
    }

    /// <summary>
    /// Says why the code at <paramref name="site"/> cannot use the accessor of <paramref name="property"/> that
    /// <paramref name="accessorOf"/> gets, as the other overload does.
    /// </summary>
    private static string DescribeVisibility(MetadataProperty property, Func<MetadataProperty, MetadataAccessor?> accessorOf, UseSite site)
    {
        return DescribeVisibility(FindAccessors(), site);

        IEnumerable<HiddenMember> FindAccessors()
        {
            for (var declared = property; declared is not null; declared = declared.Overridden)
            {
                if (accessorOf(declared) is { } accessor)
                    yield return new HiddenMember(declared.DeclaringType, accessor.Visibility, Member: null);
            }
        }
    }

    /// <summary>
    /// Reports that the code at <paramref name="site"/> cannot use the member <paramref name="name"/>, named at
    /// <paramref name="span"/>, which <paramref name="member"/> describes.
    /// </summary>
    private void ReportInaccessible(TextSpan span, string name, HiddenMember member, UseSite site)
    {
        if (FindClassOfReceiver(member, site) is { } needed)
        {
            var (declaring, @class) = TypeNames.Of(member.Declaring, needed);
            _diagnostics.Report(DiagnosticDescriptors.Binder.ProtectedMemberOfOtherReceiver, span, declaring, name, @class);
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, name, member.Visibility);
        }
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
    /// own, are errors that hide which one was meant, if it has an unknown one, or if it has that of a member which is
    /// not known.
    /// </summary>
    private Visibility? KnownVisibilityOf(FunctionSymbol function, IReadOnlyList<Modifier> modifiers)
        => ((Declaration?)function.Declaration ?? (function as ConstructorSymbol)?.Syntax) is { HasUnknownModifier: true }
            || Visibility.IsUnknown(modifiers, function.EnclosingType)
            || function is MethodSymbol { IsOverride: true } && IsUncheckedOverride(function)
                ? null
                : function.Visibility;

    /// <summary>
    /// Gets the visibility of <paramref name="property"/>, or <see langword="null"/> if its modifiers are errors that hide
    /// which one was meant, or if it has that of a member which is not known.
    /// </summary>
    private Visibility? KnownVisibilityOf(PropertySymbol property)
        => HasUnknownVisibility(property) || property.IsOverride && IsUncheckedOverride(property) ? null : property.Visibility;

    /// <summary>
    /// Gets whether the modifiers of <paramref name="property"/> do not tell which visibility it was meant to have, because
    /// they have been reported.
    /// </summary>
    private static bool HasUnknownVisibility(PropertySymbol property)
        => property.Declaration is { HasUnknownModifier: true } || Visibility.IsUnknown(property.Modifiers, property.DeclaringType);

    private bool IsUncheckedOverride(ValueSymbol member) => DeclaringTypeOfMember(member) is { } type && IsUnchecked(type, NameOf(member));

    /// <summary>
    /// Checks that <paramref name="shown"/>, a type that a declaration shows, is visible everywhere the
    /// declaration can be used, or reports to <paramref name="diagnostics"/> that it is not (rule 4.5.3).
    /// Nothing is reported for a visibility that is not known, because its modifiers are errors.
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
        if (WithoutArrays(shown) is not NamedTypeSymbol type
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
    /// Gets the type of the elements of <paramref name="type"/> if that is an array, also one of arrays, and otherwise the
    /// type itself, without its <c>?</c>.
    /// </summary>
    private static TypeSymbol WithoutArrays(TypeSymbol type)
    {
        type = type.NonNullable;
        while (type is ArrayTypeSymbol array)
            type = array.ElementType;
        return type;
    }

    /// <summary>
    /// Finds <paramref name="shown"/>, or the type around it, that is not visible everywhere a declaration
    /// that shows it can be used. A nested type is visible only where the types around it are too.
    /// </summary>
    /// <param name="shown">The type that is shown.</param>
    /// <param name="visibility">The visibility of the declaration.</param>
    /// <param name="declaringType">The type that the declaration is a member of, or <see langword="null"/> at the top level.</param>
    /// <returns>The innermost type that is not and its visibility, or <see langword="null"/> if they all are.</returns>
    private static (NamedTypeSymbol Type, Visibility Visibility)? FindLessVisible(NamedTypeSymbol shown, Visibility visibility, DeclaredTypeSymbol? declaringType)
    {
        for (var limit = shown; limit is not null;)
        {
            // A program cannot name a .NET type that is neither public nor protected.
            var (visibilityOfLimit, outer) = limit switch
            {
                DeclaredTypeSymbol declared => (declared.Visibility, (NamedTypeSymbol?)declared.DeclaringType),
                MetadataTypeSymbol { IsProtected: true, DeclaringType: var declaring } => (Visibility.Protected, declaring),
                _ => (Visibility.Public, (limit as MetadataTypeSymbol)?.DeclaringType),
            };
            if (!IsLimitedBy(visibilityOfLimit, outer, visibility, declaringType))
                return (limit, visibilityOfLimit);

            limit = outer;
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

    /// <summary>
    /// Checks that the visibility that the program writes on the setter of <paramref name="property"/> is
    /// less than that of the property (rule 4.22.6), or reports that it is not.
    /// </summary>
    private bool CheckSetterVisibility(PropertySymbol property)
    {
        if (HasUnknownVisibility(property)
            || FindSetterVisibility(property) is not { Kind.Visibility: { } visibility } modifier
            || visibility.IsLessThan(property.Visibility))
        {
            return true;
        }

        // A setter that may be meant to be less visible than its property, but not by this, is not made as visible.
        var advice = property.IsOverride || visibility == property.Visibility || visibility == Visibility.Public || property.Visibility == Visibility.Private
            ? $", or have no visibility of its own; remove '{visibility.Keyword}'"
            : "";
        _diagnostics.Report(DiagnosticDescriptors.Binder.SetterNotLessVisible, modifier.Span, property.Name, property.Visibility.Keyword, advice);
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

    /// <summary>
    /// The use of a member, which decides together with the visibility of the member whether the code can use it.
    /// </summary>
    /// <param name="Scope">The scope of the code.</param>
    /// <param name="Receiver">
    /// The type of the object that the member is used on, or <see langword="null"/> if a subclass can use a
    /// <c>protected</c> member whatever that is: on <c>super</c>, and where the member needs no object because it is
    /// static or a type.
    /// </param>
    private readonly record struct UseSite(Scope Scope, TypeSymbol? Receiver)
    {
        /// <summary>
        /// Gets whether the use is known to be through the type itself, so that it means no instance member. Without a
        /// <see cref="Receiver"/>, it can also be on <c>super</c>.
        /// </summary>
        public bool IsThroughType { get; private init; }

        /// <summary>
        /// Gets the use in <paramref name="scope"/> of a member of <paramref name="type"/>: through the type itself if
        /// <paramref name="isStatic"/>, and otherwise on a value of it.
        /// </summary>
        public static UseSite Of(NamedType type, bool isStatic, Scope scope) => new(scope, isStatic || type.IsSuper ? null : type.Type) { IsThroughType = isStatic };

        /// <summary>
        /// Gets the use in <paramref name="scope"/> of a member of <paramref name="receiver"/>, or of a static one or one of
        /// the top level if that is <see langword="null"/>.
        /// </summary>
        public static UseSite Of(BoundExpression? receiver, Scope scope)
            => new(scope, receiver is BoundSelfExpression { SuperType: not null } ? null : receiver?.Type);

        /// <summary>Gets the same use of a member that needs no object if <paramref name="isStatic"/>.</summary>
        public UseSite ForMember(bool isStatic) => isStatic ? this with { Receiver = null } : this;
    }

    /// <summary>
    /// A member that some code cannot use.
    /// </summary>
    /// <param name="Declaring">The type that declares it.</param>
    /// <param name="Visibility">Its visibility as Silk writes it.</param>
    /// <param name="Member">The member itself, or <see langword="null"/> if it is one of .NET.</param>
    private sealed record HiddenMember(TypeSymbol Declaring, string Visibility, Symbol? Member)
    {
        /// <summary>Gets where the program declares it, or <see langword="null"/> if it does not.</summary>
        public TextSpan? DeclaredAt => Member is DeclaredTypeSymbol type ? type.Declaration.Name.Span : Member is ValueSymbol value ? DeclaredAtOf(value) : null;
    }
}
