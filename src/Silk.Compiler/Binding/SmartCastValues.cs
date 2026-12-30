using Silk.Compiler.Symbols;
using static Silk.Compiler.Symbols.NullableTypeSymbol;

namespace Silk.Compiler.Binding;

/// <summary>What a smart-cast value is without the cast, and as each of the types that it has.</summary>
internal static class SmartCastValues
{
    /// <summary>
    /// Gets the read itself, with its declared type, that <paramref name="value"/> is a smart cast of, or
    /// <paramref name="value"/> if it is none.
    /// </summary>
    public static BoundExpression WithoutSmartCast(BoundExpression value) => value is BoundCastExpression { Kind: CastKind.Known } cast ? cast.Operand : value;

    /// <summary>
    /// Gets <paramref name="value"/>, and if it is a smart cast, or an <c>!!</c> of one, also the value that is cast as one of each
    /// other type that it has. It has the members of all of them, and one that its class has only for an
    /// interface can be used only through that.
    /// </summary>
    public static IEnumerable<BoundExpression> AsEachType(BoundExpression value) => value switch
    {
        BoundCastExpression { Kind: CastKind.Known, OtherTypes.IsEmpty: false } cast => cast.OtherTypes.Select(type => CastTo(cast, type)).Prepend(value),
        BoundNotNullExpression { Operand: BoundCastExpression { Kind: CastKind.Known, OtherTypes.IsEmpty: false } cast } check
            => cast.OtherTypes.Select(type => (BoundExpression)new BoundNotNullExpression(check.Syntax, CastTo(cast, type))).Prepend(value),
        _ => [value],
    };

    /// <summary>
    /// Gets what <paramref name="cast"/>, a smart cast, reads as one of <paramref name="type"/>, another type that it has.
    /// </summary>
    private static BoundExpression CastTo(BoundCastExpression cast, TypeSymbol type)
    {
        var target = cast.Type is NullableTypeSymbol ? MadeNullable(type) : type;
        return cast.Operand.Type.IsValueType ? new BoundConversionExpression(cast, target)
            : new BoundCastExpression(cast.Syntax, cast.Operand, target) { OtherTypes = cast.OtherTypes.Replace(type, cast.Type.NonNullable) };
    }
}
