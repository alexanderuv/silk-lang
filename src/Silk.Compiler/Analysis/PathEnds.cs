using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Analysis;

/// <summary>
/// The rule for unreachable code: where the paths end that would get to one point of the code, or that one gets there, and which statement
/// is reported because none does. <see cref="FlowAnalysis"/> carries it along its paths.
/// </summary>
/// <remarks>
/// A path ends at an expression or a loop that never completes. Every point that no path gets to because of it has the same end, so once
/// a statement has been reported for one of them, none is for another. The code after a block that can be entered, and the body of each
/// constructor, gets an end of its own, so that it is reported as well.
/// </remarks>
internal sealed class PathEnds
{
    private readonly ImmutableHashSet<PathEnd> _ends;

    private PathEnds(ImmutableHashSet<PathEnd> ends) => _ends = ends;

    /// <summary>
    /// Gets the ends at a point that a path gets to: there are none.
    /// </summary>
    public static PathEnds None { get; } = new([]);

    /// <summary>
    /// Gets whether a path gets here.
    /// </summary>
    public bool IsReachable => _ends.IsEmpty;

    /// <summary>
    /// Gets whether no path gets here, and a statement has been reported for that. If several paths end, one that has is enough.
    /// </summary>
    public bool IsReported => _ends.Any(static end => end.IsReported);

    /// <summary>
    /// The ends after an expression or a loop here that never completes. If no path gets here, they have ended before.
    /// </summary>
    public PathEnds End() => IsReachable ? new([new PathEnd()]) : this;

    /// <summary>
    /// The end that the paths which end in the block with <paramref name="syntax"/>, entered here, have for the code after it: after a
    /// block that can be entered, the first statement that can't be reached is reported even if one in the block has been. It is
    /// <see langword="null"/> for any other block, and for code that the binder has made one.
    /// </summary>
    public PathEnds? EnterBlock(SyntaxNode? syntax) => IsReachable && syntax is Block ? End() : null;

    /// <summary>
    /// The ends for one of several pieces of code that all come next. If no path gets here, what is reported for that from here on in
    /// one of them does not count for the others.
    /// </summary>
    public PathEnds ForOtherCode() => IsReachable ? this : new([new PathEnd { IsReported = IsReported }]);

    /// <summary>
    /// The ends where the paths to <paramref name="a"/> and <paramref name="b"/> would meet, if none gets to either.
    /// </summary>
    public static PathEnds Join(PathEnds a, PathEnds b)
        // A 'when' joins the ends of all its entries one by one, so the few are added to the many.
        => new(a._ends.Count < b._ends.Count ? b._ends.Union(a._ends) : a._ends.Union(b._ends));

    /// <summary>
    /// Reports <paramref name="statement"/> if it is the first one here that can't be reached. Of a block, as that of an <c>init</c>, the
    /// first statement is reported when it is entered.
    /// </summary>
    /// <param name="statement">The statement, or <see langword="null"/> for what is none in the source.</param>
    /// <param name="diagnostics">Where to report it.</param>
    public void Report(SyntaxNode? statement, DiagnosticBag diagnostics)
    {
        if (IsReachable || IsReported || statement is null or Block)
            return;

        diagnostics.Report(DiagnosticDescriptors.Binder.UnreachableCode, statement.Span);
        MarkReported();
    }

    /// <summary>
    /// Makes no statement be reported from here on, because the first one that can't be reached has been, or is left out.
    /// </summary>
    public void MarkReported()
    {
        foreach (var end in _ends)
            end.IsReported = true;
    }

    /// <summary>
    /// Finds the statement in the source that <paramref name="statement"/> is, one of the block with <paramref name="block"/> as its syntax.
    /// What the binder makes a block of is one statement, or a part of one, and is not reported by itself.
    /// </summary>
    public static SyntaxNode? FindStatement(SyntaxNode? block, BoundStatement statement) => block is Block ? statement.Syntax : null;

    /// <summary>
    /// Finds the statement that the value of <paramref name="block"/>, if any, is: the last one of a block in the source, or the body of
    /// the last entry of a <c>when</c>.
    /// </summary>
    public static SyntaxNode? FindValue(BoundBlockExpression block) => block.Syntax switch
    {
        _ when block.Value is null => null,
        Block { Statements: [.., var last] } => last,
        Block or WhenEntry => block.Value.Syntax,
        _ => null,
    };

    /// <summary>
    /// Finds the statement that <paramref name="branch"/>, one of the two of <paramref name="conditional"/>, counts as. The branches of a
    /// ternary are no statements. The <c>if</c> or block that a <c>when</c> goes on with reports the bodies of the entries after this one.
    /// </summary>
    public static SyntaxNode? FindBranch(BoundIfExpression conditional, BoundExpression? branch) => conditional.Syntax switch
    {
        WhenEntry entry when branch == conditional.Then => entry.Body,
        IfExpression or WhenEntry when branch?.Syntax is not WhenEntry => branch?.Syntax,
        _ => null,
    };

    /// <summary>
    /// Finds the statement that <paramref name="conditionals"/>, what <paramref name="when"/> runs after its subject, are if they are only
    /// the body of an entry, because nothing is left to test.
    /// </summary>
    public static SyntaxNode? FindOnlyBody(BoundWhenExpression when, BoundExpression conditionals)
        => conditionals.Syntax is WhenEntry || conditionals.Syntax == when.Syntax ? null : conditionals.Syntax;

    /// <summary>
    /// Finds the reports in <paramref name="found"/>, those of one piece of code, that are left out because another error beside them may
    /// be the reason that no path gets there.
    /// </summary>
    public static IReadOnlySet<Diagnostic> FindUncertain(DiagnosticBag found)
    {
        return found.Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && !IsReport(diagnostic))
            ? found.Where(IsReport).ToHashSet()
            : FrozenSet<Diagnostic>.Empty;

        static bool IsReport(Diagnostic diagnostic) => diagnostic.Descriptor == DiagnosticDescriptors.Binder.UnreachableCode;
    }

    /// <summary>
    /// Where a path ends.
    /// </summary>
    private sealed class PathEnd
    {
        /// <summary>
        /// Gets or sets whether a statement has been reported because it can't be reached after this end.
        /// </summary>
        public bool IsReported { get; set; }
    }
}
