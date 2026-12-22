using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// What every method body of a module shares: where its IL and signatures go, and the
/// references and definitions its calls resolve to.
/// </summary>
/// <param name="metadata">The module's metadata, which holds user strings and locals signatures.</param>
/// <param name="bodies">The module's IL stream.</param>
/// <param name="references">The module's references to framework types and members.</param>
/// <param name="functions">The method of each function, constructor and accessor.</param>
/// <param name="defaultStubs">The <c>$default</c> stub of each function, and the <c>init$default</c> of each constructor, with defaults.</param>
/// <param name="backingFields">The field of each property that the program declares.</param>
internal sealed class MethodBodyContext(
    MetadataBuilder metadata,
    MethodBodyStreamEncoder bodies,
    MetadataReferences references,
    IReadOnlyDictionary<FunctionSymbol, CallTarget> functions,
    IReadOnlyDictionary<FunctionSymbol, CallTarget> defaultStubs,
    IReadOnlyDictionary<BackingFieldSymbol, FieldDefinitionHandle> backingFields)
{
    /// <summary>The module's metadata, which holds user strings and locals signatures.</summary>
    public MetadataBuilder Metadata { get; } = metadata;

    /// <summary>The module's IL stream.</summary>
    public MethodBodyStreamEncoder Bodies { get; } = bodies;

    /// <summary>The module's references to framework types and members.</summary>
    public MetadataReferences References { get; } = references;

    /// <summary>The method of each function, constructor and accessor.</summary>
    public IReadOnlyDictionary<FunctionSymbol, CallTarget> Functions { get; } = functions;

    /// <summary>The <c>$default</c> stub of each function, and the <c>init$default</c> of each constructor, with defaults.</summary>
    public IReadOnlyDictionary<FunctionSymbol, CallTarget> DefaultStubs { get; } = defaultStubs;

    /// <summary>The field of each property that the program declares.</summary>
    public IReadOnlyDictionary<BackingFieldSymbol, FieldDefinitionHandle> BackingFields { get; } = backingFields;
}
