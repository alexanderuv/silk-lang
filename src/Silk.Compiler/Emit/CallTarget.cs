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
    /// Gets, for the target of the <c>newobj</c> that creates an object with a constructor, that of the
    /// <c>call</c> of the constructor on an object that exists, which returns nothing.
    /// </summary>
    public CallTarget OnExistingObject() => new(Method, ParameterCount + 1, ReturnsValue: false);
}
