using System.Reflection.Metadata;

namespace Silk.Compiler.Emit;

/// <summary>A method that is called, with what the instruction pops and pushes.</summary>
/// <param name="Method">The method.</param>
/// <param name="ParameterCount">How many values are popped, with the receiver of an instance method.</param>
/// <param name="ReturnsValue">Whether a value is pushed. That of <c>newobj</c> is the new object.</param>
internal readonly record struct CallTarget(EntityHandle Method, int ParameterCount, bool ReturnsValue)
{
    /// <summary>
    /// Turns the target of a <c>newobj</c> into that of a <c>call</c> of the same constructor, which also pops the
    /// object.
    /// </summary>
    public CallTarget OnExistingObject() => new(Method, ParameterCount + 1, ReturnsValue: false);
}
