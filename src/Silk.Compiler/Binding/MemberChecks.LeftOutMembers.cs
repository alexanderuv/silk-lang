using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members of its interfaces that an abstract class leaves to its subclasses, with an <c>abstract override</c> for each, as in C#. The
/// compiler adds it if all declarations of the member agree, and otherwise the program has to.
/// </summary>
internal sealed partial class MemberChecks
{
    private const string OnlyOneHasABody = "don't both have a body";

    // The abstract classes that have a member with an inferred type beside one like it in an interface, each with those members. Base
    // classes come first.
    private readonly OrderedDictionary<ClassSymbol, List<MemberSymbol>> _inferredBesideLeftOut = [];

    /// <summary>
    /// Reports the members left out whose declarations disagree with one that has an inferred type, once that can be inferred. One that
    /// agrees implements the member.
    /// </summary>
    public void CheckLeftOutBesideInferred()
    {
        foreach (var (type, members) in _inferredBesideLeftOut)
        {
            members.ForEach(member => memberTypes.TypeOf(member));
            DeclareLeftOutMembers(type);
        }
    }

    /// <summary>
    /// Adds the members that <paramref name="type"/>, an abstract class, leaves out, or reports those that it can't have. Its own members
    /// and those of its base classes are known.
    /// </summary>
    private void DeclareLeftOutMembers(ClassSymbol type)
    {
        List<MemberSymbol> inferred = [.. inheritedMembers.InterfaceMembersOf(type).SelectMany(member => inheritedMembers.MembersLike(type, member)).Where(static own => !own.IsTypeKnown)];
        if (inferred is not [])
            _inferredBesideLeftOut.TryAdd(type, inferred);

        ImmutableArray<MemberSymbol> leftOut = [.. inheritedMembers.InterfaceMembersOf(type).Where(member => IsLeftOut(type, member))];
        HashSet<MemberSymbol> done = [];
        HashSet<(TypeSymbol Owner, string Name)> inTheWay = [];
        foreach (var member in leftOut)
        {
            if (done.Contains(member))
                continue;

            var declarations = FindDeclarationsOf(type, member);
            done.UnionWith(declarations);
            if (FindInTheWay(type, member) is { } other)
            {
                // Overloads and the two accessors of a property can be in the way of the same member, which is one mistake.
                if (inTheWay.Add((other.Owner, other.Symbol?.Name ?? member.Name)) && inTheWay.Add((member.Owner, member.Name)))
                    ReportLeftOut(type, member, other, "can't both be members of the class", AdviceToImplementExplicitly(type, member, "it"));
                unknown.Add(type, member.Name);
            }
            else if (!ReportDisagreement(type, member, declarations) && CanDeclare(type, member))
            {
                AddLeftOut(type, member, declarations);
            }
        }
    }

    /// <summary>Gets whether <paramref name="type"/> runs nothing for <paramref name="member"/>, one of its interfaces.</summary>
    private bool IsLeftOut(ClassSymbol type, MemberSymbol member)
        => member.DeclarationObstacle is null
            && member.IsTypeKnown
            && !unknown.IsUnchecked(type, member.Name)
            && !unknown.IsInConflict(type, member)
            && !inheritedMembers.IsReportedInBaseClass(type, member)
            && RunningMembers.FindDefault(type, member) is null
            && inheritedMembers.FindExplicitImplementation(type, member) is null
            // One that the class declares itself is checked where it is.
            && inheritedMembers.MembersLike(type, member).All(own => own.IsTypeKnown && own.ContainingType != type)
            && !inheritedMembers.IsImplementedByDotNet(type, member)
            && !(inheritedMembers.FindMemberLike(type, member, kept: []) is { } own && inheritedMembers.CanImplement(own, member));

    /// <summary>
    /// Finds the interface members that one of <paramref name="type"/> for <paramref name="member"/> would implement, also those that an
    /// interface implements explicitly.
    /// </summary>
    private ImmutableArray<MemberSymbol> FindDeclarationsOf(ClassSymbol type, MemberSymbol member)
        =>
        [
            .. inheritedMembers.InterfaceMembersLike(member, type)
                .Union(inheritedMembers.FindMembersToImplementAgain(member, type)
                    .Where(shared => shared.All(hidden => !hidden.IsTypeKnown || comparison.CanHaveOneImplementation(member, hidden)))
                    .SelectMany(static shared => shared)),
        ];

    /// <summary>
    /// Finds what keeps <paramref name="type"/> and its subclasses from having a member for <paramref name="member"/>, one of an interface:
    /// something else with its name, or an abstract member that needs the same method in .NET. That can be one of an interface too.
    /// </summary>
    private (TypeSymbol Owner, Symbol? Symbol)? FindInTheWay(ClassSymbol type, MemberSymbol member)
    {
        if (FindInBaseClass(member, type) is null && inheritedMembers.FindMemberHiddenBy(type, member) is var (declaring, hidden, _))
            return (declaring, hidden);

        var other = MembersWithTheAccessorOf(type, member).FirstOrDefault(other => other.IsAbstract && other.ContainingType != type)
            ?? inheritedMembers.InterfaceMembersOf(type).FirstOrDefault(other => HaveSameAccessor(member, other)
                && !inheritedMembers.HasMemberLike(type, other)
                && inheritedMembers.FindExplicitImplementation(type, other) is not { ContainingType.IsInterface: false });
        return other is null ? null : (other.Owner, other);
    }

    /// <summary>
    /// Gets the public members of <paramref name="type"/> and its base classes, the closest for each name, that need the same method in .NET as
    /// <paramref name="member"/>, although only one of the two is a method.
    /// </summary>
    private IEnumerable<MemberSymbol> MembersWithTheAccessorOf(ClassSymbol type, MemberSymbol member)
    {
        IEnumerable<MemberSymbol?> named = member is not FunctionSymbol
            ? member.Methods.SelectMany(accessor => type.Methods.Where(own => own.Name == accessor.Name).Concat(inheritedMembers.InheritedMethodsOf(type, accessor.Name)))
            : member.Name is ['g' or 's', 'e', 't', '_', .. var property] ? membersOfTypes.InheritedPropertiesOf(type, property).Prepend(type.FindProperty(property))
            : [];
        return named.OfType<MemberSymbol>().Where(other => other.IsPublicInstance && HaveSameAccessor(member, other)).DistinctBy(static other => other.Name);
    }

    /// <summary>
    /// Gets whether one of the two is a method, and has the name and parameters of an accessor of the other. A type can't have both.
    /// </summary>
    private static bool HaveSameAccessor(MemberSymbol first, MemberSymbol second)
        => first is FunctionSymbol != second is FunctionSymbol
            && first.Methods.Any(method => second.Methods.Any(other => method.Name == other.Name
                && (!first.IsTypeKnown || !second.IsTypeKnown || MemberSignatures.HaveSameParameters(method, other))));

    /// <summary>
    /// Reports that <paramref name="declarations"/>, those of <paramref name="member"/> in the interfaces of <paramref name="type"/>, disagree
    /// with each other or with the member of a base class. One that another overrides doesn't count.
    /// </summary>
    /// <returns>Whether they disagree.</returns>
    private bool ReportDisagreement(ClassSymbol type, MemberSymbol member, ImmutableArray<MemberSymbol> declarations)
    {
        var closest = declarations.RemoveAll(declaration => declarations.Any(other => other.Implemented.Contains(declaration)));
        var ofBase = FindInBaseClass(member, type);
        if (ofBase is { IsPublicInstance: true })
            closest = closest.Insert(0, ofBase);
        var first = closest[0];
        if (closest.Select(other => (Other: other, Reason: FindDisagreement(type, first, other))).FirstOrDefault(static pair => pair.Reason is not null) is not (var second, { } reason))
            return false;

        var advice = CanBeOne(type, ofBase, closest, declarations) ? "declare it 'abstract override' or implement it"
            : first.ContainingType is { IsInterface: true } ? AdviceToImplementExplicitly(type, first, "each")
            : AdviceToImplementExplicitly(type, second, "it");
        if (reason == OnlyOneHasABody)
            (first, second) = (BodyFor(type, first) ?? first, BodyFor(type, second) ?? second);
        ReportLeftOut(type, first, (second.Owner, second), reason, advice);
        return true;
    }

    /// <summary>Gets what has the body that <paramref name="type"/> has for <paramref name="member"/>, which can be an explicit implementation.</summary>
    private static MemberSymbol? BodyFor(ClassSymbol type, MemberSymbol member) => member.IsAbstract ? RunningMembers.FindDefault(type, member)?.Member : member;

    /// <summary>
    /// Finds in what two declarations of one member of <paramref name="type"/> disagree. The default values of parameters don't count:
    /// <see cref="CheckDefaultValues"/> reports them.
    /// </summary>
    private string? FindDisagreement(ClassSymbol type, MemberSymbol first, MemberSymbol second)
    {
        var ofBodies = HasBody(first) == HasBody(second) ? null : OnlyOneHasABody;
        if (!first.IsTypeKnown || !second.IsTypeKnown)
            return ofBodies;
        if (memberTypes.TypeOf(first) != memberTypes.TypeOf(second) || !ParametersOf(first).SequenceEqual(ParametersOf(second)))
            return "have different types";
        if (HasPublicSetter(first) != HasPublicSetter(second))
            return "don't both have a public setter";
        return NamesOf(first).SequenceEqual(NamesOf(second)) ? ofBodies : "name their parameters differently";

        bool HasBody(MemberSymbol member) => !member.IsAbstract || RunningMembers.FindDefault(type, member) is not null;

        static bool HasPublicSetter(MemberSymbol member) => member is ValueMemberSymbol { HasSetter: true, SetterVisibility: Visibility.Public };

        static IEnumerable<(TypeSymbol, ReferenceKind, bool)> ParametersOf(MemberSymbol member)
            => (member as FunctionSymbol)?.Parameters.Select(static parameter => (parameter.Type, parameter.ReferenceKind, parameter.IsVararg)) ?? [];

        static IEnumerable<string> NamesOf(MemberSymbol member) => (member as FunctionSymbol)?.Parameters.Select(static parameter => parameter.Name) ?? [];
    }

    /// <summary>Gets whether one member that <paramref name="type"/> declares can be for all of the declarations.</summary>
    /// <param name="type">The class.</param>
    /// <param name="ofBase">The member that it would override.</param>
    /// <param name="closest">That one and the declarations that no other overrides.</param>
    /// <param name="declarations">All of the interfaces.</param>
    private bool CanBeOne(ClassSymbol type, MemberSymbol? ofBase, ImmutableArray<MemberSymbol> closest, ImmutableArray<MemberSymbol> declarations)
    {
        // An override is as visible as what it overrides.
        if (ofBase is { IsPublicInstance: false } or ValueMemberSymbol { HasSetter: true, SetterVisibility: not (Visibility.Public or Visibility.Private) })
            return false;
        if (!closest.All(static declaration => declaration is { DeclarationObstacle: null, ReasonNotToOverride: null }))
            return false;

        List<MemberSymbol> known = [.. closest.Union(declarations).Where(static declaration => declaration.IsTypeKnown)];
        if (!known.TrueForAll(declaration => ShowsOnlyVisibleTypes(type, declaration)))
            return false;

        // An override with a setter has the same type, and so has one that returns an array.
        return known.Exists(declaration => declaration.HasSetter || memberTypes.TypeOf(declaration) is ArrayTypeSymbol)
            ? known.Select(memberTypes.TypeOf).Distinct().Count() == 1
            : known.TrueForAll(declaration => comparison.CanHaveOneImplementation(known[0], declaration));
    }

    /// <summary>
    /// Reports that <paramref name="type"/> can't leave out <paramref name="first"/>. A subclass isn't reported for the names any more.
    /// </summary>
    /// <param name="type">The abstract class.</param>
    /// <param name="first">One of the two members that don't go together.</param>
    /// <param name="second">The other. The class or interface that has it is known in any case.</param>
    /// <param name="reason">What is wrong with the two.</param>
    /// <param name="advice">What to do, if there is something.</param>
    private void ReportLeftOut(ClassSymbol type, MemberSymbol first, (TypeSymbol Owner, Symbol? Symbol) second, string reason, string? advice)
    {
        var nameOfSecond = second.Symbol?.Name ?? first.Name;
        unknown.Add(type, first.Name);
        unknown.Add(type, nameOfSecond);
        var names = new TypeNames([type, first.Owner, second.Owner]);
        var span = type.Declaration.Name.Span;
        Diagnostics.Report(
            DiagnosticDescriptors.Binder.LeftOutMemberDiffers,
            span,
            [.. NotesOn(first.Owner, first, first.Name), .. NotesOn(second.Owner, second.Symbol, nameOfSecond)],
            names.Of(type),
            first.Name,
            $"{names.Of(first.Owner)}.{first.Name}",
            $"{names.Of(second.Owner)}.{nameOfSecond}",
            reason,
            advice is null ? "" : $"; {advice}");

        IEnumerable<DiagnosticNote> NotesOn(TypeSymbol owner, Symbol? symbol, string name)
            => [.. symbol is MemberSymbol { IsAbstract: true } member ? NotesOnLeftOut(type, [member], span) : [], .. NotesAt(symbol?.DeclaredAt, names.Of(owner), name)];
    }

    /// <summary>
    /// Adds the abstract member of <paramref name="type"/> for <paramref name="declarations"/>, which all say the same as
    /// <paramref name="member"/>.
    /// </summary>
    private void AddLeftOut(ClassSymbol type, MemberSymbol member, ImmutableArray<MemberSymbol> declarations)
    {
        MemberSymbol added = member is FunctionSymbol method ? MethodSymbol.CreateLeftOut(type, method) : new PropertySymbol(type, (ValueMemberSymbol)member);
        Implement(added, type, declarations, ofBase: null);
        types.MembersOf(type).AddValueCandidate(added);
        if (added is MethodSymbol declared)
        {
            CheckDefaultValues(declared);
            type.AddMethod(declared, replaced: null);
        }
        else
        {
            type.AddProperty((PropertySymbol)added);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> could declare a member like <paramref name="member"/>, one of an interface. Otherwise a subclass
    /// may still implement that.
    /// </summary>
    private bool CanDeclare(ClassSymbol type, MemberSymbol member)
        => ShowsOnlyVisibleTypes(type, member) && FindInBaseClass(member, type) is null && !MembersWithTheAccessorOf(type, member).Any();

    /// <summary>Gets whether a public member of <paramref name="type"/> could have the types of <paramref name="member"/>.</summary>
    private bool ShowsOnlyVisibleTypes(ClassSymbol type, MemberSymbol member)
        => ((member as FunctionSymbol)?.Parameters.Select(static parameter => parameter.Type) ?? [])
            .Append(memberTypes.TypeOf(member))
            .All(shown => shown.WithoutArrays is not NamedTypeSymbol named || FindLessVisible(named, Visibility.Public, type) is null);

    /// <summary>
    /// Gets a note at <paramref name="span"/> that says for which interface members <paramref name="members"/> are, abstract ones of a class
    /// that <paramref name="type"/> extends and may not mention them. There is none for other members.
    /// </summary>
    public ImmutableArray<DiagnosticNote> NotesOnLeftOut(DeclaredTypeSymbol type, ImmutableArray<MemberSymbol> members, TextSpan span)
    {
        if (members[0].ContainingType is not { IsInterface: false } @abstract)
            return [];

        var pairs = members
            .Select(member => (Member: member, OfInterface: inheritedMembers.InterfaceMembersLike(member, @abstract).Where(type.CanUseOwnerOf).Take(1)))
            .SelectMany(static pair => pair.OfInterface, static (pair, ofInterface) => (pair.Member, OfInterface: ofInterface))
            .ToList();
        if (pairs is [])
            return [];

        var names = new TypeNames([@abstract, .. pairs.Select(static pair => pair.OfInterface.Owner)]);
        return [new(span, $"'{names.Of(@abstract)}' leaves {NamesOf(pairs.Select(static pair => pair.OfInterface))} to its subclasses, which must override {NamesOf(pairs.Select(static pair => pair.Member))}")];

        string NamesOf(IEnumerable<MemberSymbol> named) => Enumerate(named.Select(member => $"{names.Of(member.Owner)}.{member.Name}").Distinct());
    }
}
