using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A member of a type declared in a referenced assembly that takes arguments, and so may be
/// overloaded: a method, a constructor or an indexer.
/// </summary>
/// <param name="name">The name of the member in metadata.</param>
/// <param name="parameters">The parameters.</param>
/// <param name="returnType">The type of the value it gives.</param>
/// <param name="declaringType">The type that declares it.</param>
/// <param name="obstacle">Why a program cannot use it, or <see langword="null"/> if it can.</param>
internal abstract class MetadataFunction(
    string name,
    ImmutableArray<ParameterSymbol> parameters,
    TypeSymbol returnType,
    MetadataTypeSymbol declaringType,
    MemberObstacle? obstacle) : FunctionSymbol(name, parameters, returnType)
{
    /// <inheritdoc/>
    public override CallKind CallKind => CallKind.OtherAssembly;

    /// <summary>Gets the type that declares the member.</summary>
    public MetadataTypeSymbol DeclaringType { get; } = declaringType;

    /// <summary>
    /// Gets why a program cannot use the member, or <see langword="null"/> if it can.
    /// </summary>
    public MemberObstacle? Obstacle { get; } = obstacle;

    /// <summary>
    /// Gets the name of the member in Silk, which for a constructor or an indexer is the
    /// keyword that declares one.
    /// </summary>
    public abstract string MemberName { get; }

    /// <summary>
    /// Gets the name with that of the declaring type, such as <c>Math.Max</c>.
    /// </summary>
    public override string DisplayName => $"{DeclaringType.SilkName}.{MemberName}";

    /// <summary>
    /// Reads what a call passes for <paramref name="parameter"/>, one that has a default, when it
    /// has no argument for it.
    /// </summary>
    public abstract ParameterDefault ReadDefault(ParameterSymbol parameter);
}
