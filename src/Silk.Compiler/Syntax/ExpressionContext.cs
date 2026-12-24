namespace Silk.Compiler.Syntax;

/// <summary>
/// Carries the parser's expression-positioning state. Threaded as an <c>in</c>
/// parameter through expression-side methods; never stored as parser field state.
/// Mutate by calling <see cref="AsCondition"/> or <see cref="EnteringBrackets"/>
/// and passing the new value to the recursive call.
/// </summary>
/// <remarks>
/// <para>
/// Two derived predicates collapse the (condition, bracket-depth) state into the
/// rules expression parsing actually consults:
/// </para>
/// <list type="bullet">
///   <item>
///     <see cref="IsSoftTerminatorSuppressed"/> — newline-as-terminator is
///     suppressed inside <c>(</c> or <c>[</c> so multi-line argument lists and
///     array literals work.
///   </item>
///   <item>
///     <see cref="IsTrailingLambdaSuppressed"/> — a <c>{</c> after a callable
///     in a top-level condition expression, or in the delegate of a base type,
///     is the construct's body, not a trailing-lambda call. Suppression is
///     lifted inside brackets, where the enclosing <c>(</c> already
///     disambiguates the construct's body.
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
    /// <c>when</c>, or the delegate of a base type, where a top-level <c>{</c>
    /// starts the construct's body instead of a trailing lambda.
    /// </summary>
    public bool IsConditionPosition { get; }

    /// <summary>
    /// True when parsing a condition of a <c>when</c> entry. No other entry can start before
    /// the <c>-></c> after it, so a line that starts with <c>.</c> always continues it.
    /// </summary>
    public bool IsWhenCondition { get; }

    private ExpressionContext(int bracketDepth, bool isConditionPosition, bool isWhenCondition)
    {
        BracketDepth = bracketDepth;
        IsConditionPosition = isConditionPosition;
        IsWhenCondition = isWhenCondition;
    }

    /// <summary>
    /// The default, top-level, non-condition state. Use at expression-parse
    /// entry points from statement-side or declaration-side methods.
    /// </summary>
    public static ExpressionContext Default => default;

    /// <summary>
    /// The top-level state in a condition of a <c>when</c> entry (<see cref="IsWhenCondition"/>).
    /// </summary>
    public static ExpressionContext WhenCondition => new(bracketDepth: 0, isConditionPosition: false, isWhenCondition: true);

    /// <summary>
    /// Returns a context with <see cref="IsConditionPosition"/> set to true.
    /// </summary>
    public ExpressionContext AsCondition() => new(BracketDepth, isConditionPosition: true, IsWhenCondition);

    /// <summary>
    /// Returns a context with <see cref="BracketDepth"/> incremented by one.
    /// </summary>
    public ExpressionContext EnteringBrackets() => new(BracketDepth + 1, IsConditionPosition, IsWhenCondition);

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
