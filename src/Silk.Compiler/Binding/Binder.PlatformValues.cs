using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Platform values: those of .NET members that say nothing about null, and so may be null (section 7.5).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether <paramref name="value"/> may be null because it comes from a .NET member that does not say whether
    /// it is. A conditional gives such a value if one of its branches does.
    /// </summary>
    private static bool IsPlatformValue(BoundExpression value) => value switch
    {
        BoundFieldExpression { Field: var field } => field is not MetadataField { Constant.IsNull: false } && field.HasPlatformType,
        BoundCallExpression { Function: var function } => function.HasPlatformType,
        // Silk cannot create an array yet, so also one from an assembly of Silk holds what .NET code put in it.
        BoundElementExpression { Array.Type: ArrayTypeSymbol array } => array.ElementNullability == ElementNullability.Unannotated,
        BoundVariableExpression { Variable: var variable } => variable.HasPlatformType,
        BoundParameterExpression { Parameter: var parameter } => parameter.HasPlatformType,
        BoundIfExpression { Else: { } @else } conditional => IsPlatformValue(conditional.Then) || IsPlatformValue(@else),
        BoundWhenExpression { Else: var @else } conditional
            => conditional.Entries.Any(entry => IsPlatformValue(entry.Body)) || @else is not null && IsPlatformValue(@else),
        BoundBlockExpression { Value: { } last } => IsPlatformValue(last),
        // The value on the left has been found not to be null.
        BoundNullCoalescingExpression { Right: var right } => IsPlatformValue(right),
        // Of a branch, to the type that the branches have in common.
        BoundConversionExpression conversion => IsPlatformValue(conversion.Operand),
        _ => false,
    };

    /// <summary>
    /// Gets whether <paramref name="value"/> ends in a value that is a platform value.
    /// </summary>
    private static bool IsPlatformValue(FlexibleValue value) => value switch
    {
        SettledValue settled => IsPlatformValue(settled.Expression),
        FlexibleBlock block => block.Value is { } last && IsPlatformValue(last),
        PresentValue present => IsPlatformValue(present.Nullable),
        _ => Branches(value).Any(IsPlatformValue),
    };
}
