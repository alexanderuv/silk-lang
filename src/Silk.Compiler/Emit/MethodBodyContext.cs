using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>What all method bodies of a module share.</summary>
internal sealed class MethodBodyContext(
    MetadataBuilder metadata,
    MethodBodyStreamEncoder bodies,
    MetadataReferences references,
    IReadOnlyDictionary<FunctionSymbol, CallTarget> functions,
    IReadOnlyDictionary<FunctionSymbol, CallTarget> defaultStubs,
    IReadOnlyDictionary<BackingFieldSymbol, FieldDefinitionHandle> backingFields)
{
    public MetadataBuilder Metadata { get; } = metadata;

    public MethodBodyStreamEncoder Bodies { get; } = bodies;

    public MetadataReferences References { get; } = references;

    public IReadOnlyDictionary<FunctionSymbol, CallTarget> Functions { get; } = functions;

    /// <summary>Gets what computes the defaults of each function and constructor that has some.</summary>
    public IReadOnlyDictionary<FunctionSymbol, CallTarget> DefaultStubs { get; } = defaultStubs;

    public IReadOnlyDictionary<BackingFieldSymbol, FieldDefinitionHandle> BackingFields { get; } = backingFields;
}
