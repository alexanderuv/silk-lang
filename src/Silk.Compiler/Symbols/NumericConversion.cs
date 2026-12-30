using System.Collections.Frozen;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A member that converts a number to another numeric type, such as <c>ToInt()</c>. The compiler supplies it, because
/// the .NET type does not have it.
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

    /// <summary>Gets the numeric type that has the member.</summary>
    public TypeSymbol Source { get; }

    public override string DisplayName => $"{Source.Name}.{Name}";

    public override bool IsStatic => false;

    public static string NameFor(TypeSymbol target) => $"To{target.Name}";

    public static IEnumerable<string> NamesFor(TypeSymbol source) => source.IsNumeric ? Targets.Keys : [];

    public static NumericConversion? Find(TypeSymbol source, string name)
        => source.IsNumeric && Targets.TryGetValue(name, out var target) ? new NumericConversion(source, target) : null;
}
