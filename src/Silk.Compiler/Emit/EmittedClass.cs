using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of a class that the program declares, which are those of every <see cref="EmittedDeclaredType"/>.
/// </summary>
internal sealed class EmittedClass : EmittedDeclaredType
{
    /// <summary>
    /// Creates the definitions of a class.
    /// </summary>
    /// <param name="constructor">Its primary constructor.</param>
    /// <param name="methods">The methods that the program declares, and their stubs, whose bodies are emitted with those of the functions.</param>
    /// <param name="baseType">Its base class.</param>
    public EmittedClass(BoundConstructor constructor, ImmutableArray<EmittedMethod> methods, EntityHandle baseType)
        : base(constructor)
    {
        Type = DefineType(
            TypeAttributes.Public | TypeAttributes.AutoLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            constructors: [],
            methods,
            baseType);
    }

    /// <inheritdoc/>
    public override EmittedType Type { get; }
}
