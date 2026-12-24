using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of a class that the program declares, which are those of every <see cref="EmittedDeclaredType"/>.
/// </summary>
internal sealed class EmittedClass : EmittedDeclaredType
{
    /// <summary>
    /// Creates the definitions of a class.
    /// </summary>
    /// <param name="symbol">The class.</param>
    /// <param name="type">The class with its constructors.</param>
    /// <param name="methods">The methods that the program declares, and their stubs, whose bodies are emitted with those of the functions.</param>
    public EmittedClass(ClassSymbol symbol, BoundDeclaredType type, ImmutableArray<EmittedMethod> methods)
        : base(type)
    {
        // Runtime semantics 10.13.
        var extensibility = symbol.IsAbstract ? TypeAttributes.Abstract : symbol.CanBeExtended ? default : TypeAttributes.Sealed;
        Type = DefineType(
            TypeAttributes.AutoLayout | TypeAttributes.AnsiClass | TypeAttributes.BeforeFieldInit | extensibility,
            constructors: [],
            methods,
            symbol.BaseType ?? throw new UnreachableException($"The base class of '{symbol.Name}' is known."));
    }

    /// <inheritdoc/>
    public override EmittedType Type { get; }
}
