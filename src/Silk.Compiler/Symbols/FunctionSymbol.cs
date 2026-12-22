using System.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a function in the symbol table: one declared in the program or built in, or, as
/// a <see cref="References.MetadataMethod"/>, a .NET method. The primary constructor of a class
/// or struct, its methods and the accessors of its properties are a <see cref="ConstructorSymbol"/>,
/// <see cref="MethodSymbol"/>s and <see cref="AccessorSymbol"/>s.
/// </summary>
internal class FunctionSymbol(
    string name,
    IReadOnlyList<ParameterSymbol> parameters,
    TypeSymbol returnType,
    Intrinsic? intrinsic = null,
    FunctionDeclaration? declaration = null) : ValueSymbol
{
    /// <inheritdoc/>
    public sealed override string Name { get; } = name;

    /// <summary>
    /// Gets the name of this function in diagnostics.
    /// </summary>
    public virtual string DisplayName => Name;

    /// <summary>
    /// Gets the parameters of this function.
    /// </summary>
    public IReadOnlyList<ParameterSymbol> Parameters { get; } = parameters;

    /// <summary>
    /// Gets whether any parameter declares a default value, so the function is emitted
    /// with a <c>$default</c> stub that callers omitting arguments go through, or the
    /// constructor with an <c>init$default</c> that they call before it.
    /// </summary>
    public bool HasDefaults { get; } = parameters.Any(static parameter => parameter.HasDefault);

    /// <summary>
    /// Gets whether this is a <c>mutating</c> method of a struct, or a setter that counts as one, so
    /// that it is called only on a struct that may change (rule 4.4). It is <see langword="false"/>
    /// for a method of any other .NET struct, which may change it without saying so (rule 4.4.3).
    /// </summary>
    public virtual bool IsMutating => false;

    // _returnType is null exactly while an inferred return type is pending; _inference
    // holds the binder's callbacks for that time and is cleared once it is inferred.
    private TypeSymbol? _returnType = returnType;
    private ReturnTypeInference? _inference;
    private bool _isInferringReturnType;

    /// <summary>
    /// Gets the return type of this function. For a function whose return type is
    /// inferred (<see cref="IsReturnTypeInferred"/>), the first read infers it by binding
    /// the body; a read while that inference is under way is a cycle, which is recorded
    /// and reads as the error type.
    /// </summary>
    public TypeSymbol ReturnType => _returnType ?? InferReturnType();

    /// <summary>
    /// Gets whether the return type is inferred from an expression body because the
    /// declaration has no return type annotation (spec 3.6).
    /// </summary>
    public bool IsReturnTypeInferred { get; private set; }

    /// <summary>
    /// Creates a function whose return type is inferred from its expression body on the
    /// first read of <see cref="ReturnType"/>.
    /// </summary>
    /// <param name="name">The function's name.</param>
    /// <param name="parameters">The function's parameters.</param>
    /// <param name="declaration">The declaration, whose expression body gives the return type.</param>
    /// <param name="inferReturnType">Binds the function's body and returns its type; called once.</param>
    /// <param name="recordCycle">Records a cycle: a read of the return type while it is being inferred.</param>
    /// <param name="declaringType">The type whose method it is, or <see langword="null"/> for a top-level function.</param>
    public static FunctionSymbol WithInferredReturnType(
        string name,
        IReadOnlyList<ParameterSymbol> parameters,
        FunctionDeclaration declaration,
        Func<FunctionSymbol, TypeSymbol> inferReturnType,
        Action<FunctionSymbol> recordCycle,
        DeclaredTypeSymbol? declaringType = null)
    {
        var function = declaringType is null
            ? new FunctionSymbol(name, parameters, TypeSymbol.Error, intrinsic: null, declaration)
            : new MethodSymbol(declaringType, name, parameters, TypeSymbol.Error, declaration);
        function.IsReturnTypeInferred = true;
        function._returnType = null;
        function._inference = new(inferReturnType, recordCycle);
        return function;
    }

    private TypeSymbol InferReturnType()
    {
        Debug.Assert(_inference is not null, $"Function '{Name}' has neither a return type nor a way to infer one.");

        if (_isInferringReturnType)
        {
            _inference.RecordCycle(this);
            return TypeSymbol.Error;
        }

        _isInferringReturnType = true;
        var inferred = _inference.Infer(this);
        _isInferringReturnType = false;
        _inference = null;
        return _returnType = inferred;
    }

    /// <summary>
    /// The binder's callbacks that infer a return type and record a cycle in inferring it.
    /// </summary>
    private sealed record ReturnTypeInference(Func<FunctionSymbol, TypeSymbol> Infer, Action<FunctionSymbol> RecordCycle);

    /// <summary>
    /// Gets how the function is called.
    /// </summary>
    public virtual CallKind CallKind => Intrinsic is null ? CallKind.ThisAssembly : CallKind.Intrinsic;

    /// <summary>
    /// Gets which intrinsic this is, or <see langword="null"/> if it is a method.
    /// </summary>
    public Intrinsic? Intrinsic { get; } = intrinsic;

    /// <summary>
    /// Gets the syntax node for this function's declaration, if the program declares it.
    /// </summary>
    public FunctionDeclaration? Declaration { get; } = declaration;

    /// <summary>
    /// Gets where the program names what it declares, or <see langword="null"/> for a function that
    /// is built in, generated or a .NET one.
    /// </summary>
    public virtual TextSpan? DeclaredAt => Declaration?.Name.Span;
}
