using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>A type to emit. Two of them are the same only if they are the same object.</summary>
internal sealed class EmittedType(
    string @namespace,
    string name,
    TypeAttributes attributes,
    ImmutableArray<EmittedField> fields,
    ImmutableArray<EmittedMethod> methods,
    ImmutableArray<EmittedProperty> properties,
    TypeSymbol? baseType = null)
{
    public string Namespace { get; } = @namespace;

    public string Name { get; } = name;

    public TypeAttributes Attributes { get; } = attributes;

    public ImmutableArray<EmittedField> Fields { get; } = fields;

    public ImmutableArray<EmittedMethod> Methods { get; } = methods;

    public ImmutableArray<EmittedProperty> Properties { get; } = properties;

    /// <summary>
    /// What most members say about null, or <see langword="null"/> if none needs it. Only the others get an attribute
    /// of their own.
    /// </summary>
    public byte? NullableContext => NullabilityAnnotation.FindMostCommon(
    [
        .. Fields.Select(static own => own.Annotation),
        .. Properties.Select(static property => property.Annotation),
        .. Methods.Select(static method => method.NullableContext).OfType<byte>().Select(static value => ImmutableArray.Create(value)),
    ]);

    public TypeSymbol? BaseType { get; } = baseType;
}
