using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a function declaration in the symbol table.
/// </summary>
internal sealed class FunctionSymbol : Symbol
{
    public FunctionSymbol(
        string name,
        IReadOnlyList<ParameterSymbol> parameters,
        TypeSymbol returnType,
        bool isBuiltIn = false,
        FunctionDeclaration? declaration = null)
    {
        Name = name;
        Parameters = parameters;
        ReturnType = returnType;
        IsBuiltIn = isBuiltIn;
        Declaration = declaration;
    }

    /// <inheritdoc/>
    public override string Name { get; }

    /// <summary>
    /// Gets the parameters of this function.
    /// </summary>
    public IReadOnlyList<ParameterSymbol> Parameters { get; }

    /// <summary>
    /// Gets the return type of this function. For a function whose return type is
    /// inferred (<see cref="IsReturnTypeInferred"/>), this is the error type until the
    /// binder has bound its body.
    /// </summary>
    public TypeSymbol ReturnType { get; private set; }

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
    public bool IsBuiltIn { get; }

    /// <summary>
    /// Gets the syntax node for this function's declaration, if not built-in.
    /// </summary>
    public FunctionDeclaration? Declaration { get; }
}
