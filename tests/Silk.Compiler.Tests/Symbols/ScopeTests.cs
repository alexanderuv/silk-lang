using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Symbols;

public sealed class ScopeTests
{
    private sealed class TestScope : Scope
    {
        public TestScope(Scope? parent = null) : base(parent) { }
    }

    [Fact]
    public void TryDeclare_NewSymbol_ReturnsTrue()
    {
        var scope = new TestScope();
        var variable = new VariableSymbol("x", TypeSymbol.Int);

        var result = scope.TryDeclare(variable);

        Assert.True(result);
    }

    [Fact]
    public void TryDeclare_DuplicateSymbol_ReturnsFalse()
    {
        var scope = new TestScope();
        var variable1 = new VariableSymbol("x", TypeSymbol.Int);
        var variable2 = new VariableSymbol("x", TypeSymbol.String);

        scope.TryDeclare(variable1);
        var result = scope.TryDeclare(variable2);

        Assert.False(result);
    }

    [Fact]
    public void TryLookup_ExistingSymbol_ReturnsTrue()
    {
        var scope = new TestScope();
        var variable = new VariableSymbol("x", TypeSymbol.Int);
        scope.TryDeclare(variable);

        var result = scope.TryLookup("x", out var found);

        Assert.True(result);
        Assert.Same(variable, found);
    }

    [Fact]
    public void TryLookup_NonExistingSymbol_ReturnsFalse()
    {
        var scope = new TestScope();

        var result = scope.TryLookup("x", out var found);

        Assert.False(result);
        Assert.Null(found);
    }

    [Fact]
    public void TryLookup_SymbolInParentScope_ReturnsTrue()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var variable = new VariableSymbol("x", TypeSymbol.Int);
        parent.TryDeclare(variable);

        var result = child.TryLookup("x", out var found);

        Assert.True(result);
        Assert.Same(variable, found);
    }

    [Fact]
    public void TryLookup_SymbolShadowedInChildScope_ReturnsChildSymbol()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var parentVariable = new VariableSymbol("x", TypeSymbol.Int);
        var childVariable = new VariableSymbol("x", TypeSymbol.String);
        parent.TryDeclare(parentVariable);
        child.TryDeclare(childVariable);

        var result = child.TryLookup("x", out var found);

        Assert.True(result);
        Assert.Same(childVariable, found);
    }

    [Fact]
    public void TryLookupLocal_SymbolInParentScope_ReturnsFalse()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var variable = new VariableSymbol("x", TypeSymbol.Int);
        parent.TryDeclare(variable);

        var result = child.TryLookupLocal("x", out var found);

        Assert.False(result);
        Assert.Null(found);
    }

    [Fact]
    public void Parent_WhenSet_IsAccessible()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);

        Assert.Same(parent, child.Parent);
    }

    [Fact]
    public void Parent_WhenNotSet_IsNull()
    {
        var scope = new TestScope();

        Assert.Null(scope.Parent);
    }

    [Fact]
    public void GetDeclaredSymbols_ReturnsOnlyLocalSymbols()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var parentVariable = new VariableSymbol("x", TypeSymbol.Int);
        var childVariable = new VariableSymbol("y", TypeSymbol.String);
        parent.TryDeclare(parentVariable);
        child.TryDeclare(childVariable);

        var declaredSymbols = child.GetDeclaredSymbols().ToList();

        Assert.Single(declaredSymbols);
        Assert.Same(childVariable, declaredSymbols[0]);
    }
}
