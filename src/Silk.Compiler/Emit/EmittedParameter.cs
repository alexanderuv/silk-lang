using System.Collections.Immutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// A parameter of an emitted method: its <paramref name="Name"/>, its <paramref name="Type"/>
/// and, when its default value is a constant, that <paramref name="Constant"/>, which
/// makes the parameter optional in metadata. With <paramref name="IsReference"/> it takes a
/// reference to a variable of the type.
/// </summary>
internal readonly record struct EmittedParameter(string Name, TypeSymbol Type, ConstantValue? Constant = null, bool IsReference = false)
{
    /// <summary>
    /// Gets the parameters of <paramref name="callable"/>. One whose default is a constant is
    /// optional in metadata and carries that constant, so C# callers can omit it.
    /// </summary>
    public static ImmutableArray<EmittedParameter> Of(BoundCallable callable)
        => [.. callable.Parameters.Select((parameter, i) => new EmittedParameter(parameter.Name, parameter.Type, callable.DefaultConstants[i]))];
}
