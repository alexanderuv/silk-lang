namespace Silk.Compiler.Symbols;

/// <summary>
/// A field that code reads and assigns, and that a struct in it changes in: a .NET one
/// (<see cref="References.MetadataField"/>), or the backing field of a property that the program
/// declares (<see cref="BackingFieldSymbol"/>).
/// </summary>
internal interface IFieldSymbol
{
    /// <summary>Gets the name of the field in .NET.</summary>
    string Name { get; }

    /// <summary>Gets the type of the field's value.</summary>
    TypeSymbol Type { get; }

    /// <summary>Gets whether the field is used without an instance.</summary>
    bool IsStatic { get; }

    /// <summary>Gets whether this is a constant, which has a value but no storage.</summary>
    bool IsConstant { get; }

    /// <summary>Gets whether only a constructor or initializer of the declaring type assigns the field.</summary>
    bool IsReadOnly { get; }

    /// <summary>Gets whether every read and write of the field must be a <c>volatile</c> one.</summary>
    bool IsVolatile { get; }
}
