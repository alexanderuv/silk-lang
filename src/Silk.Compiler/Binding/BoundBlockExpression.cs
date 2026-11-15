using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A block used as a branch of <c>if</c> or <c>when</c>: its statements run in
/// order, and its value is that of its trailing expression. A block without a
/// trailing value (a statement branch, or one that ends in a declaration or
/// assignment) has type <c>Unit</c>.
/// </summary>
/// <remarks>
/// The lowerer also builds blocks, for example to store operands in locals before the
/// code that reads them, to run a <c>for</c> loop and its step, and, with no
/// statements, to give a lone <c>String</c> part of a concatenation the syntax of the
/// expression it replaces (a template, a <c>String + value</c> chain or a compound
/// <c>+=</c>), so flow-analysis diagnostics point at that expression's start.
/// </remarks>
internal sealed class BoundBlockExpression(
    SyntaxNode? syntax,
    IReadOnlyList<BoundStatement> statements,
    BoundExpression? value) : BoundExpression, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitBlockExpression(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitBlockExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitBlockExpression(this);

    /// <summary>
    /// Gets the statements that run before the value is computed.
    /// </summary>
    public IReadOnlyList<BoundStatement> Statements { get; } = statements;

    /// <summary>
    /// Gets the trailing expression whose value is the block's value, or
    /// <see langword="null"/> if the block has no value.
    /// </summary>
    public BoundExpression? Value { get; } = value;

    /// <inheritdoc/>
    public override TypeSymbol Type => Value?.Type ?? TypeSymbol.Unit;
}
