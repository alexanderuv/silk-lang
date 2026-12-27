using System.Collections.Immutable;
using Silk.Compiler.Binding;

namespace Silk.Compiler.References;

/// <summary>
/// What a call passes for an optional .NET parameter that it leaves out (rule 10.4.4).
/// </summary>
/// <param name="CallerInfo">What the parameter is told about the call instead, if anything.</param>
/// <param name="ArgumentName">
/// The name of the parameter whose argument's text is passed, for <see cref="CallerInfo.ArgumentExpression"/>.
/// </param>
/// <param name="Constant">
/// The default value, or <see langword="null"/>. Its type can be another one that converts to
/// the parameter's: that of an enum value is the underlying type, and C# writes the value in a
/// <c>[DefaultParameterValue]</c> as it is.
/// </param>
/// <param name="ConstructorArguments">
/// The arguments of the constructor that creates the default value of a <c>Decimal</c> or
/// <c>DateTime</c>, which metadata has no constants of, or none.
/// </param>
/// <remarks>
/// Without constructor arguments, the default is the zero value of the parameter's type if there is no constant or it
/// is <c>null</c>. That is <c>null</c> for a reference type or a nullable one, and C# writes it so for any struct.
/// </remarks>
internal sealed record ParameterDefault(
    CallerInfo CallerInfo,
    string? ArgumentName,
    ConstantValue? Constant,
    ImmutableArray<ConstantValue> ConstructorArguments);

/// <summary>
/// What a parameter with a caller-info attribute is told about the call.
/// </summary>
internal enum CallerInfo
{
    /// <summary>Nothing: the parameter has no such attribute, or one that is not supported yet.</summary>
    None,

    /// <summary>The line of the call.</summary>
    LineNumber,

    /// <summary>The name of the member that has the call.</summary>
    MemberName,

    /// <summary>The source text of the argument of another parameter.</summary>
    ArgumentExpression,
}
