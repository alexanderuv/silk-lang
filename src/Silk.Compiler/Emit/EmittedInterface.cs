using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Binding;

namespace Silk.Compiler.Emit;

internal sealed class EmittedInterface : EmittedDeclaredType
{
    public EmittedInterface(BoundDeclaredType type, ImmutableArray<EmittedMethod> methods)
        : base(type)
        => Type = DefineType(
            TypeAttributes.AutoLayout | TypeAttributes.AnsiClass | TypeAttributes.Interface | TypeAttributes.Abstract,
            constructors: [],
            methods,
            baseType: null);

    public override EmittedType Type { get; }
}
