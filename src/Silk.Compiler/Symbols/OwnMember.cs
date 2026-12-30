namespace Silk.Compiler.Symbols;

/// <summary>
/// What a type itself declares under a name, also if no program can use it.
/// </summary>
/// <param name="IsStatic">Whether it is used through the type and not through a value, as a nested type is too.</param>
/// <param name="Visibility">The visibility, or <see langword="null"/> if no program can use the member.</param>
/// <param name="VisibilityKeyword">The visibility as Silk writes it, also if no program can use the member.</param>
/// <param name="Symbol">The member or type, or <see langword="null"/> for an event, a method that no program can use, and a generic type of .NET that is not public.</param>
internal sealed record OwnMember(
    NamedTypeSymbol DeclaringType, string Name, OwnMemberKind Kind, bool IsStatic, Visibility? Visibility, string VisibilityKeyword, Symbol? Symbol = null)
{
    public bool IsPublic => Visibility == Symbols.Visibility.Public;

    public bool IsNestedType => Kind is OwnMemberKind.NestedType or OwnMemberKind.GenericNestedType;

    public static OwnMember Of(MemberSymbol member) => Of(member, member.ContainingType!);

    /// <param name="member">The method or value.</param>
    /// <param name="type">The type that has it, which for a conversion is not the one that declares it.</param>
    public static OwnMember Of(MemberSymbol member, NamedTypeSymbol type) => new(
        type,
        member.Name,
        member is FunctionSymbol ? OwnMemberKind.Method : OwnMemberKind.PropertyOrField,
        member.IsStatic,
        member.Visibility,
        member.Visibility.Keyword,
        member);

    public static OwnMember Of(DeclaredTypeSymbol nested, ClassSymbol type) => new(
        type,
        nested.Name,
        nested.Declaration.TypeParameters is null ? OwnMemberKind.NestedType : OwnMemberKind.GenericNestedType,
        IsStatic: true,
        nested.Visibility,
        nested.Visibility.Keyword,
        nested);
}

internal enum OwnMemberKind
{
    Method,

    /// <summary>A property, field or constant.</summary>
    PropertyOrField,

    Event,

    /// <summary>A nested type that is not generic.</summary>
    NestedType,

    GenericNestedType,
}
