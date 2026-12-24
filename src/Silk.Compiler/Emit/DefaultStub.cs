using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The shape of <c>F$default</c>, the stub of a function <c>F</c> with defaults: it
/// takes <c>F</c>'s parameters and then one <c>Int</c> mask per 32 parameters, where
/// bit <c>i % 32</c> of mask <c>i / 32</c> is set when parameter <c>i</c> was omitted.
/// Callers that omit an argument pass the type's zero value for it. A constructor has
/// <c>init$default</c> instead, which only computes the defaults (runtime semantics 10.10).
/// </summary>
internal static class DefaultStub
{
    /// <summary>
    /// The suffix of the stub's name.
    /// </summary>
    public const string Suffix = "$default";

    private const MethodAttributes InheritanceAttributes
        = MethodAttributes.Virtual | MethodAttributes.NewSlot | MethodAttributes.Abstract | MethodAttributes.Final | MethodAttributes.CheckAccessOnOverride;

    /// <summary>
    /// The number of parameters each mask covers.
    /// </summary>
    private const int ParametersPerMask = 32;

    /// <summary>
    /// The stub of the function whose method is <paramref name="method"/>. The stub shares
    /// the method's attributes, so it has the accessibility of its function, and its
    /// parameters, which carry no constant default since every caller passes them. It changes the
    /// struct exactly when the method may. It is not virtual: it calls the method, which runs the override.
    /// </summary>
    public static EmittedMethod Define(EmittedMethod method)
        => new(
            method.Name + Suffix,
            method.Attributes & ~InheritanceAttributes,
            [.. method.Parameters.Select(static parameter => parameter with { Constant = null }), .. DefineMasks(method.Parameters.Length)],
            method.ReturnType)
        {
            IsReadOnly = method.IsReadOnly,
        };

    /// <summary>
    /// The <c>init$default</c> of <paramref name="constructor"/>, a static method that takes its
    /// parameters, those with a default by reference, and the masks. It stores the default of
    /// each omitted parameter in the variable that the reference is to, and creates nothing.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <param name="accessibility">The accessibility of the constructor.</param>
    public static EmittedMethod Define(ConstructorSymbol constructor, MethodAttributes accessibility)
        => new(
            "init" + Suffix,
            accessibility | MethodAttributes.HideBySig | MethodAttributes.Static,
            [
                .. constructor.Parameters.Select(static parameter => new EmittedParameter(
                    parameter.Name, parameter.Type, ReferenceKind: parameter.HasDefault ? ReferenceKind.Ref : ReferenceKind.None)),
                .. DefineMasks(constructor.Parameters.Count),
            ],
            TypeSymbol.Unit);

    private static IEnumerable<EmittedParameter> DefineMasks(int parameterCount)
        => Enumerable.Range(0, MaskCount(parameterCount)).Select(static mask => new EmittedParameter($"$mask{mask}", TypeSymbol.Int));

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
