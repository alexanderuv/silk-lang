using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Binding;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of an interface that the program declares: its methods, and its properties, which have no backing
/// fields. It has no base type (runtime semantics 10.13).
/// </summary>
internal sealed class EmittedInterface : EmittedDeclaredType
{
    /// <summary>
    /// Creates the definitions of an interface.
    /// </summary>
    /// <param name="type">The interface, which has no constructors.</param>
    /// <param name="methods">The methods that the program declares.</param>
    public EmittedInterface(BoundDeclaredType type, ImmutableArray<EmittedMethod> methods)
        : base(type)
        => Type = DefineType(
            TypeAttributes.AutoLayout | TypeAttributes.AnsiClass | TypeAttributes.Interface | TypeAttributes.Abstract,
            constructors: [],
            methods,
            baseType: null);

    /// <inheritdoc/>
    public override EmittedType Type { get; }
}
