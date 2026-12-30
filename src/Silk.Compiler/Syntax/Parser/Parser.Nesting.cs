using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The limit on nesting, which every recursion of the parser and every loop that wraps a node in another counts
/// towards. What catches an abandoned construct restores <see cref="_nesting"/>.
/// </summary>
internal sealed partial class Parser
{
    /// <summary>The depth of the construct being parsed, and that of the deepest node in it so far.</summary>
    private readonly record struct NestingDepth(int Current, int Deepest);

    private NestingDepth _nesting;

    /// <summary>Abandons the whole top-level declaration, because it nests too deeply.</summary>
    private sealed class NestingTooDeepException(Diagnostic error) : AbandonedSyntaxException(error);

    /// <summary>Starts a construct one level deeper. Returns what <see cref="LeaveNested"/> needs at its end.</summary>
    private NestingDepth EnterNested(string construct)
    {
        var outer = _nesting;
        if (outer.Current == Nesting.MaxDepth)
            throw NestingTooDeep(construct, Current.Span);

        _nesting = new NestingDepth(outer.Current + 1, outer.Current + 1);
        return outer;
    }

    private void LeaveNested(NestingDepth outer)
        => _nesting = outer with { Deepest = Math.Max(outer.Deepest, _nesting.Deepest) };

    /// <summary>
    /// Counts that what was parsed since token <paramref name="start"/> gets a node around it, and so is one level
    /// deeper.
    /// </summary>
    private void NestParsed(string construct, int start)
    {
        if (_nesting.Deepest == Nesting.MaxDepth)
            throw NestingTooDeep(construct, _tokens.SpanFrom(start));

        _nesting = _nesting with { Deepest = _nesting.Deepest + 1 };
    }

    private NestingTooDeepException NestingTooDeep(string construct, TextSpan span)
        => new(new Diagnostic(DiagnosticDescriptors.Parser.NestingTooDeep, span, [], construct));
}
