namespace Silk.Compiler.References;

internal enum MetadataTypeKind
{
    /// <summary>A class that is neither abstract nor static, or a delegate.</summary>
    Class,

    AbstractClass,

    StaticClass,

    Interface,

    Struct,

    Enum,
}
