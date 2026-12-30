using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using static Silk.Compiler.Binding.UnusableMembers;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

/// <summary>
/// Indexed access to the elements of arrays and through .NET indexers.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds a subscript used as a value, which is not a <c>?[</c> (see <see cref="BindSafeSubscript"/>).
    /// </summary>
    private BoundExpression BindIndexExpression(IndexExpression syntax, BindingContext context)
        => ReadSubscript(syntax, ResolveSubscript(syntax, context), context);

    /// <summary>
    /// Reads <paramref name="target"/>, the element or indexer that <paramref name="syntax"/> was found to refer to, if any,
    /// or reports why it has no value.
    /// </summary>
    private BoundExpression ReadSubscript(IndexExpression syntax, AssignmentTarget? target, BindingContext context)
    {
        var bracket = syntax.OpenBracket.Span;
        switch (target)
        {
            case ElementTarget { Array: var array, Index: var index }:
                return new BoundElementExpression(syntax, array, index);
            case IndexerTarget indexer when CheckCanRead(bracket, indexer.Property, indexer.Receiver, context):
                ReportUsageNotices(indexer.Property, bracket, isRead: true, isAssigned: false);
                return ReadIndexer(syntax, indexer);
            default:
                return new BoundErrorExpression(syntax);
        }
    }

    /// <summary>
    /// Reads what <paramref name="indexer"/>, which can be read, gives access to, by a call of its getter.
    /// </summary>
    private static BoundCallExpression ReadIndexer(SyntaxNode syntax, IndexerTarget indexer) => indexer.Property is { Getter.Method: { } getter } property
        ? new BoundCallExpression(syntax, getter, indexer.Arguments, receiver: indexer.Receiver) { Property = property }
        : throw new UnreachableException($"The indexer of '{indexer.Property.DeclaringType.Name}' cannot be read.");

    /// <summary>
    /// Finds what <paramref name="syntax"/> refers to: an element of an array, or an indexer of the
    /// type of the value, chosen by the arguments as an overload of a method is.
    /// </summary>
    /// <returns>
    /// The element or indexer, or <see langword="null"/> after reporting that there is none. Whether
    /// the indexer can be read or assigned is not checked.
    /// </returns>
    private AssignmentTarget? ResolveSubscript(IndexExpression syntax, BindingContext context)
    {
        var count = _diagnostics.Count;
        var receiver = BindExpression(syntax.Target, context);
        if (receiver.Type == TypeSymbol.Error)
        {
            BindArgumentsOfUnknown(count, syntax.Arguments, AfterReceiver(syntax, context));
            return null;
        }

        if (!CheckHasOwnType(receiver))
            return null;

        if (receiver.Type is not NullableTypeSymbol)
            return ResolveSubscriptOf(receiver, syntax, context);

        count = _diagnostics.Count;
        if (!ReportUseThatNoCheckAllows(syntax, syntax.Target, receiver, present => CheckCanIndex(present, syntax, context)))
            _diagnostics.ReportAboutNull(DiagnosticDescriptors.Binder.SubscriptOfNullable, syntax.Target.Span, NotesOnUnannotated(receiver), receiver.Type.Name, WaysToUse(receiver, "?[", syntax, context));

        NoteUnusedTestOfIndexed(count, receiver, syntax, context);
        return null;
    }

    /// <summary>
    /// Gets the context of the arguments of <paramref name="syntax"/>, which are evaluated after the value before the bracket.
    /// </summary>
    private BindingContext AfterReceiver(IndexExpression syntax, BindingContext context)
        => syntax.IsSafeNavigation ? AfterPresent(syntax.Target, context) : After(syntax.Target, context);

    /// <summary>
    /// Reports why <paramref name="present"/>, a value that is not null, has no elements, or why they cannot be used as
    /// <paramref name="syntax"/> is, if that is so whatever the arguments are.
    /// </summary>
    private void CheckCanIndex(BoundExpression present, IndexExpression syntax, BindingContext context)
    {
        // Without an indexer to choose, the arguments are not bound.
        if (!HasIndexer(present, context.Scope))
            _ = ResolveSubscriptOfCore(present, syntax, context);
        // That an indexer is no variable is reported only once the parameter is known.
        else if (UseOf(syntax, context) is not UseKind.Reference and var use)
            _ = HasIndexer(present, syntax, use, context);
    }

    /// <summary>
    /// Finds what the arguments of <paramref name="syntax"/> refer to in <paramref name="receiver"/>, whose type is not
    /// nullable, as <see cref="ResolveSubscript"/> does.
    /// </summary>
    private AssignmentTarget? ResolveSubscriptOf(BoundExpression receiver, IndexExpression syntax, BindingContext context)
    {
        var count = _diagnostics.Count;
        var target = ResolveSubscriptOfCore(receiver, syntax, context);
        if (target is null)
            NoteUnusedTestOfIndexed(count, receiver, syntax, context);
        return target;
    }

    /// <summary>
    /// Adds the note of <see cref="NoteUnusedTest"/> to an error about <paramref name="syntax"/>, a subscript of <paramref name="receiver"/>,
    /// if a test would have given that a type with an indexer that can be used as <paramref name="syntax"/> is. Whether the arguments fit is
    /// another question.
    /// </summary>
    private void NoteUnusedTestOfIndexed(int count, BoundExpression receiver, IndexExpression syntax, BindingContext context)
    {
        var use = UseOf(syntax, context);
        NoteUnusedTest(count, receiver, value => HasIndexer(CopyOf(value, syntax.Target), syntax, use, context));
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> is an array or has an indexer for <paramref name="syntax"/>, whatever the arguments, one that
    /// can be used as <paramref name="use"/> says: only an element of an array is a variable. If none of its indexers can, the reasons
    /// are reported.
    /// </summary>
    private bool HasIndexer(BoundExpression value, IndexExpression syntax, UseKind? use, BindingContext context)
    {
        if (value.Type is ArrayTypeSymbol)
            return true;
        if (use == UseKind.Reference)
            return false;

        List<Trial<bool>> unusable = [];
        foreach (var (typed, indexer) in IndexersOnEachType(value, context.Scope))
        {
            var trial = _body.Try(() => CanUse(typed, indexer));
            if (trial is { Value: true, Diagnostics.HasErrors: false })
                return true;
            unusable.Add(trial);
        }

        unusable.ForEach(trial => _diagnostics.AddRange(trial.Diagnostics));
        return false;

        bool CanUse(BoundExpression typed, FunctionSymbol indexer)
        {
            if (indexer is not MetadataIndexer { Property: var property })
                return use is null;

            var bracket = syntax.OpenBracket.Span;
            if (use is not null)
                return CheckCanAssign(bracket, syntax, property, OnObjectToSet(indexer, typed, isRead: use == UseKind.Update), isRead: use == UseKind.Update, context);
            if (!CheckCanRead(bracket, property, typed, context))
                return false;

            ReportUsageNotices(property, bracket, isRead: true, isAssigned: false);
            return true;
        }
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> is an array or has an indexer that the code in <paramref name="scope"/> can mean.
    /// </summary>
    private bool HasIndexer(BoundExpression value, Scope scope) => value.Type is ArrayTypeSymbol || IndexersOnEachType(value, scope).Any();

    /// <summary>
    /// Gets the indexers that the code in <paramref name="scope"/> can mean by a subscript of <paramref name="value"/>, each with the value
    /// as one of the type that has it. One that may be null has none.
    /// </summary>
    private IEnumerable<(BoundExpression Value, FunctionSymbol Indexer)> IndexersOnEachType(BoundExpression value, Scope scope)
        => value.Type is NullableTypeSymbol || value.Type == TypeSymbol.Error ? []
            : AsEachType(value).SelectMany(typed => IndexersOf(typed, scope).Candidates.Levels.SelectMany(static level => level).Select(indexer => (typed, indexer)));

    private AssignmentTarget? ResolveSubscriptOfCore(BoundExpression receiver, IndexExpression syntax, BindingContext context)
    {
        var list = ArgumentList.Of(syntax);
        context = AfterReceiver(syntax, context);
        if (receiver.Type is ArrayTypeSymbol array)
        {
            return BindArguments(list, SplitCandidates([[new ArraySubscript(array)]]), context) is { Arguments: [var index] }
                ? new ElementTarget(array.ElementValueType, receiver, index)
                : null;
        }

        // A subscript of the program may be meant, and has been reported.
        if (receiver.Type is DeclaredTypeSymbol declared && (declared.HasUnknownSupertypes || _types.SelfAndSupertypesOf(declared).Any(DeclaresSubscript)))
            return null;

        var (type, site, candidates) = IndexersOf(receiver, context.Scope);

        // A smart-cast value has the indexers of all of its types.
        var usable = AsEachType(receiver)
            .Select(value => (Receiver: value, Candidates: WithOneForSeveralInterfaces(value == receiver ? candidates : IndexersOf(value, context.Scope).Candidates)))
            .Where(static indexers => !indexers.Candidates.Levels.IsEmpty)
            .ToList();
        if (usable is [var first, .. var others])
        {
            if (BindArguments(list, first.Candidates with { OnOtherTypes = others }, context) is not { Function: MetadataIndexer indexer, Arguments: var arguments } chosen)
                return null;

            // One that several interfaces declare takes null only if each of them does, as a property does.
            var used = chosen.Receiver ?? first.Receiver;
            var target = new IndexerTarget(indexer, OnObject(indexer, used), [.. arguments]);
            return target.Type is NullableTypeSymbol { IsValueType: false, UnderlyingType: var withoutNull }
                && usable.Find(indexers => indexers.Receiver == used).Candidates.InterfaceMembers
                    .Any(other => other is MetadataIndexer { Property: { HasSetter: true, AssignedType: not NullableTypeSymbol } } && MemberSignatures.AreSame(other, indexer))
                    ? target with { Type = withoutNull }
                    : target;
        }

        // The indexer may be one of a base type that the references do not have.
        if (!candidates.Unusable.IsEmpty)
            ReportUnusableCandidates(list, candidates.Unusable);
        else if (FindHiddenIndexer(type, site) is { } hidden)
            _diagnostics.Add(InaccessibleError(list.Name, MetadataIndexer.SilkName, hidden, site));
        else if (type.Definition is { LookupLevels.Missing: { } missing } definition)
            ReportObstacle(list.Name, definition, MetadataIndexer.SilkName, missing);
        else if (type.Definition is not { } dotNetType || !ReportSettledIndexer(dotNetType, receiver, list.Name, context))
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotIndex, list.Name, receiver.Type.Name);
        return null;
    }

    /// <summary>
    /// Gets the indexers that the code in <paramref name="scope"/> can mean by a subscript of <paramref name="value"/>, and the type that
    /// has them.
    /// </summary>
    private (NamedType Type, UseSite Site, Candidates Candidates) IndexersOf(BoundExpression value, Scope scope)
    {
        // A class of the program has the indexers of the .NET class that it extends.
        var type = MetadataTypeSymbol.PartOf(value.Type) is { } dotNet ? NamedTypeOf(dotNet) : NamedTypeOf(value.Type);
        var site = UseSite.Of(value, scope);
        return (type, site, SplitCandidates(type
            .FindMembers(declaring => (IsUsableInSubclass(declaring, site) ? declaring.Indexers.Concat(declaring.ProtectedIndexers) : declaring.Indexers)
                .Where(indexer => !_inherited.IsOnlyInInterfaceOfLibrary(type.Definition, indexer)))
            .Select(static level => level.AsEnumerable())));
    }

    /// <summary>
    /// Finds the indexer of <paramref name="type"/>, which has none that the code at <paramref name="site"/> can use, for an
    /// error, or returns <see langword="null"/> if there is none.
    /// </summary>
    private static HiddenMember? FindHiddenIndexer(NamedType type, UseSite site)
        => ClosestToUsable(
            type.Levels
                .SelectMany(static level => level)
                .Select(static declaring => declaring.FindHiddenIndexerVisibility() is { } visibility ? new HiddenMember(declaring.SilkType, visibility, Member: null) : null)
                .OfType<HiddenMember>(),
            site);
}
