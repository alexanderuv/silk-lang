using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>What the visibility of a .NET member means for a program, which is always another assembly.</summary>
/// <param name="Visibility">The visibility, or <see langword="null"/> if no program can use the member.</param>
/// <param name="Keyword">The visibility as Silk writes it.</param>
internal readonly record struct MetadataVisibility(Visibility? Visibility, string Keyword)
{
    public static MetadataVisibility Public { get; } = new(Symbols.Visibility.Public, Symbols.Visibility.Public.Keyword);

    // 'protected internal' means 'protected' to another assembly.
    public static MetadataVisibility Of(MethodAttributes attributes) => (attributes & MethodAttributes.MemberAccessMask) switch
    {
        MethodAttributes.Public => Public,
        MethodAttributes.Family or MethodAttributes.FamORAssem => new(Symbols.Visibility.Protected, Symbols.Visibility.Protected.Keyword),
        MethodAttributes.Assembly => new(null, Symbols.Visibility.Internal.Keyword),
        MethodAttributes.FamANDAssem => new(null, "private protected"),
        _ => new(null, Symbols.Visibility.Private.Keyword),
    };

    // The attributes of a field have the same values as those of a method.
    public static MetadataVisibility Of(FieldAttributes attributes) => Of((MethodAttributes)(attributes & FieldAttributes.FieldAccessMask));

    /// <summary>Gets the visibility of a nested type.</summary>
    public static MetadataVisibility Of(TypeAttributes attributes) => Of((attributes & TypeAttributes.VisibilityMask) switch
    {
        TypeAttributes.NestedPublic => MethodAttributes.Public,
        TypeAttributes.NestedFamily => MethodAttributes.Family,
        TypeAttributes.NestedFamORAssem => MethodAttributes.FamORAssem,
        TypeAttributes.NestedAssembly => MethodAttributes.Assembly,
        TypeAttributes.NestedFamANDAssem => MethodAttributes.FamANDAssem,
        _ => MethodAttributes.Private,
    });
}
