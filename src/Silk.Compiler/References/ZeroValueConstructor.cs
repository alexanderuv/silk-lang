using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The call <c>T()</c> of a .NET struct that declares no constructor without parameters. It gives the zero value, and
/// there is no method for it.
/// </summary>
internal sealed class ZeroValueConstructor(MetadataTypeSymbol type) : FunctionSymbol(type.SilkName, [], type)
{
    public override CallKind CallKind => CallKind.OtherAssembly;

    public override NamedTypeSymbol ContainingType { get; } = type;

    public override bool IsConstructor => true;
}
