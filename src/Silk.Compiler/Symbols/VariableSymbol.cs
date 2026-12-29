using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a local variable in the symbol table.
/// </summary>
internal sealed class VariableSymbol(
    string name,
    TypeSymbol type,
    bool isMutable = false,
    bool hasInitializer = true,
    bool isLoopVariable = false,
    bool isReference = false) : ValueSymbol
{
    /// <inheritdoc/>
    public override string Name { get; } = name;

    /// <summary>
    /// Gets the type of this variable.
    /// </summary>
    public TypeSymbol Type { get; } = type;

    /// <summary>
    /// Gets the note that says why this <c>let</c>, whose type is inferred, may be null: a .NET member that its value comes from
    /// says nothing about that. It is <see langword="null"/> for any other variable.
    /// </summary>
    public DiagnosticNote? NoteOnNull { get; init; }

    /// <summary>
    /// Gets where the declaration of this local ends in the source, or a place after all code for a variable that no test names.
    /// </summary>
    public int DeclarationEnd { get; init; } = int.MaxValue;

    /// <summary>
    /// Gets whether this variable is mutable (var vs let).
    /// </summary>
    public bool IsMutable { get; } = isMutable;

    /// <summary>
    /// Gets whether the variable is given a value where it is declared. A <c>let</c>
    /// declared without one may be assigned once later, on each path.
    /// </summary>
    public bool HasInitializer { get; } = hasInitializer;

    /// <summary>
    /// Gets whether this is the (immutable) variable of a <c>for</c> loop.
    /// </summary>
    public bool IsLoopVariable { get; } = isLoopVariable;

    /// <summary>
    /// Gets whether this takes the place of a declaration that failed, of which only the name is known.
    /// </summary>
    public bool IsOfFailedDeclaration { get; private init; }

    /// <summary>
    /// Creates the variable that takes the place of a declaration of <paramref name="name"/> that failed, so that its uses report nothing.
    /// </summary>
    public static VariableSymbol OfFailedDeclaration(string name, bool isMutable = true)
        => new(name, TypeSymbol.Error, isMutable) { IsOfFailedDeclaration = true };

    /// <summary>
    /// Gets whether this is the (immutable) variable of a <c>catch</c>.
    /// </summary>
    public bool IsCatchVariable { get; init; }

    /// <summary>
    /// Gets whether this is a local that the lowerer adds to hold the address of another variable
    /// of type <see cref="Type"/>, which the place it is initialized with is. It is used only
    /// where an address is passed.
    /// </summary>
    public bool IsReference { get; } = isReference;

    /// <summary>
    /// Gets whether this is a local that holds the value of a nullable one for a safe call or <c>??</c>, so that a change of it would be lost.
    /// </summary>
    public bool IsCopyOfNullable { get; init; }

    /// <summary>
    /// Gets the local for the object that the value of this one, which the lowerer adds, was taken out of, or
    /// <see langword="null"/> if it comes from none. <see cref="Lowering.SmartCastObjects"/> declares that local if it is needed.
    /// </summary>
    public VariableSymbol? Object { get; init; }
}
