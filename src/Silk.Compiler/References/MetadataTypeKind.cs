namespace Silk.Compiler.References;

/// <summary>
/// What a .NET type is declared as.
/// </summary>
internal enum MetadataTypeKind
{
    /// <summary>A class that is neither abstract nor static, or a delegate.</summary>
    Class,

    /// <summary>A class that only its derived classes can create.</summary>
    AbstractClass,

    /// <summary>A class without instances, such as <c>System.Math</c>.</summary>
    StaticClass,

    /// <summary>An interface.</summary>
    Interface,

    /// <summary>A struct.</summary>
    Struct,

    /// <summary>An enum.</summary>
    Enum,
}
