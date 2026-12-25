using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members to which a .NET interface gives a body that settles their conflict with others, as an explicit implementation in
/// an interface of the program does (rules 4.10.6 and 10.5.4). No program can name such a body.
/// </summary>
internal sealed partial class Binder
{
    // The members that are like one with such a body which Silk cannot declare, with that one and their type. Their types tell
    // whether the runtime would take them for it.
    private readonly List<(ValueSymbol Member, ValueSymbol Undeclarable, DeclaredTypeSymbol Type)> _membersBesideUndeclarable = [];

    /// <summary>
    /// Gets whether <paramref name="type"/> does not inherit <paramref name="member"/>, one of its interfaces, because it is
    /// implemented for that interface only: explicitly (see <see cref="FindExplicitImplementation"/>), or by a .NET interface
    /// that settles a conflict (see <see cref="FindSettlingInterface"/>).
    /// </summary>
    private bool IsOnlyInInterface(DeclaredTypeSymbol type, ValueSymbol member, bool includesOwn = true)
        => FindExplicitImplementation(type, member, includesOwn) is not null || FindSettlingInterface(type, member, includesOwn) is not null;

    /// <summary>
    /// Finds the .NET interface whose body runs for <paramref name="member"/>, one of an interface, in the objects of
    /// <paramref name="type"/>, if the type also has another member like it. The body then settles the conflict of the two.
    /// Without another one, the member stays one of the type.
    /// </summary>
    /// <param name="type">The type, which has the interface.</param>
    /// <param name="member">The method or property.</param>
    /// <param name="includesOwn">Whether an implementation that <paramref name="type"/> declares itself counts.</param>
    /// <returns>
    /// The interface, the first if there are several, which is reported (see <see cref="CheckBodiesOfDotNet"/>), or
    /// <see langword="null"/> if there is none, or if a class implements the member.
    /// </returns>
    private NamedTypeSymbol? FindSettlingInterface(DeclaredTypeSymbol type, ValueSymbol member, bool includesOwn = true)
    {
        // Few types have such a body, and what comes after this check compares all their interface members.
        if (!InterfacesOfDotNetBase(type).Concat(type.AllInterfaces).Any(inherited => !UnnamedOverridesOf(type, inherited).IsEmpty))
            return null;

        NamedTypeSymbol? settling = null;
        foreach (var slot in MethodsOf(member).SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method)))
        {
            if (FindInterfaceWithBody(type, slot) is not { } declaring)
                return null;
            settling ??= declaring;
        }

        var shared = FindSharedMembers(member, type);
        var others = InterfacesOfDotNetBase(type).Union(type.AllInterfaces)
            .SelectMany(PublicMembersOf)
            .Where(other => other.Name == member.Name && AreSameMember(other, member) && !shared.Contains(other));
        if (settling is null || !others.Any())
            return null;

        var (implementation, first) = FindClassImplementation(type, member, shared, includesOwn);
        return implementation is not null || ComesBeforeDefault(first, member, settling, MethodsOf(member)) ? null : settling;
    }

    /// <summary>
    /// Gets whether <paramref name="member"/>, one of an interface that is a property if <paramref name="other"/> is a method,
    /// or the reverse, has a body from a .NET interface, and <paramref name="type"/> also has an interface member that
    /// <paramref name="other"/>, one of its own, implements. The two are then unrelated.
    /// </summary>
    private bool IsSettledBeside(DeclaredTypeSymbol type, ValueSymbol member, Symbol other)
        => other is ValueSymbol own
            && ImplementedBy(own).Any()
            && MethodsOf(member).All(method => FindInterfaceWithBody(type, method) is not null);

    /// <summary>
    /// Finds the first interface of <paramref name="type"/> that gives <paramref name="method"/>, a method or accessor of another
    /// one, a body which no program can name (see <see cref="OverridesInInterfacesOf"/>).
    /// </summary>
    private static NamedTypeSymbol? FindInterfaceWithBody(DeclaredTypeSymbol type, FunctionSymbol method)
        => method is MetadataMethod dotNet
            ? OverridesInInterfacesOf(type, dotNet).Find(other => !other.IsAbstract && HasUnnamedOverrides(type, other.Interface)).Interface
            : null;

    /// <summary>
    /// Reports the use at <paramref name="span"/>, in <paramref name="scope"/>, of <paramref name="member"/> on a type that has it
    /// only through its interface, because <paramref name="settling"/> gives it a body (see <see cref="FindSettlingInterface"/>).
    /// </summary>
    private void ReportSettledMember(NamedTypeSymbol settling, ValueSymbol member, bool isSuper, TextSpan span, Scope scope)
    {
        if (isSuper)
        {
            ReportUnsupported(span, "Using a member on 'super' that a .NET type implements explicitly");
            return;
        }

        var names = new TypeNames([settling, OwnerOf(member)]);
        var @interface = names.Of(OwnerOf(member));
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.ExplicitMemberUsedOnType,
            span,
            NotesAt(DeclaredAtOf(member), @interface, member.Name),
            names.Of(settling),
            $"{@interface}.{member.Name}",
            @interface,
            TokenSpelling.InCode(NameIn(member.ContainingType!, scope)));
    }

    /// <summary>
    /// Reports the members that the runtime would take for one that has a body from a .NET interface and that Silk cannot
    /// declare (rule 10.5.4), once the types of all are known. Any other leaves the body as it is.
    /// </summary>
    private void CheckMembersBesideUndeclarable()
    {
        foreach (var (member, undeclarable, type) in _membersBesideUndeclarable.Where(beside => !_failedOverrides.Contains(beside.Member)))
        {
            if (MethodsToMatch(undeclarable, member).Any(pair => HasRuntimeSignatureOf(pair.Implementation, pair.Member)))
                ReportUndeclarableDefault(undeclarable, [undeclarable], DeclaredAtOf(member)!.Value, type);
        }
    }
}
