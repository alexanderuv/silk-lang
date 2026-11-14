using System.Reflection.Metadata;

namespace Silk.Compiler.Emit;

/// <summary>
/// A method a <c>call</c> instruction invokes, with the stack effect of the call:
/// it pops <paramref name="ParameterCount"/> arguments and, unless the method
/// returns <c>void</c>, pushes the result.
/// </summary>
internal readonly record struct CallTarget(EntityHandle Method, int ParameterCount, bool ReturnsValue);
