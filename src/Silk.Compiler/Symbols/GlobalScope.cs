namespace Silk.Compiler.Symbols;

/// <summary>
/// The top-level scope containing built-in types and functions.
/// </summary>
public sealed class GlobalScope : Scope
{
    public GlobalScope() : base(null)
    {
        RegisterBuiltIns();
    }

    private void RegisterBuiltIns()
    {
        // Register built-in types
        TryDeclare(TypeSymbol.Int);
        TryDeclare(TypeSymbol.String);
        TryDeclare(TypeSymbol.Bool);
        TryDeclare(TypeSymbol.Unit);

        // Register built-in functions
        foreach (var function in BuiltInFunctions.GetAll())
        {
            TryDeclare(function);
        }
    }
}
