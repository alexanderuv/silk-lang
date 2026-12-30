using System.Reflection;

namespace Silk.Compiler.References;

/// <summary>
/// A member of a .NET type that a program names but cannot call: one that is not a method, or a method that is not
/// public.
/// </summary>
/// <param name="Visibility">The visibility as Silk writes it.</param>
/// <param name="IsStatic">Whether it is used through the type and not through a value, as a nested type is too.</param>
internal sealed record MetadataMember(string Name, MetadataMemberKind Kind, string Visibility, bool IsStatic)
{
    public const string PublicVisibility = "public";

    public bool IsPublic => Visibility == PublicVisibility;

    // 'protected internal' means 'protected' to another assembly.
    public static string VisibilityOf(MethodAttributes attributes) => (attributes & MethodAttributes.MemberAccessMask) switch
    {
        MethodAttributes.Public => PublicVisibility,
        MethodAttributes.Family or MethodAttributes.FamORAssem => "protected",
        MethodAttributes.Assembly => "internal",
        MethodAttributes.FamANDAssem => "private protected",
        _ => "private",
    };

    // The attributes of a field have the same values as those of a method.
    public static string VisibilityOf(FieldAttributes attributes)
        => VisibilityOf((MethodAttributes)(attributes & FieldAttributes.FieldAccessMask));

    /// <summary>Gets the visibility of a nested type.</summary>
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

internal enum MetadataMemberKind
{
    /// <summary>A method that is not public.</summary>
    Method,

    /// <summary>A property, field or constant.</summary>
    PropertyOrField,

    Event,

    /// <summary>A nested type that is not generic.</summary>
    NestedType,

    GenericNestedType,
}
