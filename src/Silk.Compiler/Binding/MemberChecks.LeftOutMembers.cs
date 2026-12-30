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
    // The members whose types have to be inferred, each with an abstract class that has it beside one like it in an interface, the base
    // classes first.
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
    /// Adds the members that <paramref name="type"/>, an abstract class, leaves out, or reports those whose declarations disagree. Its own
    /// members and those of its base classes are known.
    /// </summary>
    private void DeclareLeftOutMembers(ClassSymbol type)
    {
        List<MemberSymbol> inferred = [.. inheritedMembers.InterfaceMembersOf(type).SelectMany(member => inheritedMembers.MembersLike(type, member)).Where(static own => !own.IsTypeKnown)];
        if (inferred is not [])
            _inferredBesideLeftOut.TryAdd(type, inferred);

        ImmutableArray<MemberSymbol> leftOut = [.. inheritedMembers.InterfaceMembersOf(type).Where(member => IsLeftOut(type, member))];
        HashSet<MemberSymbol> done = [];
        foreach (var member in leftOut)
        {
            if (done.Contains(member))
                continue;

            var declarations = FindDeclarationsOf(type, member);
            done.UnionWith(declarations);
            if (inheritedMembers.InterfaceMembersOf(type).FirstOrDefault(other => HaveSameAccessor(member, other) && !inheritedMembers.HasMemberLike(type, other)) is { } ofOtherKind)
            {
                done.UnionWith(FindDeclarationsOf(type, ofOtherKind));
                ReportDisagreement(type, member, ofOtherKind, "are the same method in .NET", canBeOne: false);
            }
            else if (!ReportDisagreement(type, member, declarations))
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

    /// <summary>Gets whether one of the two is a method, and .NET has the same one as an accessor of the other.</summary>
    private static bool HaveSameAccessor(MemberSymbol first, MemberSymbol second)
        => first is FunctionSymbol != second is FunctionSymbol
            && first.Methods.Any(method => second.Methods.Any(other => MemberSignatures.HaveSameSlot(method, other)));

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
        foreach (var other in closest.Skip(1))
        {
            if (FindDisagreement(type, closest[0], other) is not { } reason)
                continue;

            // An override is as visible as what it overrides.
            var canBeOne = ofBase is not ({ IsPublicInstance: false } or ValueMemberSymbol { HasSetter: true, SetterVisibility: not (Visibility.Public or Visibility.Private) })
                && closest.All(declaration => declaration is { DeclarationObstacle: null, ReasonNotToOverride: null })
                && closest.Union(declarations).Where(static declaration => declaration.IsTypeKnown).ToImmutableArray() is var known
                // An override with a setter has the same type, and so has one that returns an array.
                && (known.Any(declaration => declaration.HasSetter || memberTypes.TypeOf(declaration) is ArrayTypeSymbol)
                    ? known.Select(memberTypes.TypeOf).Distinct().Count() == 1
                    : known.All(declaration => comparison.CanHaveOneImplementation(known[0], declaration)));
            ReportDisagreement(type, closest[0], other, reason, canBeOne);
            return true;
        }

        return false;
    }

    /// <summary>Finds in what two declarations of one member of <paramref name="type"/> disagree. Default values are checked for every type.</summary>
    private string? FindDisagreement(ClassSymbol type, MemberSymbol first, MemberSymbol second)
    {
        var ofBodies = HasBody(first) == HasBody(second) ? null : "don't both have a body";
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

    private void ReportDisagreement(ClassSymbol type, MemberSymbol first, MemberSymbol second, string reason, bool canBeOne)
    {
        unknown.Add(type, first.Name);
        unknown.Add(type, second.Name);
        var names = new TypeNames([type, first.Owner, second.Owner]);
        var ofInterface = first.ContainingType is { IsInterface: true } ? first : second;
        var advice = canBeOne
            ? "; declare it 'abstract override' or implement it"
            : AdviceToImplementExplicitly(type, ofInterface, ofInterface == first ? "each" : "it") is { } way ? $"; {way}" : "";
        var span = type.Declaration.Name.Span;
        Diagnostics.Report(
            DiagnosticDescriptors.Binder.LeftOutMemberDiffers,
            span,
            [.. first.IsAbstract ? NotesOnLeftOut(type, [first], span) : [], .. NotesAt(first.DeclaredAt, names.Of(first.Owner), first.Name), .. NotesAt(second.DeclaredAt, names.Of(second.Owner), second.Name)],
            names.Of(type),
            first.Name,
            $"{names.Of(first.Owner)}.{first.Name}",
            $"{names.Of(second.Owner)}.{second.Name}",
            reason,
            advice);
    }

    /// <summary>
    /// Adds the abstract member of <paramref name="type"/> for <paramref name="declarations"/>, which all say the same as
    /// <paramref name="member"/>, unless the program couldn't declare it.
    /// </summary>
    private void AddLeftOut(ClassSymbol type, MemberSymbol member, ImmutableArray<MemberSymbol> declarations)
    {
        if (!CanDeclare(type, member))
            return;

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
    /// Gets whether <paramref name="type"/> could declare a member like <paramref name="member"/>, one of an interface: all that it shows is as
    /// visible as the class, and no other member of the class or a base class is in its way.
    /// </summary>
    private bool CanDeclare(ClassSymbol type, MemberSymbol member)
    {
        var shown = ((member as FunctionSymbol)?.Parameters.Select(static parameter => parameter.Type) ?? []).Append(memberTypes.TypeOf(member));
        return !shown.Any(shown => shown.WithoutArrays is NamedTypeSymbol named && FindLessVisible(named, Visibility.Public, type) is not null)
            && FindInBaseClass(member, type) is null
            && inheritedMembers.FindMemberHiddenBy(type, member) is not { Declaring.IsInterface: false }
            // .NET has one method named 'get_X', which is a getter or not.
            && (member is FunctionSymbol
                ? member.Name is not ['g' or 's', 'e', 't', '_', .. var property] || type.FindProperty(property) is null
                : !member.Methods.Any(accessor => type.Methods.Any(method => method.Name == accessor.Name)));
    }

    /// <summary>
    /// Gets a note at <paramref name="span"/> that says for which interface members <paramref name="members"/> are, abstract ones of a class
    /// that <paramref name="type"/> extends and may not mention them. There is none for other members.
    /// </summary>
    public ImmutableArray<DiagnosticNote> NotesOnLeftOut(DeclaredTypeSymbol type, ImmutableArray<MemberSymbol> members, TextSpan span)
    {
        if (members[0].ContainingType is not { IsInterface: false } @abstract)
            return [];

        var pairs = members
            .Select(member => (Member: member, OfInterface: inheritedMembers.InterfaceMembersLike(member, @abstract).FirstOrDefault(type.CanUseOwnerOf)!))
            .Where(static pair => pair.OfInterface is not null)
            .ToList();
        if (pairs is [])
            return [];

        var names = new TypeNames([@abstract, .. pairs.Select(static pair => pair.OfInterface.Owner)]);
        return [new(span, $"'{names.Of(@abstract)}' leaves {NamesOf(pairs.Select(static pair => pair.OfInterface))} to its subclasses, which must override {NamesOf(pairs.Select(static pair => pair.Member))}")];

        string NamesOf(IEnumerable<MemberSymbol> named) => Enumerate(named.Select(member => $"{names.Of(member.Owner)}.{member.Name}").Distinct());
    }
}
