namespace Silk.Compiler.Binding;

/// <summary>
/// Identifies a loop as the target of <c>break</c> and <c>continue</c>. The emitter
/// maps it to the loop's exit and continue points.
/// </summary>
internal sealed class LoopTarget
{
    public LoopTarget(string? name)
    {
        Name = name;
    }

    /// <summary>
    /// Gets the loop's label (<c>outer</c> in <c>outer@ for ...</c>), or
    /// <see langword="null"/> if it has none.
    /// </summary>
    public string? Name { get; }
}
