using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The shape of <c>F$default</c>, the stub of a function <c>F</c> with defaults: it
/// takes <c>F</c>'s parameters and then one <c>Int</c> mask per 32 parameters, where
/// bit <c>i % 32</c> of mask <c>i / 32</c> is set when parameter <c>i</c> was omitted.
/// Callers that omit an argument pass the type's zero value for it.
/// </summary>
internal static class DefaultStub
{
    /// <summary>
    /// The suffix of the stub's name.
    /// </summary>
    public const string Suffix = "$default";

    /// <summary>
    /// The number of parameters each mask covers.
    /// </summary>
    private const int ParametersPerMask = 32;

    /// <summary>
    /// The stub of the function whose method is <paramref name="method"/>. The stub shares
    /// the method's attributes, so it has the accessibility of its function, and its
    /// parameters, which carry no constant default since every caller passes them.
    /// </summary>
    public static EmittedMethod Define(EmittedMethod method)
    {
        var parameters = ImmutableArray.CreateBuilder<EmittedParameter>();
        parameters.AddRange(method.Parameters.Select(static parameter => parameter with { Constant = null }));
        for (var mask = 0; mask < MaskCount(method.Parameters.Length); mask++)
            parameters.Add(new EmittedParameter($"$mask{mask}", TypeSymbol.Int));

        return new EmittedMethod(method.Name + Suffix, method.Attributes, parameters.DrainToImmutable(), method.ReturnType);
    }

    /// <summary>
    /// The number of masks the stub takes for <paramref name="parameterCount"/> parameters.
    /// </summary>
    public static int MaskCount(int parameterCount) => (parameterCount + ParametersPerMask - 1) / ParametersPerMask;

    /// <summary>
    /// The index of the mask that covers parameter <paramref name="ordinal"/>.
    /// </summary>
    public static int MaskOf(int ordinal) => ordinal / ParametersPerMask;

    /// <summary>
    /// The bit that marks parameter <paramref name="ordinal"/> as omitted, within its mask.
    /// </summary>
    public static int MaskBit(int ordinal) => 1 << (ordinal % ParametersPerMask);
}
