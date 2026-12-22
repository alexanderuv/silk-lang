using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A method that the program declares in the body of a struct. It is called on a value of the
/// struct, which is <c>self</c> in its body and in the default values of its parameters.
/// </summary>
/// <param name="declaringType">The struct.</param>
/// <param name="name">The method's name.</param>
/// <param name="parameters">The method's parameters.</param>
/// <param name="returnType">The return type.</param>
/// <param name="declaration">The declaration.</param>
internal sealed class MethodSymbol(
    StructSymbol declaringType, string name, IReadOnlyList<ParameterSymbol> parameters, TypeSymbol returnType, FunctionDeclaration declaration)
    : FunctionSymbol(name, parameters, returnType, intrinsic: null, declaration)
{
    /// <summary>Gets the struct that declares the method.</summary>
    public StructSymbol DeclaringType { get; } = declaringType;

    /// <inheritdoc/>
    public override string DisplayName => $"{DeclaringType.Name}.{Name}";
}
