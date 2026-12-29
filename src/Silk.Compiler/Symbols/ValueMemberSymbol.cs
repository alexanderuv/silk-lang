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
    /// .NET member can say that only one of the two may be null.
    /// </summary>
    public virtual TypeSymbol AssignedType => Type;

    /// <summary>
    /// Gets whether the member says that its value is never a null reference, so that one that may be does not fit it. A value
    /// type with <c>?</c> is a type of its own. A property without a getter gives no value, and a type with an error, which has
    /// been reported, says nothing.
    /// </summary>
    public virtual bool IsNeverNull => Type is not NullableTypeSymbol { IsValueType: false } && Type != TypeSymbol.Error;

    /// <summary>
    /// Gets whether the member holds a reference that may be null.
    /// </summary>
    /// <param name="type">
    /// Its type, which for a member of the program may only just have been inferred. One of a library knows it itself.
    /// </param>
    public virtual bool MayBeNull(TypeSymbol type) => type is NullableTypeSymbol { IsValueType: false };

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
    /// Gets whether the member is a property with a setter, which an override needs too.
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
    /// Gets the property of a base class that this one overrides, or <see langword="null"/> if there is none.
    /// </summary>
    public virtual ValueMemberSymbol? Overridden => null;

    /// <summary>
    /// Gets the interface properties that this one implements in the interfaces that its class or struct has, or overrides
    /// in those that its interface extends. One of a class may also override one of a base class.
    /// </summary>
    public virtual ImmutableArray<ValueMemberSymbol> Implemented => [];
}
