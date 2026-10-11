using System.Reflection.Metadata;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a type in the Silk type system.
/// </summary>
/// <remarks>
/// The built-in types are the single source of truth for everything the compiler
/// needs to know about a primitive: its .NET representation and signature encoding,
/// the names it is registered under, and its numeric classification. Adding a
/// primitive type means adding an entry here (plus binder rules for its literals
/// and operators); the emitter looks everything else up from the model.
/// </remarks>
public sealed class TypeSymbol : Symbol
{
    /// <summary>
    /// The 32-bit integer type.
    /// </summary>
    public static readonly TypeSymbol Int = new("Int", typeof(int), PrimitiveTypeCode.Int32, ToStringConversion.InvariantCulture);

    /// <summary>
    /// The string type.
    /// </summary>
    public static readonly TypeSymbol String = new("String", typeof(string), PrimitiveTypeCode.String, ToStringConversion.Identity);

    /// <summary>
    /// The boolean type.
    /// </summary>
    public static readonly TypeSymbol Bool = new("Bool", typeof(bool), PrimitiveTypeCode.Boolean, ToStringConversion.BoolKeyword);

    /// <summary>
    /// The unit type (void).
    /// </summary>
    public static readonly TypeSymbol Unit = new("Unit", typeof(void), signatureCode: null, ToStringConversion.None);

    /// <summary>
    /// The error type used for error recovery during binding.
    /// </summary>
    public static readonly TypeSymbol Error = new("?", clrType: null, signatureCode: null, ToStringConversion.None);

    private TypeSymbol(
        string name,
        Type? clrType,
        PrimitiveTypeCode? signatureCode,
        ToStringConversion toStringConversion,
        params string[] aliases)
    {
        Name = name;
        ClrType = clrType;
        SignatureCode = signatureCode;
        ToStringConversion = toStringConversion;
        Aliases = aliases;
    }

    /// <summary>
    /// Gets the built-in types that are registered in the global scope.
    /// </summary>
    public static IReadOnlyList<TypeSymbol> BuiltInTypes { get; } = new[] { Int, String, Bool, Unit };

    /// <inheritdoc/>
    public override string Name { get; }

    /// <summary>
    /// Gets the alternative names this type is also registered under (e.g. <c>Int32</c> for <c>Int</c>).
    /// </summary>
    public IReadOnlyList<string> Aliases { get; }

    /// <summary>
    /// Gets the .NET type this type maps to (<see cref="void"/> for <c>Unit</c>), or
    /// <see langword="null"/> for <see cref="Error"/>.
    /// </summary>
    public Type? ClrType { get; }

    /// <summary>
    /// Gets the code used to encode this type in metadata signatures, or
    /// <see langword="null"/> for types that have no value (<c>Unit</c>) or are erroneous.
    /// </summary>
    public PrimitiveTypeCode? SignatureCode { get; }

    /// <summary>
    /// Gets how a value of this type converts to a <c>String</c>.
    /// </summary>
    public ToStringConversion ToStringConversion { get; }

    /// <summary>
    /// Gets whether expressions of this type produce a value (every type except
    /// <c>Unit</c> and the error type).
    /// </summary>
    public bool HasValue => SignatureCode is not null;
}
