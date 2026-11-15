using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A point that execution never reaches: the end of a function that returns a value,
/// which flow analysis checks can't be reached. The lowerer adds it there because the
/// CLR still requires an instruction wherever a branch or a conditional fall-through
/// may land. The binder never produces it.
/// </summary>
internal sealed class BoundUnreachableStatement(SyntaxNode? syntax) : BoundStatement, ILoweredNode
{
    public override SyntaxNode? Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitUnreachableStatement(this);

    /// <inheritdoc/>
    TResult ILoweredNode.Accept<TResult>(LoweredTreeVisitor<TResult> visitor) => visitor.VisitUnreachableStatement(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitUnreachableStatement(this);
}
