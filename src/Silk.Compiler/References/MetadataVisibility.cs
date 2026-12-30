using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>What the visibility of a .NET type or member means for a program, which is always another assembly.</summary>
/// <param name="Declared">The visibility of Silk that is closest to the declared one, also if no program can use the member.</param>
/// <param name="Keyword">The visibility as Silk writes it.</param>
internal readonly record struct MetadataVisibility(Visibility Declared, string Keyword)
{
    public static MetadataVisibility Public { get; } = new(Symbols.Visibility.Public);

    private MetadataVisibility(Visibility declared)
        : this(declared, declared.Keyword)
    {
    }

    /// <summary>Gets the visibility, or <see langword="null"/> if no program can use the member.</summary>
    public Visibility? Visibility => Declared == Symbols.Visibility.Public || Declared == Symbols.Visibility.Protected ? Declared : null;

    // 'protected internal' means 'protected' to another assembly.
    public static MetadataVisibility Of(MethodAttributes attributes) => (attributes & MethodAttributes.MemberAccessMask) switch
    {
        MethodAttributes.Public => Public,
        MethodAttributes.Family or MethodAttributes.FamORAssem => new(Symbols.Visibility.Protected),
        MethodAttributes.Assembly => new(Symbols.Visibility.Internal),
        MethodAttributes.FamANDAssem => new(Symbols.Visibility.Internal, "private protected"),
        _ => new(Symbols.Visibility.Private),
    };

    // The attributes of a field have the same values as those of a method.
    public static MetadataVisibility Of(FieldAttributes attributes) => Of((MethodAttributes)(attributes & FieldAttributes.FieldAccessMask));

    public static MetadataVisibility Of(TypeAttributes attributes) => Of((attributes & TypeAttributes.VisibilityMask) switch
    {
        TypeAttributes.Public or TypeAttributes.NestedPublic => MethodAttributes.Public,
        TypeAttributes.NestedFamily => MethodAttributes.Family,
        TypeAttributes.NestedFamORAssem => MethodAttributes.FamORAssem,
        TypeAttributes.NotPublic or TypeAttributes.NestedAssembly => MethodAttributes.Assembly,
        TypeAttributes.NestedFamANDAssem => MethodAttributes.FamANDAssem,
        _ => MethodAttributes.Private,
    });
}
