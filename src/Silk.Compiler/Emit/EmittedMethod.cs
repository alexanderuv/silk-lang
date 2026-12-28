using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// A method the emitter defines: a MethodDef row of its declaring <see cref="EmittedType"/>,
/// which owns one Param row per parameter, after one for what it returns if it <see cref="HasReturnRow"/>.
/// </summary>
/// <remarks>
/// Definitions are told apart by identity, so <see cref="MetadataLayout"/> gives each
/// instance its own handle.
/// </remarks>
/// <param name="name">The method's name.</param>
/// <param name="attributes">The method's attributes.</param>
/// <param name="parameters">The method's parameters, in order.</param>
/// <param name="returnType">The method's return type; <c>Unit</c> and <c>Nothing</c> are <c>void</c>.</param>
internal sealed class EmittedMethod(
    string name,
    MethodAttributes attributes,
    ImmutableArray<EmittedParameter> parameters,
    TypeSymbol returnType)
{
    /// <summary>The method's name.</summary>
    public string Name { get; } = name;

    /// <summary>The method's attributes.</summary>
    public MethodAttributes Attributes { get; } = attributes;

    /// <summary>The method's parameters, in order.</summary>
    public ImmutableArray<EmittedParameter> Parameters { get; } = parameters;

    /// <summary>The method's return type; <c>Unit</c> and <c>Nothing</c> are <c>void</c>.</summary>
    public TypeSymbol ReturnType { get; } = returnType;

    /// <summary>Whether the method never returns, so that it has a <c>[DoesNotReturn]</c> (runtime semantics 10.5).</summary>
    public bool NeverReturns => ReturnType == TypeSymbol.Nothing;

    /// <summary>What the method says about null for what it returns (see <see cref="NullabilityAnnotation"/>).</summary>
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
    /// What most types in the signature say about null, for those without a <c>[Nullable]</c> of their own, or
    /// <see langword="null"/> if none of them needs it.
    /// </summary>
    public byte? NullableContext => NullabilityAnnotation.FindMostCommon([ReturnAnnotation, .. Parameters.Select(static parameter => parameter.Annotation)]);

    /// <summary>Whether what the method returns needs a Param row of its own, because it has a <c>[Nullable]</c>.</summary>
    public bool HasReturnRow => NullabilityAnnotation.IsNeeded(ReturnAnnotation, NullableContext);

    /// <summary>
    /// Whether this is an instance method of a struct that does not change it, a <c>readonly</c>
    /// member in C# (runtime semantics 11.4).
    /// </summary>
    public bool IsReadOnly { get; init; }
}
