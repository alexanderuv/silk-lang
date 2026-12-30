using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The method beside a function that computes the defaults a call omits. It is not in the callers, so that a changed
/// default reaches a caller that is not compiled again.
/// </summary>
/// <remarks>
/// It takes the parameters of the function and then an <c>Int</c> for every 32 of them, whose bits say which are omitted.
/// <c>F$default</c> also calls the function. That of a constructor, or of a method that can be overridden, only computes.
/// </remarks>
internal static class DefaultStub
{
    public const string Suffix = "$default";

    private const int ParametersPerMask = 32;

    /// <summary>Creates the stub of a function that is not virtual, which also calls it.</summary>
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
    /// Creates the stub of a constructor. It stores each default through a reference, so it serves <c>newobj</c> and a
    /// call in the header of another constructor alike.
    /// </summary>
    public static EmittedMethod Define(ConstructorSymbol constructor, MethodAttributes accessibility)
        => DefineWithReferences("init", constructor, accessibility, self: []);

    /// <summary>
    /// Creates the stub of a method that a subclass can override. It is static and takes the object first.
    /// </summary>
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

    public static int MaskCount(int parameterCount) => (parameterCount + ParametersPerMask - 1) / ParametersPerMask;

    public static int MaskOf(int ordinal) => ordinal / ParametersPerMask;

    public static int MaskBit(int ordinal) => 1 << (ordinal % ParametersPerMask);
}
