using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.Symbols;

/// <summary>A local variable.</summary>
internal sealed class VariableSymbol(
    string name,
    TypeSymbol type,
    bool isMutable = false,
    bool hasInitializer = true,
    bool isLoopVariable = false,
    bool isReference = false) : ValueSymbol
{
    public override string Name { get; } = name;

    public TypeSymbol Type { get; } = type;

    /// <summary>
    /// Gets the note on a <c>let</c> that may be null only because the .NET member that its value comes from says
    /// nothing about that.
    /// </summary>
    public DiagnosticNote? NoteOnNull { get; init; }

    /// <summary>Gets whether the variable is a <c>var</c> and not a <c>let</c>.</summary>
    public bool IsMutable { get; } = isMutable;

    /// <summary>
    /// Gets whether the variable has a value where it is declared. A <c>let</c> without one may be assigned once later,
    /// on each path.
    /// </summary>
    public bool HasInitializer { get; } = hasInitializer;

    public bool IsLoopVariable { get; } = isLoopVariable;

    public bool IsOfFailedDeclaration { get; private init; }

    /// <summary>
    /// Creates the variable that takes the place of a declaration that failed, so that its uses report nothing.
    /// </summary>
    public static VariableSymbol OfFailedDeclaration(string name, bool isMutable = true)
        => new(name, TypeSymbol.Error, isMutable) { IsOfFailedDeclaration = true };

    public bool IsCatchVariable { get; init; }

    /// <summary>
    /// Gets whether this is a local that the lowerer adds for the address of another variable, whose type is
    /// <see cref="Type"/>. It is used only where an address is passed.
    /// </summary>
    public bool IsReference { get; } = isReference;

    /// <summary>
    /// Gets whether this holds the value of a nullable one for a safe call or <c>??</c>, so that a change of it would
    /// be lost.
    /// </summary>
    public bool IsCopyOfNullable { get; init; }

    /// <summary>
    /// Gets the local for the object that the value of this one was taken out of, if any.
    /// <see cref="Lowering.SmartCastObjects"/> declares that local if it is needed.
    /// </summary>
    public VariableSymbol? Object { get; init; }
}
