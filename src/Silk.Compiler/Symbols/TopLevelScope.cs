namespace Silk.Compiler.Symbols;

/// <summary>
/// The scope of the program's top-level declarations. It sits inside the
/// <see cref="GlobalScope"/> of built-ins, so its functions form an inner lookup level:
/// they take precedence over a built-in of the same name only for the calls they apply to.
/// </summary>
internal sealed class TopLevelScope(GlobalScope builtIns) : Scope(builtIns)
{
    /// <summary>
    /// Gets the scope of the built-ins.
    /// </summary>
    public GlobalScope BuiltIns { get; } = builtIns;
}
