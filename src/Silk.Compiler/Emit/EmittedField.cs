using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>A field to emit. Two of them are the same only if they are the same object.</summary>
internal sealed class EmittedField(string name, TypeSymbol type, FieldAttributes attributes)
{
    public string Name { get; } = name;

    public TypeSymbol Type { get; } = type;

    public FieldAttributes Attributes { get; } = attributes;

    public ImmutableArray<byte> Annotation { get; } = NullabilityAnnotation.Of(type);
}
