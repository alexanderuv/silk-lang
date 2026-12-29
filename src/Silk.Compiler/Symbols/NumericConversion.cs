using System.Collections.Frozen;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A member that converts a number to another numeric type explicitly, such as <c>ToInt()</c>.
/// The compiler supplies it: the .NET type of the number does not have it.
/// </summary>
internal sealed class NumericConversion : FunctionSymbol
{
    private static readonly FrozenDictionary<string, PrimitiveTypeSymbol> Targets =
        TypeSymbol.BuiltInTypes.Where(static type => type.IsNumeric).ToFrozenDictionary(NameFor, StringComparer.Ordinal);

    private NumericConversion(TypeSymbol source, PrimitiveTypeSymbol target)
        : base(NameFor(target), parameters: [], returnType: target, intrinsic: Symbols.Intrinsic.NumericConversion)
    {
        Source = source;
    }

    /// <summary>
    /// Gets the numeric type that has the member.
    /// </summary>
    public TypeSymbol Source { get; }

    /// <summary>
    /// Gets the name with that of the type that has the member, such as <c>Long.ToInt</c>.
    /// </summary>
    public override string DisplayName => $"{Source.Name}.{Name}";

    /// <inheritdoc/>
    public override bool IsStatic => false;

    /// <summary>
    /// Gets the name of the member that converts to the numeric type <paramref name="target"/>.
    /// </summary>
    public static string NameFor(TypeSymbol target) => $"To{target.Name}";

    /// <summary>
    /// Gets the names of the conversion members of <paramref name="source"/>.
    /// </summary>
    public static IEnumerable<string> NamesFor(TypeSymbol source) => source.IsNumeric ? Targets.Keys : [];

    /// <summary>
    /// Finds the conversion member <paramref name="name"/> of <paramref name="source"/>.
    /// </summary>
    /// <returns>The member, or <see langword="null"/> if it is not one or the type is not numeric.</returns>
    public static NumericConversion? Find(TypeSymbol source, string name)
        => source.IsNumeric && Targets.TryGetValue(name, out var target) ? new NumericConversion(source, target) : null;
}
