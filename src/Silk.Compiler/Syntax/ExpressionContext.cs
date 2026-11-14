namespace Silk.Compiler.Syntax;

/// <summary>
/// Carries the parser's expression-positioning state. Threaded as an <c>in</c>
/// parameter through expression-side methods; never stored as parser field state.
/// Mutate by calling <see cref="AsCondition"/>, <see cref="EnteringBrackets"/>,
/// <see cref="InTernaryFirstBranch"/>, <see cref="LeavingTernaryFirstBranch"/> or
/// <see cref="ToTopLevel"/> and passing the new
/// value to the recursive call.
/// </summary>
/// <remarks>
/// <para>
/// Two derived predicates collapse the (condition, bracket-depth) state into the
/// rules expression parsing actually consults. A third piece of state,
/// <see cref="OpenTernaryFirstBranches"/>, counts the ternary first branches the
/// parse position is in, where a
/// <c>:</c> may close the branch; <see cref="EnteringBrackets"/> clears it.
/// </para>
/// <list type="bullet">
///   <item>
///     <see cref="IsSoftTerminatorSuppressed"/> — newline-as-terminator is
///     suppressed inside <c>(</c> or <c>[</c> so multi-line argument lists and
///     array literals work.
///   </item>
///   <item>
///     <see cref="IsTrailingLambdaSuppressed"/> — a <c>{</c> after a callable
///     in a top-level condition expression is the construct's body, not a
///     trailing-lambda call. Suppression is lifted inside brackets, where the
///     enclosing <c>(</c> already disambiguates the construct's body.
///   </item>
/// </list>
/// <para>
/// Default construction (<c>default(ExpressionContext)</c>) is the top-level,
/// non-condition state. Use <see cref="Default"/> at expression-parse entry
/// points called from statement-side or declaration-side parsing.
/// </para>
/// </remarks>
internal readonly struct ExpressionContext
{
    /// <summary>
    /// Number of open expression brackets (<c>(</c> or <c>[</c>) currently
    /// surrounding the parse position.
    /// </summary>
    public int BracketDepth { get; }

    /// <summary>
    /// True when parsing the condition of <c>if</c> / <c>while</c> / <c>for</c> /
    /// <c>when</c>, where a top-level <c>{</c> starts the construct's body
    /// instead of a trailing lambda.
    /// </summary>
    public bool IsConditionPosition { get; }

    /// <summary>
    /// The number of ternary first branches (between a <c>?</c> and its <c>:</c>) the
    /// parse position is in, outside any brackets opened within them. Each may be
    /// closed by a <c>:</c>.
    /// </summary>
    public int OpenTernaryFirstBranches { get; }

    /// <summary>
    /// True when parsing within the first branch of a ternary
    /// (<see cref="OpenTernaryFirstBranches"/> is positive).
    /// </summary>
    public bool IsTernaryFirstBranch => OpenTernaryFirstBranches > 0;

    private ExpressionContext(int bracketDepth, bool isConditionPosition, int openTernaryFirstBranches = 0)
    {
        BracketDepth = bracketDepth;
        IsConditionPosition = isConditionPosition;
        OpenTernaryFirstBranches = openTernaryFirstBranches;
    }

    /// <summary>
    /// The default, top-level, non-condition state. Use at expression-parse
    /// entry points from statement-side or declaration-side methods.
    /// </summary>
    public static ExpressionContext Default => default;

    /// <summary>
    /// Returns a context with <see cref="IsConditionPosition"/> set to true.
    /// </summary>
    public ExpressionContext AsCondition() => new(BracketDepth, isConditionPosition: true, OpenTernaryFirstBranches);

    /// <summary>
    /// Returns a context with <see cref="BracketDepth"/> incremented by one, outside
    /// any ternary's first branch.
    /// </summary>
    public ExpressionContext EnteringBrackets() => new(BracketDepth + 1, IsConditionPosition);

    /// <summary>
    /// Returns a context with no open brackets and outside condition position, keeping
    /// <see cref="OpenTernaryFirstBranches"/>: for the operand of <c>return</c> or
    /// <c>throw</c> and the condition of <c>do … while</c>, which start afresh but have
    /// no closing delimiter, so they still end at an enclosing ternary's <c>:</c>.
    /// </summary>
    public ExpressionContext ToTopLevel() => new(0, isConditionPosition: false, OpenTernaryFirstBranches);

    /// <summary>
    /// Returns a context inside one more ternary first branch.
    /// </summary>
    public ExpressionContext InTernaryFirstBranch() => new(BracketDepth, IsConditionPosition, OpenTernaryFirstBranches + 1);

    /// <summary>
    /// Returns a context inside one fewer ternary first branch: the context of the
    /// second branch of the innermost enclosing ternary.
    /// </summary>
    public ExpressionContext LeavingTernaryFirstBranch() => new(BracketDepth, IsConditionPosition, Math.Max(0, OpenTernaryFirstBranches - 1));

    /// <summary>
    /// Soft-terminator suppression rule: a newline does not terminate the
    /// surrounding expression while we are inside <c>(</c> or <c>[</c>.
    /// </summary>
    public bool IsSoftTerminatorSuppressed => BracketDepth > 0;

    /// <summary>
    /// Trailing-lambda suppression rule: a <c>{</c> after a callable in
    /// top-level condition position is the construct's body, not a trailing
    /// lambda. Suppression is lifted inside brackets, where the enclosing
    /// <c>(</c> already disambiguates the construct's body.
    /// </summary>
    public bool IsTrailingLambdaSuppressed => IsConditionPosition && BracketDepth == 0;
}
