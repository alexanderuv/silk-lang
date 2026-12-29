using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The shape of <c>F$default</c>, the stub of a function <c>F</c> with defaults: it
/// takes <c>F</c>'s parameters and then one <c>Int</c> mask per 32 parameters, where
/// bit <c>i % 32</c> of mask <c>i / 32</c> is set when parameter <c>i</c> was omitted.
/// Callers that omit an argument pass the type's zero value for it. A constructor has
/// <c>init$default</c> instead, and a method that can be overridden a static <c>F$default</c>, which
/// only compute the defaults, and the caller then calls the function itself (runtime semantics 10.10).
/// </summary>
/// <remarks>
/// The defaults are in a method beside the function and not in its callers, so that a changed default can reach a caller
/// that is not compiled again. The one of a constructor needs no object, so it serves the creation of one and a call of
/// another constructor in a header alike.
/// </remarks>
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
    /// The stub of the function whose method is <paramref name="method"/>, which is not virtual. The stub shares
    /// the method's attributes, so it has the accessibility of its function, and its
    /// parameters, which carry no constant default since every caller passes them. It changes the
    /// struct exactly when the method may.
    /// </summary>
    public static EmittedMethod Define(EmittedMethod method)
        => new(
            method.Name + Suffix,
            method.Attributes,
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
        => DefineWithReferences("init", constructor, accessibility, self: []);

    /// <summary>
    /// The <c>F$default</c> of <paramref name="method"/>, which a subclass can override: a static method
    /// like the <c>init$default</c> of a constructor, which takes the object before the parameters.
    /// </summary>
    /// <param name="method">The method, which declares the defaults.</param>
    /// <param name="accessibility">The accessibility of the method.</param>
    public static EmittedMethod Define(MethodSymbol method, MethodAttributes accessibility)
        => DefineWithReferences(method.Name, method, accessibility, self: [new EmittedParameter("$self", method.DeclaringType)]);

    private static EmittedMethod DefineWithReferences(
        string name, FunctionSymbol function, MethodAttributes accessibility, ImmutableArray<EmittedParameter> self)
        => new(
            name + Suffix,
            accessibility | MethodAttributes.HideBySig | MethodAttributes.Static,
            [
                .. self,
                .. function.Parameters.Select(static parameter => new EmittedParameter(
                    parameter.Name, parameter.Type, ReferenceKind: parameter.HasDefault ? ReferenceKind.Ref : ReferenceKind.None)),
                .. DefineMasks(function.Parameters.Count),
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
