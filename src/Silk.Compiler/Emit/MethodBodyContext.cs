using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// What every method body of a module shares: where its IL and signatures go, and the
/// references and definitions its calls resolve to.
/// </summary>
/// <param name="Metadata">The module's metadata, which holds user strings and locals signatures.</param>
/// <param name="Bodies">The module's IL stream.</param>
/// <param name="References">The module's references to framework types and members.</param>
/// <param name="Functions">The method of each function.</param>
/// <param name="DefaultStubs">The <c>$default</c> stub of each function with defaults.</param>
internal sealed record MethodBodyContext(
    MetadataBuilder Metadata,
    MethodBodyStreamEncoder Bodies,
    MetadataReferences References,
    IReadOnlyDictionary<FunctionSymbol, CallTarget> Functions,
    IReadOnlyDictionary<FunctionSymbol, CallTarget> DefaultStubs);
