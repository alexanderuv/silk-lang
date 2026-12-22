using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A method of a struct, which the program declares in the body of the struct or the compiler
/// generates. It is called on a value of the struct, which is <c>self</c> in its body and in the
/// default values of its parameters.
/// </summary>
/// <param name="declaringType">The struct that has the method.</param>
/// <param name="name">The method's name.</param>
/// <param name="parameters">The method's parameters.</param>
/// <param name="returnType">The return type.</param>
/// <param name="declaration">The declaration, or <see langword="null"/> for a generated method.</param>
internal sealed class MethodSymbol(
    StructSymbol declaringType, string name, IReadOnlyList<ParameterSymbol> parameters, TypeSymbol returnType, FunctionDeclaration? declaration = null)
    : FunctionSymbol(name, parameters, returnType, intrinsic: null, declaration)
{
    /// <summary>Gets the struct that has the method.</summary>
    public StructSymbol DeclaringType { get; } = declaringType;

    /// <summary>
    /// Gets whether the method is declared <c>mutating</c>, so that it may change <c>self</c> and is
    /// called only on a struct that may change (rule 4.4).
    /// </summary>
    public bool IsMutating { get; } = HasModifier(declaration, ModifierKind.Mutating);

    /// <summary>
    /// Gets whether the method overrides one of <c>Any</c>: it is declared <c>override</c>, or
    /// generated in place of one that is (rule 4.4.6).
    /// </summary>
    public bool IsOverride { get; init; } = HasModifier(declaration, ModifierKind.Override);

    /// <summary>
    /// Gets whether the compiler generates the method and the program does not declare it.
    /// </summary>
    public bool IsGenerated => Declaration is null;

    /// <inheritdoc/>
    public override string DisplayName => $"{DeclaringType.Name}.{Name}";

    private static bool HasModifier(FunctionDeclaration? declaration, ModifierKind kind)
        => declaration?.Modifiers.Any(modifier => modifier.Kind == kind) ?? false;
}
