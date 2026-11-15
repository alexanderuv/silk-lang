using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// A field the emitter defines: a Field row of its declaring <see cref="EmittedType"/>.
/// </summary>
/// <remarks>
/// Definitions are told apart by identity, so <see cref="MetadataLayout"/> gives each
/// instance its own handle.
/// </remarks>
/// <param name="name">The field's name.</param>
/// <param name="type">The field's type.</param>
/// <param name="attributes">The field's attributes.</param>
internal sealed class EmittedField(string name, TypeSymbol type, FieldAttributes attributes)
{
    /// <summary>The field's name.</summary>
    public string Name { get; } = name;

    /// <summary>The field's type.</summary>
    public TypeSymbol Type { get; } = type;

    /// <summary>The field's attributes.</summary>
    public FieldAttributes Attributes { get; } = attributes;
}
