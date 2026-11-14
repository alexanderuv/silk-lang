namespace Silk.Compiler.Symbols;

/// <summary>
/// The top-level scope containing built-in types and functions.
/// </summary>
internal sealed class GlobalScope : Scope
{
    public GlobalScope() : base(parent: null)
    {
        RegisterBuiltIns();
    }

    private void RegisterBuiltIns()
    {
        foreach (var type in TypeSymbol.BuiltInTypes)
        {
            TryDeclare(type);
            foreach (var alias in type.Aliases)
                TryDeclare(alias, type);
        }

        foreach (var function in BuiltInFunctions.GetAll())
            TryDeclare(function);
    }
}
