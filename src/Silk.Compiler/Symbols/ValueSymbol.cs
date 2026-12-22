namespace Silk.Compiler.Symbols;

/// <summary>
/// Base class for symbols named in expressions: variables, parameters, functions and properties.
/// They live in a scope's value namespace, apart from types.
/// </summary>
internal abstract class ValueSymbol : Symbol;
