using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

internal sealed class EmittedClass : EmittedDeclaredType
{
    public EmittedClass(ClassSymbol symbol, BoundDeclaredType type, ImmutableArray<EmittedMethod> methods)
        : base(type)
    {
        var extensibility = symbol.IsAbstract ? TypeAttributes.Abstract : symbol.CanBeExtended ? default : TypeAttributes.Sealed;
        Type = DefineType(
            TypeAttributes.AutoLayout | TypeAttributes.AnsiClass | TypeAttributes.BeforeFieldInit | extensibility,
            constructors: [],
            methods,
            symbol.BaseType ?? throw new UnreachableException($"The base class of '{symbol.Name}' is known."));
    }

    public override EmittedType Type { get; }
}
