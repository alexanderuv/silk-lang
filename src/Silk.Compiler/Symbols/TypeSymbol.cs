namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a type in the Silk type system.
/// </summary>
public sealed class TypeSymbol : Symbol
{
    /// <summary>
    /// The 32-bit integer type.
    /// </summary>
    public static readonly TypeSymbol Int = new("Int");

    /// <summary>
    /// The string type.
    /// </summary>
    public static readonly TypeSymbol String = new("String");

    /// <summary>
    /// The boolean type.
    /// </summary>
    public static readonly TypeSymbol Bool = new("Bool");

    /// <summary>
    /// The unit type (void).
    /// </summary>
    public static readonly TypeSymbol Unit = new("Unit");

    /// <summary>
    /// The error type used for error recovery during binding.
    /// </summary>
    public static readonly TypeSymbol Error = new("?");

    private TypeSymbol(string name)
    {
        Name = name;
    }

    /// <inheritdoc/>
    public override string Name { get; }
}
