using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound block statement containing multiple statements.
/// </summary>
internal sealed class BoundBlockStatement(SyntaxNode? syntax, IReadOnlyList<BoundStatement> statements) : BoundStatement, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitBlockStatement(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitBlockStatement(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitBlockStatement(this);

    /// <summary>
    /// Gets the statements in this block.
    /// </summary>
    public IReadOnlyList<BoundStatement> Statements { get; } = statements;
}
