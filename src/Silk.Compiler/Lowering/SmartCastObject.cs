using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Finds the object that a smart-cast value of a value type was taken out of. A test never changes which object a value is, so a
/// conversion to a reference type gives that object, and boxes no copy of the value (rules 6.4.1 and 7.12.2).
/// </summary>
internal static class SmartCastObject
{
    /// <summary>
    /// Converts <paramref name="value"/>, which is lowered, to <paramref name="type"/>, a reference type, so that a smart-cast value stays
    /// the object that it is, also as the value of a branch or a block. Returns <see langword="null"/> if it is or ends in no such
    /// value: a value from a variable of a type <c>T?</c> has no object, and one that the program casts to its value type is a copy.
    /// </summary>
    public static BoundExpression? Find(BoundExpression value, TypeSymbol type)
    {
        if (!value.Type.IsValueType || value.Syntax is AsExpression)
            return null;

        switch (value)
        {
            case BoundCastExpression { Kind: CastKind.Known, Operand: var operand } cast:
                return operand.Type.IsValueType ? Find(operand, type) : new BoundCastExpression(cast.Syntax, operand, type);

            case BoundVariableExpression { Syntax: { } syntax, Variable.Object: { } @object }:
                return new BoundCastExpression(syntax, new BoundVariableExpression(syntax, @object), type);

            // That to 'T?', which a branch or a value next to one that may be null has. Any other changes the value.
            case BoundConversionExpression { Type: NullableTypeSymbol { UnderlyingType: var underlying }, Operand: var operand } when operand.Type == underlying:
                return Find(operand, type);

            case BoundIfExpression { Else: { } @else } conditional:
                var (then, otherwise) = (Find(conditional.Then, type), Find(@else, type));
                return then is null && otherwise is null ? null
                    : new BoundIfExpression(conditional.Syntax, conditional.Condition, then ?? Convert(conditional.Then), otherwise ?? Convert(@else), type);

            case BoundBlockExpression { Value: { } last } block:
                return Find(last, type) is { } found ? new BoundBlockExpression(block.Syntax, block.Statements, found) : null;

            default:
                return null;
        }

        // A branch that jumps has no value to convert.
        BoundExpression Convert(BoundExpression branch) => branch.Type.HasValue ? new BoundConversionExpression(branch, type) : branch;
    }
}
