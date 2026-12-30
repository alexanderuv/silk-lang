using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>A method to emit. Two of them are the same only if they are the same object.</summary>
internal sealed class EmittedMethod(
    string name,
    MethodAttributes attributes,
    ImmutableArray<EmittedParameter> parameters,
    TypeSymbol returnType)
{
    public string Name { get; } = name;

    public MethodAttributes Attributes { get; } = attributes;

    public ImmutableArray<EmittedParameter> Parameters { get; } = parameters;

    public TypeSymbol ReturnType { get; } = returnType;

    /// <summary>Whether the method never returns, so that it gets a <c>[DoesNotReturn]</c>.</summary>
    public bool NeverReturns => ReturnType == TypeSymbol.Nothing;

    public ImmutableArray<byte> ReturnAnnotation
    {
        get
        {
            if (field.IsDefault)
                field = NullabilityAnnotation.Of(ReturnType);
            return field;
        }
    }

    /// <summary>
    /// What most types in the signature say about null, or <see langword="null"/> if none needs it. Only the others get
    /// a <c>[Nullable]</c>.
    /// </summary>
    public byte? NullableContext => NullabilityAnnotation.FindMostCommon([ReturnAnnotation, .. Parameters.Select(static parameter => parameter.Annotation)]);

    /// <summary>Whether what the method returns needs a row of its own, because it has a <c>[Nullable]</c>.</summary>
    public bool HasReturnRow => NullabilityAnnotation.IsNeeded(ReturnAnnotation, NullableContext);

    /// <summary>Whether this is a method of a struct that does not change it.</summary>
    public bool IsReadOnly { get; init; }
}
