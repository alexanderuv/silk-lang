using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members to which a .NET interface gives a body that settles their conflict with others, as an explicit implementation in
/// an interface of the program does (rules 4.10.6 and 10.5.4). No program can name such a body. A value of the .NET interface does
/// not have these members either.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether <paramref name="type"/> does not inherit <paramref name="member"/>, one of its interfaces, because it is
    /// implemented for that interface only: explicitly (see <see cref="FindExplicitImplementation"/>), or by a .NET interface
    /// that settles a conflict (see <see cref="FindSettlingInterface"/>).
    /// </summary>
    private bool IsOnlyInInterface(NamedTypeSymbol type, ValueSymbol member, bool includesOwn = true)
        => FindExplicitImplementation(type, member, includesOwn) is not null || FindSettlingInterface(type, member, includesOwn) is not null;

    /// <summary>
    /// Finds the .NET interface whose body runs for <paramref name="member"/>, one of an interface, in the objects of
    /// <paramref name="type"/>, if the interfaces of the type also have another member like it, or one of the other kind with its
    /// name. The body then settles the conflict of the two. Without another one, the member stays one of the type, and of its
    /// subclasses.
    /// </summary>
    /// <param name="type">The type, which has the interface.</param>
    /// <param name="member">The method or property.</param>
    /// <param name="includesOwn">Whether an implementation that <paramref name="type"/> declares itself counts.</param>
    /// <returns>
    /// The interface, the first if there are several, which is reported (see <see cref="CheckBodiesOfDotNet"/>), or
    /// <see langword="null"/> if there is none, or if a class implements the member.
    /// </returns>
    private NamedTypeSymbol? FindSettlingInterface(NamedTypeSymbol type, ValueSymbol member, bool includesOwn = true)
    {
        if (FindBodyBesideAnother(type, member) is not { } settling)
            return null;

        // A class cannot hide what it inherits from its base class (rule 4.9.4), nor an override of that.
        var shared = FindSharedMembers(member, type);
        var baseClass = SilkBaseClassOf(type);
        if (baseClass is not null && shared.Any(other => baseClass.AllInterfaces.Contains(other.ContainingType) && !IsOnlyInInterface(baseClass, other)))
            return null;

        var first = FindFirstWith(shared, type);
        return FindClassImplementations(type, shared, includesOwn).IsEmpty
            && !ComesBeforeDefault(type, first, member, shared, settling, MethodsOf(member))
            && !(first is DeclaredTypeSymbol declaring && shared.Any(other => InheritsRuntimeMatch(declaring, other)))
                ? settling
                : null;
    }

    /// <summary>
    /// Finds the .NET interface that gives <paramref name="member"/>, one of an interface, a body in the interfaces of
    /// <paramref name="type"/>, if these also have another member like it, or one of the other kind with its name. An
    /// indexer is like another with the same parameters, whatever their names are in .NET. For an interface of another assembly,
    /// that settles the conflict of the two: its values do not have the member. In a type of the program, a class can still
    /// implement it (see <see cref="FindSettlingInterface"/>).
    /// </summary>
    /// <returns>The interface, the first if there are several, or <see langword="null"/> if there is none.</returns>
    private NamedTypeSymbol? FindBodyBesideAnother(NamedTypeSymbol type, ValueSymbol member)
    {
        // Few types have such a body, and what comes after this check compares all their interface members.
        if (!InterfacesOf(type).Any(inherited => !UnnamedOverridesOf(type, inherited).IsEmpty))
            return null;

        NamedTypeSymbol? settling = null;
        foreach (var slot in SlotsOf(member))
        {
            if (FindInterfaceWithBody(type, slot) is not { } declaring)
                return null;
            settling ??= declaring;
        }

        if (settling is null)
            return null;

        var shared = FindSharedMembers(member, type);
        var others = member is MetadataIndexer
            ? InterfacesOf(type).SelectMany(IndexersOf)
            : InterfacesOf(type).SelectMany(PublicMembersOf).Where(other => other.Name == member.Name);
        return others.Any(other => (other is FunctionSymbol != member is FunctionSymbol || AreSameMember(other, member)) && !shared.Contains(other)) ? settling : null;
    }

    /// <summary>
    /// Gets the indexers that <paramref name="type"/>, an interface, declares. One of the program cannot declare any yet.
    /// </summary>
    private static IEnumerable<ValueSymbol> IndexersOf(NamedTypeSymbol type) => type is MetadataTypeSymbol dotNet ? dotNet.Indexers : [];

    /// <summary>
    /// Finds the first interface of <paramref name="type"/> that gives <paramref name="method"/>, a method or accessor of another
    /// one, a body which no program can name (see <see cref="OverridesInInterfacesOf"/>).
    /// </summary>
    private static NamedTypeSymbol? FindInterfaceWithBody(NamedTypeSymbol type, FunctionSymbol method)
        => method is MetadataMethod dotNet
            ? OverridesInInterfacesOf(type, dotNet).Find(other => !other.IsAbstract && HasUnnamedOverrides(type, other.Interface)).Interface
            : null;

    /// <summary>
    /// Gets whether the runtime would take <paramref name="own"/>, a virtual member of <paramref name="type"/> or of a base class,
    /// for one that <see cref="FindSettlingInterface"/> finds a body for.
    /// </summary>
    private bool IsTakenForSettled(DeclaredTypeSymbol type, ValueSymbol own)
        => type.AllInterfaces.SelectMany(PublicMembersOf)
            .Any(member => HasRuntimeMatch(own, member) && FindSettlingInterface(type, member) is not null);

    /// <summary>
    /// Gets whether the runtime would take a member that <paramref name="type"/> inherits for <paramref name="member"/>, although it
    /// does not fit, and not run the body of a .NET interface, which no bridge can call. Those that the type declares itself are
    /// reported there (see <see cref="ReportTakenForSettled"/>).
    /// </summary>
    private bool InheritsRuntimeMatch(DeclaredTypeSymbol type, ValueSymbol member)
        => MembersLike(type, member).Any(own => own.ContainingType != type
            && IsPublicInstanceMember(own)
            && IsTypeKnown(own)
            && MethodsToMatch(member, own).Any(static pair => pair.Implementation.IsVirtual)
            && HasRuntimeMatch(own, member));

    /// <summary>
    /// Gets whether <paramref name="own"/>, a member of a class, has a method or accessor with the .NET name and signature of one
    /// of <paramref name="member"/>, one of an interface. The runtime does not tell a method from an accessor (rule 4.10.7).
    /// </summary>
    private bool HasRuntimeMatch(ValueSymbol own, ValueSymbol member)
        => MethodsOf(own).Any(method => MethodsOf(member).Any(slot => slot.Name == method.Name && HasRuntimeSignatureOf(method, slot)));

    /// <summary>
    /// Reports the use at <paramref name="span"/>, in <paramref name="scope"/>, of <paramref name="member"/> on a type that has it
    /// only through its interface, because <paramref name="settling"/> gives it a body (see <see cref="FindSettlingInterface"/>).
    /// The member is used on <paramref name="receiver"/> (see <see cref="SuggestedCast"/>).
    /// </summary>
    private void ReportSettledMember(NamedTypeSymbol settling, ValueSymbol member, bool isSuper, BoundExpression? receiver, TextSpan span, Scope scope)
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
            member is MetadataIndexer indexer ? indexer.NameWith(@interface) : $"{@interface}.{member.Name}",
            @interface,
            SuggestedCast(member.ContainingType!, receiver, scope));
    }

    /// <summary>
    /// Reports the subscript at <paramref name="span"/>, in <paramref name="scope"/>, on a value of <paramref name="type"/> as
    /// <see cref="ReportSettledMember"/> does, if the type is an interface of another assembly that has an indexer only through
    /// an interface that it extends. The value is <paramref name="receiver"/> (see <see cref="SuggestedCast"/>).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportSettledIndexer(MetadataTypeSymbol type, BoundExpression? receiver, TextSpan span, Scope scope)
    {
        if (!type.IsInterface)
            return false;

        foreach (var indexer in type.AllInterfaces.SelectMany(IndexersOf))
        {
            if (FindBodyBesideAnother(type, indexer) is not { } settling)
                continue;

            ReportSettledMember(settling, indexer, isSuper: false, receiver, span, scope);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Reports <paramref name="member"/>, one of the class or struct <paramref name="type"/>, if it does not implement one of
    /// <paramref name="again"/> (see <see cref="FindMembersToImplementAgain"/>), but the runtime would take a method or accessor
    /// of it for one with a body from a .NET interface, which no bridge can call. That one has the same type, but also a setter,
    /// or Silk cannot declare it (rule 10.5.4). In an interface, the runtime takes nothing by its name.
    /// </summary>
    private void ReportTakenForSettled(ValueSymbol member, DeclaredTypeSymbol type, ImmutableArray<ImmutableArray<ValueSymbol>> again)
    {
        if (type is InterfaceSymbol || again.FirstOrDefault(shared => shared.Any(IsTaken)) is not { IsDefault: false } taken)
            return;

        var span = DeclaredAtOf(member)!.Value;
        if (ReportUndeclarableDefault(member, taken, span, type))
            return;

        var other = taken.FirstOrDefault(hidden => !Fits(member, hidden)) ?? taken[0];
        if (HasSetter(other))
            _diagnostics.Report(DiagnosticDescriptors.Binder.OverrideWithoutSetter, span, NotesAt(other, type), member.Name, OwnerNameOf(other, type));
        else
            CheckOverrideType(member, TypeOf(member), other, _diagnostics);

        // One that is not virtual is no match for the runtime. It is still reported beside a member that Silk cannot declare,
        // because it looks like an implementation.
        bool IsTaken(ValueSymbol hidden)
            => FindSettlingInterface(type, hidden) is not null
                && MethodsToMatch(hidden, member).Any(pair => HasRuntimeSignatureOf(pair.Implementation, pair.Member)
                    && (DeclarationObstacleOf(hidden) is not null || pair.Implementation.IsVirtual && IsMatchedIn(hidden.ContainingType!)));

        // The runtime keeps what it found in the base class, unless the class lists the interface or the base class is abstract.
        bool IsMatchedIn(NamedTypeSymbol @interface)
            => type.ReimplementedInterfaces.Any(listed => listed == @interface || listed.AllInterfaces.Contains(@interface))
                || type is ClassSymbol { HasAbstractBaseClass: true };
    }
}
