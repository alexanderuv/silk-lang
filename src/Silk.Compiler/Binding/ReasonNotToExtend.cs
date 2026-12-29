namespace Silk.Compiler.Binding;

/// <summary>
/// Why no class of the program can extend a type that is no interface.
/// </summary>
internal enum ReasonNotToExtend
{
    /// <summary>It is <c>Any</c>, which every class extends without listing it.</summary>
    AlwaysExtended,

    /// <summary>.NET does not allow subclasses of it, as of a delegate or enum.</summary>
    NotAllowed,

    /// <summary>It is a struct.</summary>
    Struct,

    /// <summary>It is a static .NET class.</summary>
    StaticClass,

    /// <summary>It is a class of a Silk library that is not <c>open</c>.</summary>
    NotOpen,

    /// <summary>It is a sealed .NET class.</summary>
    Sealed,

    /// <summary>It has no constructor that a subclass can call.</summary>
    NoConstructor,

    /// <summary>It is an abstract C# record, which requires a member that only another C# record can have.</summary>
    AbstractRecord,
}
