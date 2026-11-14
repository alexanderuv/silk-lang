using System.Globalization;
using Silk.Compiler.Binding;

namespace Silk.Compiler.Emit;

/// <summary>
/// Finds the compile-time constant of a parameter's default value, which the emitter
/// writes into metadata so that C# callers can omit the argument.
/// </summary>
internal static class DefaultConstant
{
    /// <summary>
    /// Gets the constant value of <paramref name="value"/>, a default already converted
    /// to its parameter's type, boxed as that type's CLR type; or <see langword="null"/>
    /// when it is not a constant. A constant is a literal (a negated numeric literal is
    /// one too), possibly converted implicitly to the parameter's type.
    /// </summary>
    public static object? Of(BoundExpression? value) => value switch
    {
        BoundLiteralExpression literal => literal.Value,
        BoundConversionExpression { Operand: var operand, Type.ClrType: { } clrType } when Of(operand) is { } constant
            => Convert.ChangeType(constant, clrType, CultureInfo.InvariantCulture),
        _ => null,
    };
}
