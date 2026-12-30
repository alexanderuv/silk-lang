namespace Silk.Compiler.Syntax;

/// <summary>What the code around an expression decides about how it is parsed.</summary>
internal readonly struct ExpressionContext
{
    /// <summary>
    /// The number of <c>(</c> and <c>[</c> that are open around the expression, within the innermost braces.
    /// </summary>
    public int BracketDepth { get; }

    /// <summary>
    /// Whether a body may follow the expression, as after a condition or the delegate of a base type.
    /// </summary>
    public bool IsConditionPosition { get; }

    private ExpressionContext(int bracketDepth, bool isConditionPosition)
    {
        BracketDepth = bracketDepth;
        IsConditionPosition = isConditionPosition;
    }

    public static ExpressionContext Default => default;

    public ExpressionContext AsCondition() => new(BracketDepth, isConditionPosition: true);

    public ExpressionContext EnteringBrackets() => new(BracketDepth + 1, IsConditionPosition);

    /// <summary>Whether a newline doesn't end the expression, because it is in brackets.</summary>
    public bool IsSoftTerminatorSuppressed => BracketDepth > 0;

    /// <summary>
    /// Whether a <c>{</c> starts the body after the expression and not a trailing lambda. In brackets, no body can
    /// start.
    /// </summary>
    public bool IsTrailingLambdaSuppressed => IsConditionPosition && BracketDepth == 0;
}
