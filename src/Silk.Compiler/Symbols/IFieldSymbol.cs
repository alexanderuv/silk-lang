namespace Silk.Compiler.Symbols;

/// <summary>
/// A .NET field, or the backing field of a property that the program declares. A struct in it can change in place.
/// </summary>
internal interface IFieldSymbol
{
    /// <summary>Gets the name of the field in .NET.</summary>
    string Name { get; }

    TypeSymbol Type { get; }

    bool IsStatic { get; }

    /// <summary>Gets whether this is a constant, which has a value but no storage.</summary>
    bool IsConstant { get; }

    /// <summary>Gets whether only a constructor or initializer of the declaring type assigns the field.</summary>
    bool IsReadOnly { get; }

    /// <summary>Gets whether every read and write of the field must be a <c>volatile</c> one.</summary>
    bool IsVolatile { get; }
}
