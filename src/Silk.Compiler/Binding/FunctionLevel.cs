using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The functions a name refers to at one lookup level.
/// </summary>
internal readonly record struct FunctionLevel(LookupPosition Level, IEnumerable<FunctionSymbol> Functions);
