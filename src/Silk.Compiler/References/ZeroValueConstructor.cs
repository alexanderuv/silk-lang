using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The constructor call <c>T()</c> of a .NET struct that declares no constructor without
/// parameters, which gives the struct's zero value. It stands for no method.
/// </summary>
/// <param name="type">The struct.</param>
internal sealed class ZeroValueConstructor(MetadataTypeSymbol type) : FunctionSymbol(type.SilkName, [], type)
{
    /// <inheritdoc/>
    public override CallKind CallKind => CallKind.OtherAssembly;

    /// <inheritdoc/>
    public override NamedTypeSymbol ContainingType { get; } = type;

    /// <inheritdoc/>
    public override bool IsConstructor => true;
}
