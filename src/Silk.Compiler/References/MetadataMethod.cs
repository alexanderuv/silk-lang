using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A method or constructor of a type declared in a referenced assembly. There is one instance
/// per method, so methods are told apart by identity.
/// </summary>
/// <param name="declaringType">The type that declares the method.</param>
/// <param name="name">The method's name, <c>.ctor</c> for a constructor.</param>
/// <param name="isStatic">Whether the method is called without an instance.</param>
/// <param name="parameterTypes">The types of the parameters, in order.</param>
/// <param name="returnType">The return type, <c>Unit</c> when the method returns <c>void</c>.</param>
internal sealed class MetadataMethod(
    MetadataTypeSymbol declaringType,
    string name,
    bool isStatic,
    ImmutableArray<TypeSymbol> parameterTypes,
    TypeSymbol returnType)
{
    /// <summary>Gets the type that declares the method.</summary>
    public MetadataTypeSymbol DeclaringType { get; } = declaringType;

    /// <summary>Gets the method's name, <c>.ctor</c> for a constructor.</summary>
    public string Name { get; } = name;

    /// <summary>Gets whether the method is called without an instance.</summary>
    public bool IsStatic { get; } = isStatic;

    /// <summary>Gets the types of the parameters, in order.</summary>
    public ImmutableArray<TypeSymbol> ParameterTypes { get; } = parameterTypes;

    /// <summary>Gets the return type, <c>Unit</c> when the method returns <c>void</c>.</summary>
    public TypeSymbol ReturnType { get; } = returnType;
}
