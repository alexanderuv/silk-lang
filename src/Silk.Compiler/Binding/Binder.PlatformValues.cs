using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Platform values: those of .NET members that say nothing about null, and so may be null (section 7.5).
/// </summary>
internal sealed partial class Binder
{
    // The locals, functions and properties whose type is inferred from a platform value, and so is a platform type
    // too (rule 7.16), and the parameters of the setters of such properties.
    private readonly HashSet<ValueSymbol> _platformSymbols = [];

    /// <summary>
    /// Records whether the values of <paramref name="symbol"/>, whose type is inferred from <paramref name="value"/>,
    /// are platform values.
    /// </summary>
    private void RecordPlatformValue(ValueSymbol symbol, BoundExpression value)
    {
        if (IsPlatformValue(value))
            _platformSymbols.Add(symbol);
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> may be null because it comes from a .NET member that does not say whether
    /// it is. A conditional gives such a value if one of its branches does.
    /// </summary>
    private bool IsPlatformValue(BoundExpression value) => value switch
    {
        BoundFieldExpression { Field: MetadataField { Constant: null or { IsNull: true } } field } => IsPlatformMember(field.Nullability, field.DeclaringType),
        BoundFieldExpression { Field: BackingFieldSymbol { Property: var property } } => _platformSymbols.Contains(property),
        BoundCallExpression { Function: MetadataMethod method } => IsPlatformMember(method.ReturnNullability, method.DeclaringType),
        BoundCallExpression { Function: AccessorSymbol { Property: var property } } => _platformSymbols.Contains(property),
        BoundCallExpression { Function: var function } => _platformSymbols.Contains(function),
        // Silk cannot create an array yet, so also one from an assembly of Silk holds what .NET code put in it.
        BoundElementExpression { Array.Type: ArrayTypeSymbol array } => array.ElementNullability == ElementNullability.Unannotated,
        BoundVariableExpression { Variable: var variable } => _platformSymbols.Contains(variable),
        BoundParameterExpression { Parameter: var parameter } => _platformSymbols.Contains(parameter),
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
    private bool IsPlatformValue(FlexibleValue value) => value switch
    {
        SettledValue settled => IsPlatformValue(settled.Expression),
        FlexibleBlock block => block.Value is { } last && IsPlatformValue(last),
        PresentValue present => IsPlatformValue(present.Nullable),
        _ => Branches(value).Any(IsPlatformValue),
    };

    /// <summary>
    /// Gets whether a member of <paramref name="declaringType"/> with <paramref name="nullability"/> gives platform
    /// values. An assembly of Silk has no annotations yet, so its values count as not null, as most are. One whose type
    /// was inferred from a platform value may be null all the same, which only annotations can tell.
    /// </summary>
    private static bool IsPlatformMember(ValueNullability nullability, MetadataTypeSymbol declaringType)
        => nullability == ValueNullability.Unannotated && !declaringType.Assembly.IsSilk;
}
