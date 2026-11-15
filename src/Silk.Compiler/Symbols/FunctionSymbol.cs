using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a function declaration in the symbol table.
/// </summary>
internal sealed class FunctionSymbol(
    string name,
    IReadOnlyList<ParameterSymbol> parameters,
    TypeSymbol returnType,
    bool isBuiltIn = false,
    FunctionDeclaration? declaration = null) : ValueSymbol
{
    /// <inheritdoc/>
    public override string Name { get; } = name;

    /// <summary>
    /// Gets the parameters of this function.
    /// </summary>
    public IReadOnlyList<ParameterSymbol> Parameters { get; } = parameters;

    /// <summary>
    /// Gets whether any parameter declares a default value, so the function is emitted
    /// with a <c>$default</c> stub that callers omitting arguments go through.
    /// </summary>
    public bool HasDefaults { get; } = parameters.Any(static parameter => parameter.HasDefault);

    /// <summary>
    /// Gets the return type of this function. For a function whose return type is
    /// inferred (<see cref="IsReturnTypeInferred"/>), this is the error type until the
    /// binder has bound its body.
    /// </summary>
    public TypeSymbol ReturnType { get; private set; } = returnType;

    /// <summary>
    /// Gets whether the return type is inferred from an expression body because the
    /// declaration has no return type annotation (spec 3.6).
    /// </summary>
    public bool IsReturnTypeInferred { get; private init; }

    /// <summary>
    /// Creates a function whose return type will be inferred from its expression body.
    /// </summary>
    public static FunctionSymbol WithInferredReturnType(
        string name,
        IReadOnlyList<ParameterSymbol> parameters,
        FunctionDeclaration declaration)
        => new(name, parameters, TypeSymbol.Error, isBuiltIn: false, declaration) { IsReturnTypeInferred = true };

    /// <summary>
    /// Records the return type inferred from the function's body.
    /// </summary>
    internal void SetInferredReturnType(TypeSymbol returnType)
    {
        if (!IsReturnTypeInferred)
            throw new InvalidOperationException($"Function '{Name}' has a declared return type.");

        ReturnType = returnType;
    }

    /// <summary>
    /// Gets whether this is a built-in function.
    /// </summary>
    public bool IsBuiltIn { get; } = isBuiltIn;

    /// <summary>
    /// Gets the syntax node for this function's declaration, if not built-in.
    /// </summary>
    public FunctionDeclaration? Declaration { get; } = declaration;
}
