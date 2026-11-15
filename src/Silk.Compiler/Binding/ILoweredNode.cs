namespace Silk.Compiler.Binding;

/// <summary>
/// A bound node of a basic kind, which the lowerer leaves in place and flow analysis
/// handles. The emitter handles every one but an error, since a program with errors is
/// not emitted. The kinds the lowerer rewrites do not implement it.
/// </summary>
internal interface ILoweredNode
{
    /// <summary>
    /// Calls the method of <paramref name="visitor"/> for this node's type.
    /// </summary>
    TResult Accept<TResult>(LoweredTreeVisitor<TResult> visitor);
}
