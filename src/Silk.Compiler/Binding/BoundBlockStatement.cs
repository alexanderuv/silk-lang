using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound block statement containing multiple statements.
/// </summary>
internal sealed class BoundBlockStatement : BoundStatement
{
    public BoundBlockStatement(SyntaxNode? syntax, IReadOnlyList<BoundStatement> statements)
    {
        Syntax = syntax;
        Statements = statements;
    }

    public override SyntaxNode? Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitBlockStatement(this);

    /// <summary>
    /// Gets the statements in this block.
    /// </summary>
    public IReadOnlyList<BoundStatement> Statements { get; }
}
