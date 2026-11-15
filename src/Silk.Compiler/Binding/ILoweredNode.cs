namespace Silk.Compiler.Binding;

/// <summary>
/// A bound node of a kind the lowerer leaves in place or makes, which flow analysis
/// handles. The emitter handles every one but an error, since a program with errors is
/// not emitted. The kinds the lowerer rewrites do not implement it.
/// <para>
/// Some nodes of these kinds never survive lowering either: a <c>String + value</c>,
/// a <c>Print</c> of a value that is neither a <c>String</c> nor an error, and a call
/// whose arguments are out of parameter order. The lowerer rewrites them, and the
/// emitter rejects them. A <c>Print</c> of an error survives only in a program with
/// binding errors, which is not emitted.
/// </para>
/// </summary>
internal interface ILoweredNode
{
    /// <summary>
    /// Calls the method of <paramref name="visitor"/> for this node's type.
    /// </summary>
    TResult Accept<TResult>(LoweredTreeVisitor<TResult> visitor);

    /// <summary>
    /// Calls the method of <paramref name="visitor"/> for this node's type.
    /// </summary>
    void Accept(LoweredTreeVisitor visitor);
}
