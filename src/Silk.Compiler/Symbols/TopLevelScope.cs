namespace Silk.Compiler.Symbols;

/// <summary>
/// The scope of the program's top-level declarations. A function in it takes precedence over a built-in one of the same
/// name only for the calls that it applies to.
/// </summary>
internal sealed class TopLevelScope(GlobalScope builtIns) : Scope(builtIns)
{
    public GlobalScope BuiltIns { get; } = builtIns;
}
