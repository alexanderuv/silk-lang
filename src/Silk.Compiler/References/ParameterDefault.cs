using System.Collections.Immutable;
using Silk.Compiler.Binding;

namespace Silk.Compiler.References;

/// <summary>
/// What a call passes for an optional .NET parameter that it leaves out. Without a value here, or with the constant
/// <c>null</c>, it is the zero value of the type of the parameter.
/// </summary>
/// <param name="CallerInfo">What the parameter is told about the call instead, if anything.</param>
/// <param name="ArgumentName">
/// The name of the parameter whose argument's text is passed, for <see cref="CallerInfo.ArgumentExpression"/>.
/// </param>
/// <param name="Constant">
/// The default value, if there is one. It can have another type that converts to that of the parameter, such as the
/// underlying type of an enum.
/// </param>
/// <param name="ConstructorArguments">
/// The arguments of the constructor that creates the default value of a <c>Decimal</c> or <c>DateTime</c>, if there is
/// one.
/// </param>
internal sealed record ParameterDefault(
    CallerInfo CallerInfo,
    string? ArgumentName,
    ConstantValue? Constant,
    ImmutableArray<ConstantValue> ConstructorArguments);

/// <summary>What a parameter with a caller-info attribute is told about the call.</summary>
internal enum CallerInfo
{
    /// <summary>Nothing: the parameter has no such attribute, or one that is not supported.</summary>
    None,

    LineNumber,

    /// <summary>The name of the member that has the call.</summary>
    MemberName,

    /// <summary>The source text of the argument of another parameter.</summary>
    ArgumentExpression,
}
