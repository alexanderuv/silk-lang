using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// A type the emitter defines: a TypeDef row, which owns the Field rows of its
/// <paramref name="fields"/>, the MethodDef rows of its <paramref name="methods"/> and the
/// Property rows of its <paramref name="properties"/>.
/// </summary>
/// <remarks>
/// Definitions are told apart by identity, so <see cref="MetadataLayout"/> gives each
/// instance its own handle.
/// </remarks>
/// <param name="namespace">The type's namespace, empty for none.</param>
/// <param name="name">The type's name.</param>
/// <param name="attributes">The type's attributes.</param>
/// <param name="fields">The type's fields, in definition order.</param>
/// <param name="methods">The type's methods, in definition order, accessors included.</param>
/// <param name="properties">The type's properties, in definition order.</param>
/// <param name="baseType">The type it derives from, or <see langword="null"/> for none.</param>
internal sealed class EmittedType(
    string @namespace,
    string name,
    TypeAttributes attributes,
    ImmutableArray<EmittedField> fields,
    ImmutableArray<EmittedMethod> methods,
    ImmutableArray<EmittedProperty> properties,
    TypeSymbol? baseType = null)
{
    /// <summary>The type's namespace, empty for none.</summary>
    public string Namespace { get; } = @namespace;

    /// <summary>The type's name.</summary>
    public string Name { get; } = name;

    /// <summary>The type's attributes.</summary>
    public TypeAttributes Attributes { get; } = attributes;

    /// <summary>The type's fields, in definition order.</summary>
    public ImmutableArray<EmittedField> Fields { get; } = fields;

    /// <summary>The type's methods, in definition order.</summary>
    public ImmutableArray<EmittedMethod> Methods { get; } = methods;

    /// <summary>The type's properties, in definition order.</summary>
    public ImmutableArray<EmittedProperty> Properties { get; } = properties;

    /// <summary>
    /// What most members say about null, for those without an attribute of their own, or <see langword="null"/> if none of
    /// them needs it.
    /// </summary>
    public byte? NullableContext => NullabilityAnnotation.FindMostCommon(
    [
        .. Fields.Select(static own => own.Annotation),
        .. Properties.Select(static property => property.Annotation),
        .. Methods.Select(static method => method.NullableContext).OfType<byte>().Select(static value => ImmutableArray.Create(value)),
    ]);

    /// <summary>
    /// The type it derives from, or <see langword="null"/> for none. It can be another type that the emitter
    /// defines, so it has a handle only once the layout is known.
    /// </summary>
    public TypeSymbol? BaseType { get; } = baseType;
}
