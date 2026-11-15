namespace Silk.Compiler.Symbols;

/// <summary>
/// Base class for symbols named in expressions: variables, parameters and functions.
/// They live in a scope's value namespace, apart from types.
/// </summary>
internal abstract class ValueSymbol : Symbol;
