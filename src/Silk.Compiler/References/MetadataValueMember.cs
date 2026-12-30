using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>A property, field or constant of a .NET type.</summary>
internal abstract class MetadataValueMember(
    MetadataTypeSymbol declaringType, string name, TypeSymbol type, TypeSymbol assignedType, bool isStatic, MemberObstacle? obstacle)
    : ValueMemberSymbol
{
    public MetadataTypeSymbol DeclaringType { get; } = declaringType;

    public override NamedTypeSymbol ContainingType => DeclaringType;

    public override string Name { get; } = name;

    protected override TypeSymbol WrittenType { get; } = type;

    public override TypeSymbol AssignedType { get; } = assignedType;

    public override bool IsStatic { get; } = isStatic;

    public override MemberObstacle? Obstacle { get; } = obstacle;

    /// <summary>Gets what the member says about null for the value that is read from it.</summary>
    public abstract ValueNullability Nullability { get; }

    public override bool IsNeverNull => Nullability == ValueNullability.NotNull;

    public override bool MayBeNull(TypeSymbol type) => Type.HasValue && Nullability == ValueNullability.Nullable;

    public abstract ImmutableArray<UsageNotice> UsageNotices { get; }
}
