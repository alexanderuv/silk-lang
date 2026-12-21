using System.Collections.Frozen;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The .NET types the compiler itself needs, found in the target's reference assemblies: those
/// that represent the primitive types, and those whose members the emitted code uses.
/// </summary>
internal sealed class CoreTypes
{
    // The full name of every type found here, in the order missing ones are reported.
    private static readonly (string Namespace, string Name)[] RequiredTypes =
    [
        ("System", "Object"),
        .. TypeSymbol.BuiltInTypes.Where(static type => type.HasValue).Select(GetMetadataName),
        ("System", "Console"),
        ("System", "Convert"),
        ("System", "IFormatProvider"),
        ("System.Globalization", "CultureInfo"),
        ("System.Runtime.CompilerServices", "CompilerGeneratedAttribute"),
    ];

    // The primitive type each of those that represent one stands for.
    private static readonly FrozenDictionary<(string Namespace, string Name), PrimitiveTypeSymbol> Primitives =
        TypeSymbol.BuiltInTypes.Where(static type => type.HasValue).ToFrozenDictionary(GetMetadataName);

    private readonly Dictionary<(string Namespace, string Name), MetadataTypeSymbol> _types;

    private CoreTypes(ReferenceSet references, Dictionary<(string Namespace, string Name), MetadataTypeSymbol> types)
    {
        References = references;
        _types = types;
    }

    /// <summary>Gets the assemblies the types were found in.</summary>
    public ReferenceSet References { get; }

    /// <summary>Gets <c>System.Object</c>.</summary>
    public MetadataTypeSymbol Object => _types[("System", "Object")];

    /// <summary>Gets <c>System.String</c>.</summary>
    public MetadataTypeSymbol String => GetPrimitive(TypeSymbol.String);

    /// <summary>Gets <c>System.Console</c>.</summary>
    public MetadataTypeSymbol Console => _types[("System", "Console")];

    /// <summary>Gets <c>System.Convert</c>.</summary>
    public MetadataTypeSymbol Convert => _types[("System", "Convert")];

    /// <summary>Gets <c>System.IFormatProvider</c>.</summary>
    public MetadataTypeSymbol FormatProvider => _types[("System", "IFormatProvider")];

    /// <summary>Gets <c>System.Globalization.CultureInfo</c>.</summary>
    public MetadataTypeSymbol CultureInfo => _types[("System.Globalization", "CultureInfo")];

    /// <summary>Gets <c>System.Runtime.CompilerServices.CompilerGeneratedAttribute</c>.</summary>
    public MetadataTypeSymbol CompilerGeneratedAttribute => _types[("System.Runtime.CompilerServices", "CompilerGeneratedAttribute")];

    /// <summary>
    /// Finds the types in <paramref name="references"/>.
    /// </summary>
    /// <returns>
    /// The types, or <see langword="null"/> if any is missing; each missing one is reported to
    /// <paramref name="diagnostics"/>.
    /// </returns>
    public static CoreTypes? Load(ReferenceSet references, DiagnosticBag diagnostics)
    {
        Dictionary<(string Namespace, string Name), MetadataTypeSymbol> types = [];
        foreach (var name in RequiredTypes)
        {
            if (references.FindType(name.Namespace, name.Name) is { } type)
                types.Add(name, type);
            else
                diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedType, default, $"{name.Namespace}.{name.Name}");
        }

        return types.Count == RequiredTypes.Length ? new CoreTypes(references, types) : null;
    }

    /// <summary>
    /// Gets the .NET type that represents <paramref name="type"/>, a primitive type that has a
    /// value, such as <c>System.Int32</c> for <c>Int</c>.
    /// </summary>
    public MetadataTypeSymbol GetPrimitive(PrimitiveTypeSymbol type) => _types[GetMetadataName(type)];

    /// <summary>
    /// Finds the primitive type that <paramref name="type"/> represents, such as <c>Int</c> for
    /// <c>System.Int32</c>.
    /// </summary>
    /// <returns>The primitive type, or <see langword="null"/> if the type represents none.</returns>
    public static PrimitiveTypeSymbol? FindPrimitive(MetadataTypeSymbol type)
        => type.DeclaringType is null ? Primitives.GetValueOrDefault((type.Namespace, type.MetadataName)) : null;

    /// <summary>
    /// Gets the namespace and name of the .NET type that represents <paramref name="type"/>, a
    /// primitive type that has a value.
    /// </summary>
    public static (string Namespace, string Name) GetMetadataName(PrimitiveTypeSymbol type) => ("System", type.SpecialType switch
    {
        SpecialType.Int8 => "SByte",
        SpecialType.Int16 => "Int16",
        SpecialType.Int => "Int32",
        SpecialType.Long => "Int64",
        SpecialType.UInt8 => "Byte",
        SpecialType.UInt16 => "UInt16",
        SpecialType.UInt32 => "UInt32",
        SpecialType.UInt64 => "UInt64",
        SpecialType.Float => "Single",
        SpecialType.Double => "Double",
        SpecialType.Char => "Char",
        SpecialType.String => "String",
        SpecialType.Bool => "Boolean",
        _ => throw new ArgumentException($"Type '{type.Name}' is not represented by a .NET type.", nameof(type)),
    });
}
