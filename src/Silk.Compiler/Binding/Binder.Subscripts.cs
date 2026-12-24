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
    /// Binds a subscript used as a value.
    /// </summary>
    private BoundExpression BindIndexExpression(IndexExpression syntax, BindingContext context)
    {
        var bracket = syntax.OpenBracket.Span;
        switch (ResolveSubscript(syntax, context))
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
        if (receiver.Type == TypeSymbol.Error)
            return null;

        // The type of a value that `?[` is applied to is not looked into, because it says nothing yet about null.
        if (syntax.IsSafeNavigation)
        {
            BindUnsupportedExpression(syntax);
            return null;
        }

        if (!CheckHasValue(receiver))
            return null;

        var list = ArgumentList.Of(syntax);
        if (receiver.Type is ArrayTypeSymbol array)
        {
            return BindArguments(list, SplitCandidates([[new ArraySubscript(array)]]), context) is { Arguments: [var index] }
                ? new ElementTarget(array.ElementType, receiver, index)
                : null;
        }

        // A subscript of the program may be meant, and has been reported.
        if (receiver.Type is DeclaredTypeSymbol declared && (declared.HasUnknownSupertypes || HierarchyOf(NamedTypeOf(declared)).Any(DeclaresSubscript)))
            return null;

        // A class of the program has the indexers of the .NET class that it extends.
        var type = DotNetPartOf(receiver.Type) is { } dotNet ? NamedTypeOf(dotNet) : NamedTypeOf(receiver.Type);
        var candidates = SplitCandidates(type
            .FindMembers(declaring => declaring.Indexers.Concat(
                IsInSubclass(declaring, NamedTypeOf(receiver.Type), isStatic: false, context.Scope) ? declaring.ProtectedIndexers : []))
            .Select(static level => level.AsEnumerable()));
        if (!candidates.Levels.IsEmpty)
        {
            if (BindArguments(list, candidates, context) is not { Function: MetadataIndexer indexer, Arguments: var arguments })
                return null;
            if (!indexer.IsProtected)
                return new IndexerTarget(indexer, receiver, [.. arguments]);

            ReportUnsupported(list.Name, ProtectedMemberOfBaseClass);
            return null;
        }

        // The indexer may be one of a base type that the references do not have.
        if (!candidates.Unusable.IsEmpty)
            ReportUnusableCandidates(list, candidates.Unusable);
        else if (type.Definition is { LookupLevels.Missing: { } missing } definition)
            ReportObstacle(list.Name, definition, MetadataIndexer.SilkName, missing);
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotIndex, list.Name, receiver.Type.Name);
        return null;
    }
}
