using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// A property the emitter defines: a Property row of its declaring <see cref="EmittedType"/>, and a
/// MethodSemantics row for each accessor, which is one of the type's methods.
/// </summary>
/// <param name="Name">The property's name.</param>
/// <param name="Type">The type of its value.</param>
/// <param name="Getter">The method that reads it.</param>
/// <param name="Setter">The method that assigns it, or <see langword="null"/>.</param>
internal sealed record EmittedProperty(string Name, TypeSymbol Type, EmittedMethod Getter, EmittedMethod? Setter)
{
    /// <summary>What the property says about null, which is the same as for its getter.</summary>
    public ImmutableArray<byte> Annotation => Getter.ReturnAnnotation;
}
