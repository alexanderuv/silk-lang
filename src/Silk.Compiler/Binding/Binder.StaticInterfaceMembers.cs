using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

/// <summary>
/// The static members and nested types of .NET interfaces that an interface of the program has too, because it extends them. A
/// class or struct does not have those of its interfaces.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds which of the .NET interfaces that <paramref name="type"/> extends the static member <paramref name="name"/> is
    /// one of, for an interface of the program that does not declare the name itself. Where one has a method and another a
    /// property, it is the property, because a call finds the method itself (see <see cref="StaticMethodsOfInterfaces"/>).
    /// </summary>
    /// <returns>The interface, or <see langword="null"/> if there is none or if <paramref name="type"/> is any other type.</returns>
    private MetadataTypeSymbol? FindInterfaceWithStatic(NamedType type, string name, UseSite site)
    {
        if (type.Type is not InterfaceSymbol extending)
            return null;

        return StaticValuesOf(extending.AllInterfaces, name, site.Scope) is [var value, ..]
            ? value.DeclaringType
            : StaticMethodsOfInterfaces(extending, name, site.Scope).FirstOrDefault()?.DeclaringType;
    }

    /// <summary>
    /// Gets the static properties, fields and constants <paramref name="name"/> of <paramref name="interfaces"/> that the code
    /// in <paramref name="scope"/> can use, without those that a member of an interface which extends theirs hides. Those that
    /// no program can use are there only if there is no other.
    /// </summary>
    private List<MetadataValueMember> StaticValuesOf(IEnumerable<NamedTypeSymbol> interfaces, string name, Scope scope)
    {
        List<MetadataValueMember> values =
        [
            .. InterfacesWith(interfaces, name, scope)
                .Where(type => type.FindOtherMember(name) is { IsPublic: true, Kind: MetadataMemberKind.PropertyOrField })
                .Select(type => type.FindValueMember(name))
                .OfType<MetadataValueMember>()
                .Where(static value => value.IsStatic),
        ];
        return values.FindAll(static value => value.Obstacle is null) is { Count: > 0 } usable ? usable : values;
    }

    /// <summary>
    /// Gets the .NET ones of <paramref name="interfaces"/> that declare a public member <paramref name="name"/> which no member
    /// of an interface that extends theirs hides. As in C#, a member of any kind hides one of another kind, but not a method that
    /// only overrides others.
    /// </summary>
    private static IEnumerable<MetadataTypeSymbol> InterfacesWith(IEnumerable<NamedTypeSymbol> interfaces, string name, Scope scope)
    {
        List<NamedTypeSymbol> declaring = [.. interfaces.Where(Declares)];
        return declaring.Where(type => !declaring.Exists(other => other.AllInterfaces.Contains(type))).OfType<MetadataTypeSymbol>();

        bool Declares(NamedTypeSymbol type)
            => type is MetadataTypeSymbol dotNet
                ? (dotNet.FindOtherMember(name) is { IsPublic: true } || dotNet.Methods.Any(method => method.IsNamed(name) && method.Implemented.IsEmpty)) && IsVisible(dotNet, scope)
                : ((DeclaredTypeSymbol)type).FindProperty(name) is { } property && IsVisible(property, new UseSite(scope, Receiver: null));
    }

    /// <summary>
    /// Gets the types <paramref name="name"/> that <paramref name="type"/>, an interface, has as nested types, without generic
    /// ones: its own, if it is one of .NET, and those of the .NET interfaces that it extends.
    /// </summary>
    private IEnumerable<NamedType> NestedTypesOfInterface(NamedType type, string name, Scope scope)
        => InterfacesWith(DotNetInterfacesOf(type, name), name, scope)
            .Where(declaring => declaring.FindOtherMember(name) is { Kind: MetadataMemberKind.NestedType })
            .Select(declaring => NamedTypeOf(declaring.FindNestedType(name)!));

    /// <summary>
    /// Finds the public generic type <paramref name="name"/> that <paramref name="outer"/>, a .NET type, declares or inherits
    /// and that no other member hides.
    /// </summary>
    private MetadataTypeSymbol? FindGenericNestedType(NamedType outer, string name, Scope scope)
        => outer.Definition is not { } definition ? null
            : definition.IsInterface
            ? InterfacesWith(DotNetInterfacesOf(outer, name, withGeneric: true), name, scope)
                .Select(declaring => declaring.FindGenericNestedType(name))
                .FirstOrDefault(static generic => generic is not null)
            : FindMember(outer, name) is
                { IsUsable: true, Declaring: var declaring, Member.Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType }
                ? declaring.FindGenericNestedType(name)
                : null;

    /// <summary>
    /// Gets the .NET interfaces that <paramref name="type"/>, an interface, is or extends, without those that only override a
    /// property <paramref name="name"/> or, unless <paramref name="withGeneric"/>, have only a generic type of the name, neither
    /// of which hides a nested type.
    /// </summary>
    private IEnumerable<MetadataTypeSymbol> DotNetInterfacesOf(NamedType type, string name, bool withGeneric = false)
        => (type.Type is InterfaceSymbol extending ? InterfacesExtendedBy(extending) : type.Definition!.ExtendedInterfaces.Prepend(type.Definition))
            .OfType<MetadataTypeSymbol>()
            .Where(declaring => (withGeneric || declaring.FindOtherMember(name) is not { Kind: MetadataMemberKind.GenericNestedType })
                && declaring.FindValueMember(name) is not { Implemented.IsEmpty: false });

    /// <summary>
    /// Reports the use at <paramref name="span"/> of <paramref name="nested"/>, a type nested in <paramref name="outer"/>, if
    /// it can mean another one as well (see <see cref="FindAmbiguousNestedType"/>).
    /// </summary>
    /// <returns>Whether there is another one.</returns>
    private bool ReportAmbiguousNestedType(NamedType outer, NamedType nested, TextSpan span, Scope scope, BindingContext? expression = null, bool isImport = false)
    {
        if (FindAmbiguousNestedType(outer, nested, scope, isTypeName: expression is null) is not { } other)
            return false;

        ReportAmbiguousNestedType(nested, other, span, scope, expression, isImport);
        return true;
    }

    /// <summary>
    /// Reports that the name of <paramref name="nested"/>, a type nested in an interface, can also mean a type or member of
    /// <paramref name="other"/>, which is not related to that interface.
    /// </summary>
    private void ReportAmbiguousNestedType(NamedType nested, MetadataTypeSymbol other, TextSpan span, Scope scope, BindingContext? expression = null, bool isImport = false)
        // An import takes only the full name.
        => ReportAmbiguousStatic(
            nested.Definition!.Name, span, nested.Definition.DeclaringType!, other, type => isImport ? type.FullName : FindNameIn(type.SilkType, scope, expression));

    /// <summary>
    /// Reports that <paramref name="name"/>, used at <paramref name="span"/>, can mean a member or type of <paramref name="first"/> or of
    /// <paramref name="second"/>. <paramref name="findName"/> finds the name that leads to each of them there.
    /// </summary>
    private void ReportAmbiguousStatic(string name, TextSpan span, MetadataTypeSymbol first, MetadataTypeSymbol second, Func<MetadataTypeSymbol, string?> findName)
    {
        var (firstName, secondName) = (findName(first), findName(second));
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.AmbiguousStaticMember,
            span,
            name,
            TokenSpelling.InCode(firstName ?? first.FullName),
            TokenSpelling.InCode(secondName ?? second.FullName),
            firstName is null || secondName is null ? "" : "; use it through one of these interfaces");
    }

    /// <summary>
    /// Finds the interface from which <paramref name="outer"/>, if it is an interface too, has another type with the name of
    /// <paramref name="nested"/>, a type nested in it, or, unless <paramref name="isTypeName"/> says that only a type can be
    /// meant, a static member other than a method. The two come from unrelated interfaces.
    /// </summary>
    private MetadataTypeSymbol? FindAmbiguousNestedType(NamedType outer, NamedType? nested, Scope scope, bool isTypeName)
        => outer.Type.IsInterface && nested?.Definition is { DeclaringType: { } declaring, Name: var name }
            ? InterfacesWith(DotNetInterfacesOf(outer, name), name, scope).FirstOrDefault(
                type => type != declaring && type.FindOtherMember(name) is { IsPublic: true, IsStatic: true, Kind: var kind } && (!isTypeName || kind == MetadataMemberKind.NestedType))
            : null;

    /// <summary>
    /// Gets the static methods <paramref name="name"/> of the .NET interfaces that <paramref name="type"/> extends and that the
    /// code in <paramref name="scope"/> can use. One that another hides, also one that is not static, has that among its
    /// <see cref="MetadataFunction.Hiders"/>.
    /// </summary>
    private static IEnumerable<MetadataMethod> StaticMethodsOfInterfaces(InterfaceSymbol type, string name, Scope scope)
    {
        ImmutableArray<MetadataTypeSymbol> extended = [.. type.AllInterfaces.OfType<MetadataTypeSymbol>().Where(inherited => IsVisible(inherited, scope))];
        return new LookupLevels([[], extended], TypeArguments: [], Missing: null)
            .FindMembers(declaring => declaring.Methods.Where(method => method.IsNamed(name)))[LookupLevels.ExtendedInterfaces]
            .Where(static method => method.IsStatic);
    }

    /// <summary>
    /// Gets whether a use of <paramref name="value"/>, one that <paramref name="type"/> declares or inherits, does not mean it
    /// because it is static and the type is an interface of another assembly: another one of its interfaces hides it, or no
    /// program can use it and another one has a static member of the name that can be used (see <see cref="StaticValuesOf"/>).
    /// </summary>
    private bool IsPassedOverStatic(MetadataTypeSymbol type, MetadataValueMember? value, Scope scope)
        => type.IsInterface
            && value is { IsStatic: true }
            && value.DeclaringType != type
            && !StaticValuesOf(type.AllInterfaces.Prepend(type), value.Name, scope).Contains(value);

    /// <summary>
    /// Gets whether <paramref name="type"/> is an interface that does not have <paramref name="member"/>, one of the interfaces
    /// that it extends, because a member of a .NET interface between the two hides it: a static one or a type, or a method or
    /// event if it is a property. A class or struct still has it, and <c>super</c> still runs it, since an explicit
    /// override may need it.
    /// </summary>
    private bool IsHiddenInDotNet(NamedTypeSymbol type, ValueSymbol member)
    {
        return type.IsInterface
            && member.ContainingType is MetadataTypeSymbol { IsInterface: true } declaring
            && type.AllInterfaces.Prepend(type).OfType<MetadataTypeSymbol>().Any(other => other.AllInterfaces.Contains(declaring) && CanUse(type, other) && Hides(other));

        bool Hides(MetadataTypeSymbol hiding) => member is FunctionSymbol
            ? hiding.Methods.Any(method => method.IsNamed(member.Name) && method.IsStatic && AreSameMember(method, member))
            : hiding.Methods.Any(method => method.IsNamed(member.Name) && method.Implemented.IsEmpty)
                || hiding.FindOtherMember(member.Name) is { IsPublic: true } and ({ IsStatic: true } or { Kind: MetadataMemberKind.Event });
    }

    /// <summary>
    /// Finds the static member that <paramref name="type"/> inherits, if it is an interface, and that <paramref name="member"/>,
    /// one that it declares, would hide.
    /// </summary>
    private ValueSymbol? FindStaticHiddenBy(DeclaredTypeSymbol type, Symbol member)
    {
        if (type is not InterfaceSymbol extending)
            return null;

        var scope = _types.MembersOf(type);
        return StaticValuesOf(type.AllInterfaces, member.Name, scope) is [var value, ..]
            ? value
            : StaticMethodsOfInterfaces(extending, member.Name, scope)
                .FirstOrDefault(hidden => hidden.Hiders.IsEmpty && (member is not FunctionSymbol method || MemberSignatures.AreSame(hidden, method, LevelsOf(type))));
    }

    /// <summary>
    /// Reports the use at <paramref name="span"/> of <paramref name="member"/>, a static property, field or constant that
    /// <paramref name="type"/> has from an interface, if it also has another one from an unrelated interface.
    /// </summary>
    /// <returns>Whether there is another one.</returns>
    private bool ReportAmbiguousStaticMember(NamedTypeSymbol type, MetadataValueMember member, TextSpan span, BindingContext context)
    {
        if (FindAmbiguousStaticMember(type, member, context.Scope) is not { } other)
            return false;

        ReportAmbiguousStatic(member.Name, span, member.DeclaringType, other.DeclaringType, declaring => FindNameIn(declaring.SilkType, context.Scope, context));
        return true;
    }

    /// <summary>
    /// Finds the static member that a use of <paramref name="member"/> in <paramref name="type"/> can mean as well (see
    /// <see cref="ReportAmbiguousStaticMember"/>), or returns <see langword="null"/> if there is none.
    /// </summary>
    private MetadataValueMember? FindAmbiguousStaticMember(NamedTypeSymbol type, MetadataValueMember member, Scope scope)
        => type.IsInterface ? StaticValuesOf(type.AllInterfaces.Prepend(type), member.Name, scope).Find(value => value != member) : null;
}
