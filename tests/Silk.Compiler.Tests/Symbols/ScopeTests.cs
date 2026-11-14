using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Symbols;

public sealed class ScopeTests
{
    private sealed class TestScope : Scope
    {
        public TestScope(Scope? parent = null) : base(parent) { }
    }

    private static FunctionSymbol Describe(TypeSymbol parameterType)
        => new("Describe", [new ParameterSymbol("value", parameterType)], TypeSymbol.String);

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

    [Fact]
    public void LookupCandidates_NonExistingName_ReturnsEmpty()
    {
        var scope = new TestScope();

        var candidates = scope.LookupCandidates("Describe");

        Assert.Empty(candidates);
    }

    [Fact]
    public void LookupCandidates_SingleDeclaration_ReturnsIt()
    {
        var scope = new TestScope();
        var variable = new VariableSymbol("x", TypeSymbol.Int);
        scope.TryDeclare(variable);

        var candidates = scope.LookupCandidates("x");

        Assert.Same(variable, Assert.Single(candidates));
    }

    [Fact]
    public void LookupCandidates_SeveralCandidates_ReturnsAllInDeclarationOrder()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        scope.AddCandidate(describeInt);
        scope.AddCandidate(describeDouble);

        var candidates = scope.LookupCandidates("Describe");

        Assert.Equal<Symbol>([describeInt, describeDouble], candidates);
    }

    [Fact]
    public void LookupCandidates_CandidatesInParentScope_ReturnsThem()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        parent.AddCandidate(describeInt);
        parent.AddCandidate(describeDouble);

        var candidates = child.LookupCandidates("Describe");

        Assert.Equal<Symbol>([describeInt, describeDouble], candidates);
    }

    [Fact]
    public void LookupCandidates_InnerLevelDeclaresName_ReturnsOnlyInnerCandidates()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        parent.AddCandidate(Describe(TypeSymbol.Int));
        parent.AddCandidate(Describe(TypeSymbol.Double));
        var inner = Describe(TypeSymbol.String);
        child.AddCandidate(inner);

        var candidates = child.LookupCandidates("Describe");

        Assert.Same(inner, Assert.Single(candidates));
    }

    [Fact]
    public void LookupLocalCandidates_CandidatesOnlyInParentScope_ReturnsEmpty()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        parent.AddCandidate(Describe(TypeSymbol.Int));

        var candidates = child.LookupLocalCandidates("Describe");

        Assert.Empty(candidates);
    }

    [Fact]
    public void LookupLocalCandidates_SeveralCandidates_ReturnsAll()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        scope.AddCandidate(describeInt);
        scope.AddCandidate(describeDouble);

        var candidates = scope.LookupLocalCandidates("Describe");

        Assert.Equal<Symbol>([describeInt, describeDouble], candidates);
    }

    [Fact]
    public void TryDeclare_NameAlreadyHasCandidates_ReturnsFalse()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        scope.AddCandidate(describeInt);

        var result = scope.TryDeclare(Describe(TypeSymbol.Double));

        Assert.False(result);
        Assert.Same(describeInt, Assert.Single(scope.LookupCandidates("Describe")));
    }

    [Fact]
    public void TryLookup_SeveralCandidates_ReturnsFirstDeclared()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        scope.AddCandidate(describeInt);
        scope.AddCandidate(Describe(TypeSymbol.Double));

        var result = scope.TryLookup("Describe", out var found);

        Assert.True(result);
        Assert.Same(describeInt, found);
    }

    [Fact]
    public void GetDeclaredSymbols_SeveralCandidates_ReturnsEach()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        scope.AddCandidate(describeInt);
        scope.AddCandidate(describeDouble);

        var declaredSymbols = scope.GetDeclaredSymbols();

        Assert.Equal([describeInt, describeDouble], declaredSymbols);
    }

    [Fact]
    public void TryLookupLocal_SeveralCandidates_ReturnsFirstDeclared()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        scope.AddCandidate(describeInt);
        scope.AddCandidate(Describe(TypeSymbol.Double));

        var result = scope.TryLookupLocal("Describe", out var found);

        Assert.True(result);
        Assert.Same(describeInt, found);
    }

    [Fact]
    public void AddCandidate_NameDeclaredByTryDeclare_AppendsCandidate()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        scope.TryDeclare(describeInt);

        scope.AddCandidate(describeDouble);

        Assert.Equal<Symbol>([describeInt, describeDouble], scope.LookupCandidates("Describe"));
    }
}
