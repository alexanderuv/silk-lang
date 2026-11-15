using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// A parameter of an emitted method: its <paramref name="Name"/>, its <paramref name="Type"/>
/// and, when its default value is a constant, that <paramref name="Constant"/>, which
/// makes the parameter optional in metadata.
/// </summary>
internal readonly record struct EmittedParameter(string Name, TypeSymbol Type, ConstantValue? Constant = null);
