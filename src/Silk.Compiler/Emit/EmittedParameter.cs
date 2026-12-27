using System.Collections.Immutable;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// A parameter of an emitted method: its <paramref name="Name"/>, its <paramref name="Type"/>
/// and, when its default value is a constant, that <paramref name="Constant"/>, which
/// makes the parameter optional in metadata. Unless <paramref name="ReferenceKind"/> is
/// <see cref="ReferenceKind.None"/>, it takes a reference to a variable of the type. The type is a platform type
/// (rule 7.16) if <paramref name="IsPlatform"/> says so.
/// </summary>
internal readonly record struct EmittedParameter(
    string Name, TypeSymbol Type, ConstantValue? Constant = null, ReferenceKind ReferenceKind = ReferenceKind.None, bool IsPlatform = false)
{
    /// <summary>What the parameter says about null (see <see cref="NullabilityAnnotation"/>).</summary>
    public ImmutableArray<byte> Annotation => NullabilityAnnotation.Of(Type, IsPlatform);

    /// <summary>
    /// Gets the parameters of <paramref name="function"/>, none of them optional in metadata. That of a
    /// setter has the name that .NET gives it, whatever the program calls it.
    /// </summary>
    public static ImmutableArray<EmittedParameter> Of(FunctionSymbol function)
        => [.. function.Parameters.Select(parameter => new EmittedParameter(
            function is AccessorSymbol ? AccessorSymbol.ValueParameterName : parameter.Name,
            parameter.Type,
            ReferenceKind: parameter.ReferenceKind,
            IsPlatform: parameter.HasPlatformType))];

    /// <summary>
    /// Gets the parameters of <paramref name="callable"/>. One whose default is a constant is
    /// optional in metadata and carries that constant, so C# callers can omit it.
    /// </summary>
    public static ImmutableArray<EmittedParameter> Of(BoundCallable callable) => Of(callable, callable);

    /// <summary>
    /// Gets the parameters of <paramref name="callable"/> as the other overload does, with the defaults of
    /// <paramref name="declaration"/>, which it may override.
    /// </summary>
    public static ImmutableArray<EmittedParameter> Of(BoundCallable callable, BoundCallable declaration)
        => [.. callable.Parameters.Select((parameter, i) => new EmittedParameter(parameter.Name, parameter.Type, declaration.DefaultConstants[i], IsPlatform: parameter.HasPlatformType))];

    /// <summary>
    /// Gets the parameters of <paramref name="callable"/>, which overrides or implements <paramref name="declaration"/>, a
    /// .NET method, with the constants of that. A default without a constant, such as that of a <c>Decimal</c>, is left out.
    /// </summary>
    public static ImmutableArray<EmittedParameter> Of(BoundCallable callable, MetadataMethod declaration)
        => [.. callable.Parameters.Select((parameter, i) => new EmittedParameter(
            parameter.Name, parameter.Type, declaration.Parameters[i] is { HasDefault: true } optional ? declaration.ReadDefault(optional).Constant : null, IsPlatform: parameter.HasPlatformType))];
}
