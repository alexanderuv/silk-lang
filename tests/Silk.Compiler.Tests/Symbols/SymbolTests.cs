using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Symbols;

public class SymbolTests
{
    [Fact]
    public void TypeSymbol_Int_HasCorrectName()
    {
        Assert.Equal("Int", TypeSymbol.Int.Name);
    }

    [Fact]
    public void TypeSymbol_String_HasCorrectName()
    {
        Assert.Equal("String", TypeSymbol.String.Name);
    }

    [Fact]
    public void TypeSymbol_Bool_HasCorrectName()
    {
        Assert.Equal("Bool", TypeSymbol.Bool.Name);
    }

    [Fact]
    public void TypeSymbol_Unit_HasCorrectName()
    {
        Assert.Equal("Unit", TypeSymbol.Unit.Name);
    }

    [Fact]
    public void TypeSymbol_Error_HasCorrectName()
    {
        Assert.Equal("?", TypeSymbol.Error.Name);
    }

    [Fact]
    public void TypeSymbol_StaticInstances_AreSingletons()
    {
        Assert.Same(TypeSymbol.Int, TypeSymbol.Int);
        Assert.Same(TypeSymbol.String, TypeSymbol.String);
        Assert.Same(TypeSymbol.Bool, TypeSymbol.Bool);
        Assert.Same(TypeSymbol.Unit, TypeSymbol.Unit);
        Assert.Same(TypeSymbol.Error, TypeSymbol.Error);
    }

    [Fact]
    public void VariableSymbol_HasCorrectProperties()
    {
        var variable = new VariableSymbol("count", TypeSymbol.Int, isMutable: true);

        Assert.Equal("count", variable.Name);
        Assert.Same(TypeSymbol.Int, variable.Type);
        Assert.True(variable.IsMutable);
    }

    [Fact]
    public void VariableSymbol_HasNoSettableProperties()
    {
        // Symbols are not modified after binding; the emitter keeps its own state.
        var settable = typeof(VariableSymbol)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(property => property.SetMethod is { } setter && !IsInitOnly(setter))
            .Select(property => property.Name);

        Assert.Empty(settable);
    }

    private static bool IsInitOnly(MethodInfo setter) =>
        setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit));

    [Fact]
    public void ParameterSymbol_HasCorrectProperties()
    {
        var parameter = new ParameterSymbol("value", TypeSymbol.String, ordinal: 2);

        Assert.Equal("value", parameter.Name);
        Assert.Same(TypeSymbol.String, parameter.Type);
        Assert.Equal(2, parameter.Ordinal);
    }

    [Fact]
    public void FunctionSymbol_HasCorrectProperties()
    {
        var parameters = new[] { new ParameterSymbol("x", TypeSymbol.Int) };
        var function = new FunctionSymbol("Add", parameters, TypeSymbol.Int, isBuiltIn: false);

        Assert.Equal("Add", function.Name);
        Assert.Single(function.Parameters);
        Assert.Same(TypeSymbol.Int, function.ReturnType);
        Assert.False(function.IsBuiltIn);
        Assert.Null(function.Declaration);
    }

    [Fact]
    public void FunctionSymbol_BuiltIn_HasIsBuiltInTrue()
    {
        var function = new FunctionSymbol("Print", Array.Empty<ParameterSymbol>(), TypeSymbol.Unit, isBuiltIn: true);

        Assert.True(function.IsBuiltIn);
    }

    [Fact]
    public void GlobalScope_ContainsBuiltInTypes()
    {
        var scope = new GlobalScope();

        Assert.True(scope.TryLookup("Int", out var intType));
        Assert.True(scope.TryLookup("String", out var stringType));
        Assert.True(scope.TryLookup("Bool", out var boolType));
        Assert.True(scope.TryLookup("Unit", out var unitType));

        Assert.Same(TypeSymbol.Int, intType);
        Assert.Same(TypeSymbol.String, stringType);
        Assert.Same(TypeSymbol.Bool, boolType);
        Assert.Same(TypeSymbol.Unit, unitType);
    }

    [Fact]
    public void GlobalScope_ContainsPrintFunction()
    {
        var scope = new GlobalScope();

        Assert.True(scope.TryLookup("Print", out var symbol));
        Assert.IsType<FunctionSymbol>(symbol);

        var print = (FunctionSymbol)symbol!;
        Assert.True(print.IsBuiltIn);
        Assert.Single(print.Parameters);
        Assert.Same(TypeSymbol.String, print.Parameters[0].Type);
        Assert.Same(TypeSymbol.Unit, print.ReturnType);
    }

    [Fact]
    public void BuiltInFunctions_GetAll_ReturnsPrint()
    {
        var functions = BuiltInFunctions.GetAll().ToList();

        Assert.Single(functions);
        Assert.Same(BuiltInFunctions.Print, functions[0]);
    }
}
