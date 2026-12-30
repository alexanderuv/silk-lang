using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

/// <summary>
/// What is reported because of the <see cref="VisibilityRules"/>: the members that code cannot use, and the types that a declaration
/// may not show. It also finds the types that the assembly must show although the program hides them.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds the interfaces that a class or struct lists although they are less visible than itself, the types that their
    /// overrides show, and the types around them. The subclasses of a class list the interfaces again in .NET, calls of its
    /// methods use their default values, and calls on <c>super</c> run their overrides (see
    /// <see cref="DeclaredTypeSymbol.IsNeededInAssembly"/>).
    /// </summary>
    private void FindTypesNeededInAssembly()
    {
        foreach (var type in _types.InOrder.Where(static type => type is not InterfaceSymbol))
        {
            var hidden = type.AllInterfaces.OfType<InterfaceSymbol>().SelectMany(static inherited => ShownByOverrides(inherited).Prepend(inherited));
            foreach (var around in hidden.SelectMany(static shown => shown.SelfAndTypesAround))
                around.IsNeededInAssembly |= !IsLimitedBy(around.Visibility, around.DeclaringType, type.Visibility, type.DeclaringType);
        }

        // The parameters have the types of those of the overridden member.
        static IEnumerable<DeclaredTypeSymbol> ShownByOverrides(InterfaceSymbol type)
            => type.Methods.Where(static method => method.IsOverrideInInterface).Select(static method => method.ReturnType)
                .Concat(type.Properties.Where(static property => !property.Implemented.IsEmpty).Select(static property => property.Type))
                .Select(static type => type.WithoutArrays)
                .OfType<DeclaredTypeSymbol>();
    }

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
    /// Gets the error that the code at <paramref name="site"/> cannot use the member <paramref name="name"/>, named at
    /// <paramref name="span"/>, which <paramref name="member"/> describes.
    /// </summary>
    private static Diagnostic InaccessibleError(TextSpan span, string name, HiddenMember member, UseSite site)
    {
        if (FindClassOfReceiver(member, site) is not { } needed)
            return new(DiagnosticDescriptors.Binder.InaccessibleMember, span, notes: [], name, member.Visibility);

        var (declaring, @class) = TypeNames.Of(member.Declaring, needed);
        return new(DiagnosticDescriptors.Binder.ProtectedMemberOfOtherReceiver, span, notes: [], declaring, name, @class);
    }

    private void ReportInaccessible(TextSpan span, string name, Visibility visibility)
        => _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, span, name, visibility.Keyword);
}
