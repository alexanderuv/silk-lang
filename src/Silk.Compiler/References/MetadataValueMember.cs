using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A property, field or constant of a type declared in a referenced assembly.
/// </summary>
/// <remarks>
/// A member that a program cannot use has an <see cref="Obstacle"/>. Its type is then that of
/// <see cref="SignatureType.Type"/>.
/// </remarks>
internal abstract class MetadataValueMember(MetadataTypeSymbol declaringType, string name, TypeSymbol type, bool isStatic, MemberObstacle? obstacle)
    : ValueMemberSymbol
{
    /// <summary>Gets the type that declares the member.</summary>
    public MetadataTypeSymbol DeclaringType { get; } = declaringType;

    /// <inheritdoc/>
    public override NamedTypeSymbol ContainingType => DeclaringType;

    /// <summary>Gets the name of the member in metadata.</summary>
    public override string Name { get; } = name;

    /// <summary>Gets the name of the member in Silk, which for an indexer is the keyword that declares one.</summary>
    public virtual string MemberName => Name;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;

    /// <inheritdoc/>
    public override bool IsStatic { get; } = isStatic;

    /// <summary>Gets why a program cannot use the member, or <see langword="null"/> if it can.</summary>
    public MemberObstacle? Obstacle { get; } = obstacle;

    /// <summary>Gets what the member says about null for the value that is read from it.</summary>
    public abstract ValueNullability Nullability { get; }

    /// <inheritdoc/>
    public override bool HasPlatformType => Nullability == ValueNullability.Unannotated;

    /// <summary>Gets whether the member holds a reference and says that it may be null.</summary>
    public bool MayBeNull => Type.HasValue && Nullability == ValueNullability.Nullable;

    /// <summary>Gets what a program that uses the member is told.</summary>
    public abstract ImmutableArray<UsageNotice> UsageNotices { get; }
}
