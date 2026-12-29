using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Why a method or property does not fit another one that it overrides or implements. Several reasons can hold at once.
/// </summary>
[Flags]
internal enum Misfits
{
    /// <summary>It fits.</summary>
    None = 0,

    /// <summary>Its value is not one of the type of the other, whatever the two say about null.</summary>
    Type = 1 << 0,

    /// <summary>
    /// Its value may be null and that of the other may not, or only one of the two has the <c>?</c> of a value type. The types fit
    /// otherwise, or are a reason of their own.
    /// </summary>
    Null = 1 << 1,

    /// <summary>Its type is a more specific one, which only what is read may have. One of the two has a setter.</summary>
    SetterType = 1 << 2,

    /// <summary>
    /// The two say something else about null, which only what is read may do, such as never to be null where the other may be. One of
    /// the two has a setter.
    /// </summary>
    SetterNull = 1 << 3,

    /// <summary>It has no setter, or only one for the construction, and the other has one.</summary>
    Setter = 1 << 4,

    /// <summary>It has an accessor that not everybody can use, or no getter, and the other has that accessor.</summary>
    Visibility = 1 << 5,

    /// <summary>One of the types has an error, or is one that Silk does not have, so nothing is known about them.</summary>
    Unknown = 1 << 6,

    /// <summary>All that can be wrong with a type.</summary>
    AnyType = Type | Null | SetterType | SetterNull,
}

/// <summary>
/// Decides whether a member fits another one that it overrides or implements. The parameters are the same already, and nothing is
/// reported here.
/// </summary>
/// <remarks>
/// A member can return a more specific type. A property that can be assigned has the same type instead, also as far as null is
/// concerned: a value that was assigned through the one is read through the other.
/// </remarks>
internal static class MemberFit
{
    /// <summary>
    /// Finds everything that keeps <paramref name="member"/> from fitting <paramref name="other"/>.
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="type">Its type, which may only just have been inferred.</param>
    /// <param name="other">The method or property that it overrides or implements.</param>
    /// <param name="isSubtype">
    /// Gets whether a value of the first type is one of the second without being converted. The two are never the same.
    /// </param>
    public static Misfits Find(ValueSymbol member, TypeSymbol type, ValueSymbol other, Func<TypeSymbol, TypeSymbol, bool> isSubtype)
        => FindInAccessors(member, other) | FindInTypes(member, type, other, isSubtype) | FindInNulls(member, type, other);

    /// <summary>
    /// Gets whether <paramref name="member"/> says that its value is not null, so that one that may be null does not fit it. A
    /// property without a getter gives no value, and a type with an error, which has been reported, says nothing.
    /// </summary>
    public static bool IsNeverNull(ValueSymbol member) => member switch
    {
        MetadataMethod method => method.IsNeverNull,
        MetadataProperty property => property.GetMethod is MetadataMethod { IsNeverNull: true },
        _ => InterfaceMembers.TypeOf(member) is not NullableTypeSymbol and var type && type != TypeSymbol.Error,
    };

    /// <summary>
    /// Gets the types that .NET has for <paramref name="type"/>, that of <paramref name="member"/>, and for the one of
    /// <paramref name="other"/>. <c>Nothing</c> counts only as itself, except where a .NET class has the interface already: for
    /// .NET, it is only an attribute on <c>void</c>.
    /// </summary>
    public static (TypeSymbol Actual, TypeSymbol Expected) DotNetTypesOf(ValueSymbol member, TypeSymbol type, ValueSymbol other)
    {
        var expected = InterfaceMembers.TypeOf(other);
        return (type == TypeSymbol.Nothing || expected == TypeSymbol.Nothing)
                && !(member.ContainingType is MetadataTypeSymbol @class && other.ContainingType is MetadataTypeSymbol @interface && @class.Supertypes.Types.Contains(@interface))
            ? (type, expected)
            : (type.DotNetType, expected.DotNetType);
    }

    private static Misfits FindInAccessors(ValueSymbol member, ValueSymbol other)
    {
        if ((member, other) is not (ValueMemberSymbol property, ValueMemberSymbol expected))
            return Misfits.None;

        // Every property of Silk has a getter that is as visible as the property. An accessor of one is not asked for: it needs the
        // type, which may only just be being inferred.
        var misfits = property is MetadataProperty { GetMethod: null or { Visibility: not Visibility.Public } } && expected.GetMethod is not null ? Misfits.Visibility : Misfits.None;
        if (!expected.HasSetter)
            return misfits;

        return !property.HasSetter || property is MetadataProperty { Setter.Method.IsInitOnly: true } ? misfits | Misfits.Setter
            : property.SetterVisibility != Visibility.Public ? misfits | Misfits.Visibility
            : misfits;
    }

    private static Misfits FindInTypes(ValueSymbol member, TypeSymbol type, ValueSymbol other, Func<TypeSymbol, TypeSymbol, bool> isSubtype)
    {
        var (actual, expected) = DotNetTypesOf(member, type, other);
        if (actual == expected)
            return Misfits.None;
        if (IsUnknown(actual) || IsUnknown(expected))
            return Misfits.Unknown;
        if (!isSubtype(actual, expected))
        {
            // For .NET, a value type with '?' is a type of its own.
            (actual, expected) = (actual.NonNullable, expected.NonNullable);
            if (actual != expected && !isSubtype(actual, expected))
                return Misfits.Type;
            if ((type is NullableTypeSymbol) != (InterfaceMembers.TypeOf(other) is NullableTypeSymbol))
                return Misfits.Null;
        }

        return InterfaceMembers.HasSetter(member) || InterfaceMembers.HasSetter(other) ? Misfits.SetterType : Misfits.None;

        static bool IsUnknown(TypeSymbol compared) => compared == TypeSymbol.Error || compared == SignatureType.Unrepresentable;
    }

    private static Misfits FindInNulls(ValueSymbol member, TypeSymbol type, ValueSymbol other)
    {
        var expected = InterfaceMembers.TypeOf(other);
        if (expected == TypeSymbol.Error)
            return Misfits.None;
        if (MayBeNull(member, type) && IsNeverNull(other))
            return Misfits.Null;

        // Attributes can say something else about null for what is assigned than for what is read.
        if ((member, other) is (MetadataProperty { Setter.Method: { } setter } property, MetadataProperty { Setter.Method: { } implemented }))
            return property.OwnObstacle is null && setter.DiffersInVariables(implemented, []) ? Misfits.SetterNull : Misfits.None;

        // For another language, a setter that takes no null is no reason not to implement a property without one.
        var isCompared = InterfaceMembers.HasSetter(other) || InterfaceMembers.HasSetter(member) && !InterfaceMembers.IsOfOtherLanguage(member);
        return isCompared && type != expected && type.NonNullable == expected.NonNullable ? Misfits.SetterNull : Misfits.None;
    }

    private static bool MayBeNull(ValueSymbol member, TypeSymbol type) => member switch
    {
        MetadataMethod method => method.MayReturnNull,
        MetadataProperty property => property.MayBeNull,
        _ => type is NullableTypeSymbol { IsValueType: false },
    };
}
