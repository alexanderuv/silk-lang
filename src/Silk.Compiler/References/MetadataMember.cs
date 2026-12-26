using System.Reflection;

namespace Silk.Compiler.References;

/// <summary>
/// A member of a .NET type that a program names but cannot call: one that is not a method, or
/// a method that is not public.
/// </summary>
/// <param name="Name">The name of the member.</param>
/// <param name="Kind">What the member is.</param>
/// <param name="Visibility">The visibility as Silk writes it, <see cref="PublicVisibility"/> for a public member.</param>
/// <param name="IsStatic">Whether it is used through the type and not through a value, as a nested type is too.</param>
internal sealed record MetadataMember(string Name, MetadataMemberKind Kind, string Visibility, bool IsStatic)
{
    /// <summary>The <see cref="Visibility"/> of a public member.</summary>
    public const string PublicVisibility = "public";

    /// <summary>Gets whether every program can use the member.</summary>
    public bool IsPublic => Visibility == PublicVisibility;

    /// <summary>
    /// Gets the visibility of a method. <c>protected internal</c> means <c>protected</c> to
    /// another assembly (rule 4.5.6).
    /// </summary>
    public static string VisibilityOf(MethodAttributes attributes) => (attributes & MethodAttributes.MemberAccessMask) switch
    {
        MethodAttributes.Public => PublicVisibility,
        MethodAttributes.Family or MethodAttributes.FamORAssem => "protected",
        MethodAttributes.Assembly => "internal",
        MethodAttributes.FamANDAssem => "private protected",
        _ => "private",
    };

    /// <summary>
    /// Gets the visibility of a field, whose attributes have the same values as a method's.
    /// </summary>
    public static string VisibilityOf(FieldAttributes attributes)
        => VisibilityOf((MethodAttributes)(attributes & FieldAttributes.FieldAccessMask));

    /// <summary>
    /// Gets the visibility of a nested type.
    /// </summary>
    public static string VisibilityOf(TypeAttributes attributes) => VisibilityOf((attributes & TypeAttributes.VisibilityMask) switch
    {
        TypeAttributes.NestedPublic => MethodAttributes.Public,
        TypeAttributes.NestedFamily => MethodAttributes.Family,
        TypeAttributes.NestedFamORAssem => MethodAttributes.FamORAssem,
        TypeAttributes.NestedAssembly => MethodAttributes.Assembly,
        TypeAttributes.NestedFamANDAssem => MethodAttributes.FamANDAssem,
        _ => MethodAttributes.Private,
    });
}

/// <summary>
/// The kinds of <see cref="MetadataMember"/>.
/// </summary>
internal enum MetadataMemberKind
{
    /// <summary>A method that is not public.</summary>
    Method,

    /// <summary>A property, field or constant.</summary>
    PropertyOrField,

    /// <summary>An event.</summary>
    Event,

    /// <summary>A type declared inside the type.</summary>
    NestedType,

    /// <summary>A generic type declared inside the type.</summary>
    GenericNestedType,
}
