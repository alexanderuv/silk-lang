using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a function declaration in the symbol table.
/// </summary>
public sealed class FunctionSymbol : Symbol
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
    /// Gets the return type of this function.
    /// </summary>
    public TypeSymbol ReturnType { get; }

    /// <summary>
    /// Gets whether this is a built-in function.
    /// </summary>
    public bool IsBuiltIn { get; }

    /// <summary>
    /// Gets the syntax node for this function's declaration, if not built-in.
    /// </summary>
    public FunctionDeclaration? Declaration { get; }
}
