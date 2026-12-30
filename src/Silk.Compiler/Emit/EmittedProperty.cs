using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

internal sealed record EmittedProperty(string Name, TypeSymbol Type, EmittedMethod Getter, EmittedMethod? Setter)
{
    public ImmutableArray<byte> Annotation => Getter.ReturnAnnotation;
}
