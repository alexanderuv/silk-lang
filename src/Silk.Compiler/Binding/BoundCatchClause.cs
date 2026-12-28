using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A <c>catch</c> block of a <see cref="BoundTryExpression"/>.
/// </summary>
internal sealed class BoundCatchClause(
    SyntaxNode syntax,
    TypeSymbol exceptionType,
    VariableSymbol? variable,
    BoundExpression body) : BoundNode, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitCatchClause(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitCatchClause(this);

    /// <summary>
    /// Gets the type of the exceptions that the block handles: <c>Exception</c> for <c>catch { }</c> (rule 6.21.3).
    /// </summary>
    public TypeSymbol ExceptionType { get; } = exceptionType;

    /// <summary>
    /// Gets the local that holds the exception, or <see langword="null"/> for <c>catch { }</c>.
    /// </summary>
    public VariableSymbol? Variable { get; } = variable;

    /// <summary>
    /// Gets the block that runs for an exception.
    /// </summary>
    public BoundExpression Body { get; } = body;
}
