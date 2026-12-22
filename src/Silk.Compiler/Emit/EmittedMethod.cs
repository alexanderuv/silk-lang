using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// A method the emitter defines: a MethodDef row of its declaring <see cref="EmittedType"/>,
/// which owns one Param row per parameter.
/// </summary>
/// <remarks>
/// Definitions are told apart by identity, so <see cref="MetadataLayout"/> gives each
/// instance its own handle.
/// </remarks>
/// <param name="name">The method's name.</param>
/// <param name="attributes">The method's attributes.</param>
/// <param name="parameters">The method's parameters, in order.</param>
/// <param name="returnType">The method's return type; <c>Unit</c> is <c>void</c>.</param>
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

    /// <summary>The method's return type; <c>Unit</c> is <c>void</c>.</summary>
    public TypeSymbol ReturnType { get; } = returnType;

    /// <summary>
    /// Whether this is an instance method of a struct that does not change it, a <c>readonly</c>
    /// member in C# (runtime semantics 11.4).
    /// </summary>
    public bool IsReadOnly { get; init; }
}
