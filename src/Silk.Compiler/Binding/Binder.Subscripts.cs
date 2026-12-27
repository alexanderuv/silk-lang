using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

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
    /// type of the value, chosen by the arguments as an overload of a method is (rule 4.17.6).
    /// </summary>
    /// <returns>
    /// The element or indexer, or <see langword="null"/> after reporting that there is none. Whether
    /// the indexer can be read or assigned is not checked.
    /// </returns>
    private AssignmentTarget? ResolveSubscript(IndexExpression syntax, BindingContext context)
    {
        var receiver = BindExpression(syntax.Target, context);
        if (receiver.Type == TypeSymbol.Error || !CheckHasOwnType(receiver))
            return null;

        if (receiver.Type is not NullableTypeSymbol)
            return ResolveSubscriptOf(receiver, syntax, context);

        var count = _diagnostics.Count;
        if (!ReportUseThatNoCheckAllows(syntax, syntax.Target, receiver, present => CanIndex(present, syntax, context)))
            _diagnostics.Report(DiagnosticDescriptors.Binder.SubscriptOfNullable, syntax.Target.Span, NotesOnUnannotated(receiver), receiver.Type.Name);
        NoteUnusedTestOfIndexed(count, receiver, syntax, context);
        return null;
    }

    /// <summary>
    /// Gets whether <paramref name="present"/>, a value that is not null, has elements that <paramref name="syntax"/> can read, or assign if
    /// it is assigned, or reports why not. Whether the arguments fit is another question.
    /// </summary>
    private bool CanIndex(BoundExpression present, IndexExpression syntax, BindingContext context)
    {
        var count = _diagnostics.Count;
        if (HasIndexer(present, syntax, UseOf(syntax) == UseKind.Assignment ? UseKind.Assignment : null, context))
            return true;

        // Without an indexer to choose, the arguments are not bound.
        if (!_diagnostics.HasErrorsAfter(count))
            _ = ResolveSubscriptOfCore(present, syntax, context);
        return false;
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
        var use = UseOf(syntax);
        NoteUnusedTest(count, receiver, value => HasIndexer(CopyOf(value, syntax.Target), syntax, use, context));
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> is an array or has an indexer for <paramref name="syntax"/>, whatever the arguments, one that
    /// can be used as <paramref name="use"/> says: only an element of an array is a variable. If not, that may be reported.
    /// </summary>
    private bool HasIndexer(BoundExpression value, IndexExpression syntax, UseKind? use, BindingContext context)
        => value.Type is ArrayTypeSymbol
            || use != UseKind.Reference && value.Type is not NullableTypeSymbol && value.Type != TypeSymbol.Error
                && AsEachType(value).Any(typed => IndexersOf(typed, context.Scope).Candidates.Levels.Any(level => level.Any(indexer => use != UseKind.Assignment
                    || indexer is MetadataIndexer { Property: var property } && CheckCanAssign(syntax.OpenBracket.Span, syntax, property, typed, isRead: false, context))));

    private AssignmentTarget? ResolveSubscriptOfCore(BoundExpression receiver, IndexExpression syntax, BindingContext context)
    {
        var list = ArgumentList.Of(syntax);
        context = syntax.IsSafeNavigation ? AfterPresent(syntax.Target, context) : After(syntax.Target, context);
        if (receiver.Type is ArrayTypeSymbol array)
        {
            return BindArguments(list, SplitCandidates([[new ArraySubscript(array)]]), context) is { Arguments: [var index] }
                ? new ElementTarget(array.ElementValueType, receiver, index)
                : null;
        }

        // A subscript of the program may be meant, and has been reported.
        if (receiver.Type is DeclaredTypeSymbol declared && (declared.HasUnknownSupertypes || SelfAndSupertypesOf(declared).Any(DeclaresSubscript)))
            return null;

        var (type, site, candidates) = IndexersOf(receiver, context.Scope);

        // A smart-cast value has the indexers of all of its types (rule 7.12.2).
        var usable = AsEachType(receiver)
            .Select(value => (Receiver: value, Candidates: WithOneForSeveralInterfaces(value == receiver ? candidates : IndexersOf(value, context.Scope).Candidates)))
            .Where(static indexers => !indexers.Candidates.Levels.IsEmpty)
            .ToList();
        if (usable is [var first, .. var others])
        {
            if (BindArguments(list, first.Candidates with { OnOtherTypes = others }, context) is not { Function: MetadataIndexer indexer, Arguments: var arguments } chosen)
                return null;

            // One that several interfaces declare takes null only if each of them does, as a property does.
            var target = new IndexerTarget(indexer, chosen.Receiver ?? first.Receiver, [.. arguments]);
            return target.Type is NullableTypeSymbol { IsValueType: false, UnderlyingType: var withoutNull }
                && usable.Find(indexers => indexers.Receiver == target.Receiver).Candidates.InterfaceMembers
                    .Any(other => other is MetadataIndexer { Property: { HasSetter: true, AssignedType: not NullableTypeSymbol } } && AreOneMethod(other, indexer))
                    ? target with { Type = withoutNull }
                    : target;
        }

        // The indexer may be one of a base type that the references do not have.
        if (!candidates.Unusable.IsEmpty)
            ReportUnusableCandidates(list, candidates.Unusable);
        else if (FindHiddenIndexer(type, site) is { } hidden)
            ReportInaccessible(list.Name, MetadataIndexer.SilkName, hidden, site);
        else if (type.Definition is { LookupLevels.Missing: { } missing } definition)
            ReportObstacle(list.Name, definition, MetadataIndexer.SilkName, missing);
        else if (type.Definition is not { } dotNetType || !ReportSettledIndexer(dotNetType, isOfSafeCall: FindCopy(receiver) is not null, list.Name, context.Scope))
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
        var type = DotNetPartOf(value.Type) is { } dotNet ? NamedTypeOf(dotNet) : NamedTypeOf(value.Type);
        var site = UseSite.Of(value, scope);
        return (type, site, SplitCandidates(type
            .FindMembers(declaring => (IsUsableInSubclass(declaring, site) ? declaring.Indexers.Concat(declaring.ProtectedIndexers) : declaring.Indexers)
                .Where(indexer => !IsOnlyInInterfaceOfLibrary(type.Definition, indexer)))
            .Select(static level => level.AsEnumerable())));
    }

    /// <summary>
    /// Finds the indexer of <paramref name="type"/>, which has none that the code at <paramref name="site"/> can use, for an
    /// error (rule 4.5.7), or returns <see langword="null"/> if there is none.
    /// </summary>
    private static HiddenMember? FindHiddenIndexer(NamedType type, UseSite site)
        => ClosestToUsable(
            type.Levels
                .SelectMany(static level => level)
                .Select(static declaring => declaring.FindHiddenIndexerVisibility() is { } visibility ? new HiddenMember(declaring.SilkType, visibility, Member: null) : null)
                .OfType<HiddenMember>(),
            site);
}
