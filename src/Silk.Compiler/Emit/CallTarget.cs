using System.Reflection.Metadata;

namespace Silk.Compiler.Emit;

/// <summary>
/// A method that <c>call</c>, <c>callvirt</c> or <c>newobj</c> invokes, with the stack effect of
/// the instruction: it pops <paramref name="ParameterCount"/> arguments, the receiver of an
/// instance method included, and pushes the result unless <paramref name="ReturnsValue"/> is
/// <see langword="false"/>. The result of <c>newobj</c> is the object it creates.
/// </summary>
internal readonly record struct CallTarget(EntityHandle Method, int ParameterCount, bool ReturnsValue)
{
    /// <summary>
    /// Converts the target of a <c>newobj</c> into that of a <c>call</c> of the same constructor. The
    /// <c>call</c> also pops the object that the constructor initializes, and pushes nothing.
    /// </summary>
    public CallTarget OnExistingObject() => new(Method, ParameterCount + 1, ReturnsValue: false);
}
