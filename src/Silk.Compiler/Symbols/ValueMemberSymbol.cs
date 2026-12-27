using System.Collections.Immutable;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A member of a type that has a value: a property of a type the program declares, or, as a
/// <see cref="References.MetadataValueMember"/>, a .NET property, field or constant. There is one
/// instance per member, so members are told apart by identity.
/// </summary>
internal abstract class ValueMemberSymbol : ValueSymbol
{
    /// <summary>Gets the type of the member's value.</summary>
    public abstract TypeSymbol Type { get; }

    /// <summary>
    /// Gets the type of the values that can be assigned to the member. It is <see cref="Type"/>, except that an attribute of a
    /// .NET member can say that only one of the two may be null (rule 10.1.1).
    /// </summary>
    public virtual TypeSymbol AssignedType => Type;

    /// <summary>Gets whether the member is used without an instance.</summary>
    public abstract bool IsStatic { get; }

    /// <summary>Gets what the member is, as an error says it: a property, a field or a constant.</summary>
    public abstract string KindName { get; }

    /// <summary>
    /// Gets the method that reads the member, or <see langword="null"/> if it is no property, or one that a subclass
    /// cannot read.
    /// </summary>
    public virtual FunctionSymbol? GetMethod => null;

    /// <summary>
    /// Gets the method that assigns the member, or <see langword="null"/> if it is no property, or one that a subclass
    /// cannot assign.
    /// </summary>
    public virtual FunctionSymbol? SetMethod => null;

    /// <summary>
    /// Gets whether the member is a property with a setter, which an override needs too (rule 4.9.5).
    /// </summary>
    public virtual bool HasSetter => SetMethod is not null;

    /// <summary>Gets where the member can be used, and read.</summary>
    public virtual Visibility Visibility => Visibility.Public;

    /// <summary>Gets where the member can be assigned if it <see cref="HasSetter"/>.</summary>
    public virtual Visibility SetterVisibility => Visibility;

    /// <summary>
    /// Gets whether the member is a property without a body, which subclasses or implementing types supply.
    /// </summary>
    public virtual bool IsAbstract => false;

    /// <summary>
    /// Gets the interface properties that this one implements in the interfaces that its class or struct has, or overrides
    /// in those that its interface extends. One of a class may also override one of a base class.
    /// </summary>
    public virtual ImmutableArray<ValueMemberSymbol> Implemented => [];
}
