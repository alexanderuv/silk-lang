using System.Collections.Immutable;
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
/// <param name="isPlatform">Whether the field's type is a platform type (rule 7.16).</param>
internal sealed class EmittedField(string name, TypeSymbol type, FieldAttributes attributes, bool isPlatform = false)
{
    /// <summary>The field's name.</summary>
    public string Name { get; } = name;

    /// <summary>The field's type.</summary>
    public TypeSymbol Type { get; } = type;

    /// <summary>The field's attributes.</summary>
    public FieldAttributes Attributes { get; } = attributes;

    /// <summary>What the field says about null (see <see cref="NullabilityAnnotation"/>).</summary>
    public ImmutableArray<byte> Annotation { get; } = NullabilityAnnotation.Of(type, isPlatform);
}
