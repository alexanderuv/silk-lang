using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Analysis;

/// <summary>
/// Where the paths end that would get to one point of the code, so that only the first statement that can't be reached
/// is reported for each end.
/// </summary>
internal sealed class PathEnds
{
    private readonly ImmutableHashSet<PathEnd> _ends;

    private PathEnds(ImmutableHashSet<PathEnd> ends) => _ends = ends;

    /// <summary>Gets the ends at a point that a path gets to: there are none.</summary>
    public static PathEnds None { get; } = new([]);

    public bool IsReachable => _ends.IsEmpty;

    /// <summary>
    /// Gets whether a statement has been reported because no path gets here. If several paths end, one that has is
    /// enough.
    /// </summary>
    public bool IsReported => _ends.Any(static end => end.IsReported);

    /// <summary>The ends after something that never completes. If no path gets here, they have ended before.</summary>
    public PathEnds End() => IsReachable ? new([new PathEnd()]) : this;

    /// <summary>
    /// The end that a block in the source has for the code after it, or <see langword="null"/> for one that the binder
    /// made. After a block that can be entered, the first statement is reported even if one in the block has been.
    /// </summary>
    public PathEnds? EnterBlock(SyntaxNode? syntax) => IsReachable && syntax is Block ? End() : null;

    /// <summary>
    /// The ends for one of several pieces of code that all come next, so that each has its own report.
    /// </summary>
    public PathEnds ForOtherCode() => IsReachable ? this : new([new PathEnd { IsReported = IsReported }]);

    public static PathEnds Join(PathEnds a, PathEnds b)
        // A 'when' joins the ends of all its entries one by one, so the few are added to the many.
        => new(a._ends.Count < b._ends.Count ? b._ends.Union(a._ends) : a._ends.Union(b._ends));

    /// <summary>
    /// Reports the statement if it is the first one here that can't be reached. Of a block, the first statement in it
    /// is reported instead.
    /// </summary>
    public void Report(SyntaxNode? statement, DiagnosticBag diagnostics)
    {
        if (IsReachable || IsReported || statement is null or Block)
            return;

        diagnostics.Report(DiagnosticDescriptors.Binder.UnreachableCode, statement.Span);
        MarkReported();
    }

    /// <summary>Prevents a report from here on, because the first statement has been reported or is left out.</summary>
    public void MarkReported()
    {
        foreach (var end in _ends)
            end.IsReported = true;
    }

    /// <summary>
    /// Finds the statement in the source. What the binder makes a block of is one statement and is not reported by
    /// itself.
    /// </summary>
    public static SyntaxNode? FindStatement(SyntaxNode? block, BoundStatement statement) => block is Block ? statement.Syntax : null;

    /// <summary>
    /// Finds the statement that is the value of a block: the last one of a block in the source, or the body of the last
    /// entry of a <c>when</c>.
    /// </summary>
    public static SyntaxNode? FindValue(BoundBlockExpression block) => block.Syntax switch
    {
        _ when block.Value is null => null,
        Block { Statements: [.., var last] } => last,
        Block or WhenEntry => block.Value.Syntax,
        _ => null,
    };

    /// <summary>
    /// Finds the statement that a branch counts as. Those of a ternary are none, and what a <c>when</c> goes on with
    /// reports the bodies of its other entries itself.
    /// </summary>
    public static SyntaxNode? FindBranch(BoundIfExpression conditional, BoundExpression? branch) => conditional.Syntax switch
    {
        WhenEntry entry when branch == conditional.Then => entry.Body,
        IfExpression or WhenEntry when branch?.Syntax is not WhenEntry => branch?.Syntax,
        _ => null,
    };

    /// <summary>Finds the body of the only entry of a <c>when</c> that runs, because nothing is left to test.</summary>
    public static SyntaxNode? FindOnlyBody(BoundWhenExpression when, BoundExpression conditionals)
        => conditionals.Syntax is WhenEntry || conditionals.Syntax == when.Syntax ? null : conditionals.Syntax;

    /// <summary>
    /// Finds the reports about code that no path gets to where another error may be the reason for that.
    /// </summary>
    public static IReadOnlySet<Diagnostic> FindUncertain(DiagnosticBag found)
    {
        return found.Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && !IsReport(diagnostic))
            ? found.Where(IsReport).ToHashSet()
            : FrozenSet<Diagnostic>.Empty;

        static bool IsReport(Diagnostic diagnostic) => diagnostic.Descriptor == DiagnosticDescriptors.Binder.UnreachableCode;
    }

    private sealed class PathEnd
    {
        public bool IsReported { get; set; }
    }
}
