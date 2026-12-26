using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The static members of .NET interfaces that an interface of the program has too, because it extends them. A class or struct
/// does not have those of its interfaces (rules 4.10.3 and 5.5.11).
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
    /// no program can use are there only if there is no other (rule 10.4.3).
    /// </summary>
    private List<MetadataValueMember> StaticValuesOf(IEnumerable<NamedTypeSymbol> interfaces, string name, Scope scope)
    {
        List<NamedTypeSymbol> declaring = [.. interfaces.Where(DeclaresOtherMember)];
        List<MetadataValueMember> values =
        [
            .. declaring
                .Where(type => !declaring.Exists(other => other.AllInterfaces.Contains(type)))
                .OfType<MetadataTypeSymbol>()
                .Where(type => type.FindOtherMember(name)!.Kind == MetadataMemberKind.PropertyOrField)
                .Select(type => type.FindValueMember(name))
                .OfType<MetadataValueMember>()
                .Where(static value => value.IsStatic),
        ];
        return values.FindAll(static value => value.Obstacle is null) is { Count: > 0 } usable ? usable : values;

        // A method hides no static property, as between the interfaces of another assembly.
        bool DeclaresOtherMember(NamedTypeSymbol type)
            => type is MetadataTypeSymbol dotNet
                ? dotNet.FindOtherMember(name) is { IsPublic: true } && IsVisible(dotNet, scope)
                : ((DeclaredTypeSymbol)type).FindProperty(name) is { } property && IsVisible(property, new UseSite(scope, Receiver: null));
    }

    /// <summary>
    /// Gets the static methods <paramref name="name"/> of the .NET interfaces that <paramref name="type"/> extends and that the
    /// code in <paramref name="scope"/> can use. One that another hides, also one that is not static, has that among its
    /// <see cref="MetadataFunction.Hiders"/> (rule 4.17.6).
    /// </summary>
    private static IEnumerable<MetadataMethod> StaticMethodsOfInterfaces(InterfaceSymbol type, string name, Scope scope)
    {
        ImmutableArray<MetadataTypeSymbol> extended = [.. type.AllInterfaces.OfType<MetadataTypeSymbol>().Where(inherited => IsVisible(inherited, scope))];
        return new LookupLevels([[], extended], TypeArguments: [], Missing: null)
            .FindMembers(declaring => declaring.Methods.Where(method => IsNamed(method, name)))[LookupLevels.ExtendedInterfaces]
            .Where(IsStatic);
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
    /// Reports the use at <paramref name="span"/> of <paramref name="member"/>, a static property, field or constant that
    /// <paramref name="type"/> has from an interface, if it also has another one from an unrelated interface.
    /// </summary>
    /// <returns>Whether there is another one.</returns>
    private bool ReportAmbiguousStaticMember(NamedTypeSymbol type, MetadataValueMember member, TextSpan span, Scope scope)
    {
        if (FindAmbiguousStaticMember(type, member, scope) is not { } other)
            return false;

        var (first, second) = TypeNames.Of(member.DeclaringType.SilkType, other.DeclaringType.SilkType);
        _diagnostics.Report(DiagnosticDescriptors.Binder.AmbiguousStaticMember, span, member.Name, first, second);
        return true;
    }

    /// <summary>
    /// Finds the static member that a use of <paramref name="member"/> in <paramref name="type"/> can mean as well (see
    /// <see cref="ReportAmbiguousStaticMember"/>), or returns <see langword="null"/> if there is none.
    /// </summary>
    private MetadataValueMember? FindAmbiguousStaticMember(NamedTypeSymbol type, MetadataValueMember member, Scope scope)
        => type.IsInterface ? StaticValuesOf(type.AllInterfaces.Prepend(type), member.Name, scope).Find(value => value != member) : null;
}
