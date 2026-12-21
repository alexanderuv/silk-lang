using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A public property, field or constant of a type declared in a referenced assembly. There is
/// one instance per member, so members are told apart by identity.
/// </summary>
/// <remarks>
/// A member that a program cannot use has an <see cref="Obstacle"/>. Its type is then that of
/// <see cref="SignatureType.Type"/>.
/// </remarks>
internal abstract class MetadataValueMember(MetadataTypeSymbol declaringType, string name, TypeSymbol type, bool isStatic, MemberObstacle? obstacle)
{
    /// <summary>Gets the type that declares the member.</summary>
    public MetadataTypeSymbol DeclaringType { get; } = declaringType;

    /// <summary>Gets the name of the member in metadata.</summary>
    public string Name { get; } = name;

    /// <summary>Gets the name of the member in Silk, which for an indexer is the keyword that declares one.</summary>
    public virtual string MemberName => Name;

    /// <summary>Gets the type of the member's value.</summary>
    public TypeSymbol Type { get; } = type;

    /// <summary>Gets whether the member is used without an instance.</summary>
    public bool IsStatic { get; } = isStatic;

    /// <summary>Gets why a program cannot use the member, or <see langword="null"/> if it can.</summary>
    public MemberObstacle? Obstacle { get; } = obstacle;

    /// <summary>Gets whether the member holds a reference and says that it may be null.</summary>
    public abstract bool MayBeNull { get; }

    /// <summary>Gets what the member is, as an error says it: a property, a field or a constant.</summary>
    public abstract string KindName { get; }

    /// <summary>Gets what a program that uses the member is told.</summary>
    public abstract ImmutableArray<UsageNotice> UsageNotices { get; }
}
