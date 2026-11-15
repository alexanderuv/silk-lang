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
    public void TryDeclareValue_NewSymbol_ReturnsTrue()
    {
        var scope = new TestScope();
        var variable = new VariableSymbol("x", TypeSymbol.Int);

        var result = scope.TryDeclareValue(variable);

        Assert.True(result);
    }

    [Fact]
    public void TryDeclareValue_DuplicateSymbol_ReturnsFalse()
    {
        var scope = new TestScope();
        var variable1 = new VariableSymbol("x", TypeSymbol.Int);
        var variable2 = new VariableSymbol("x", TypeSymbol.String);

        scope.TryDeclareValue(variable1);
        var result = scope.TryDeclareValue(variable2);

        Assert.False(result);
    }

    [Fact]
    public void LookupValue_DeclaredValue_ReturnsIt()
    {
        var scope = new TestScope();
        var variable = new VariableSymbol("x", TypeSymbol.Int);
        scope.TryDeclareValue(variable);

        var found = scope.LookupValue("x");

        Assert.Same(variable, found);
    }

    [Fact]
    public void LookupValue_UndeclaredName_ReturnsNull()
    {
        var scope = new TestScope();

        var found = scope.LookupValue("x");

        Assert.Null(found);
    }

    [Fact]
    public void LookupValue_ValueInParentScope_ReturnsIt()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var variable = new VariableSymbol("x", TypeSymbol.Int);
        parent.TryDeclareValue(variable);

        var found = child.LookupValue("x");

        Assert.Same(variable, found);
    }

    [Fact]
    public void LookupValue_ValueShadowedInChildScope_ReturnsChildValue()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var parentVariable = new VariableSymbol("x", TypeSymbol.Int);
        var childVariable = new VariableSymbol("x", TypeSymbol.String);
        parent.TryDeclareValue(parentVariable);
        child.TryDeclareValue(childVariable);

        var found = child.LookupValue("x");

        Assert.Same(childVariable, found);
    }

    [Fact]
    public void LookupLocalValueCandidates_ValueOnlyInParentScope_ReturnsEmpty()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var variable = new VariableSymbol("x", TypeSymbol.Int);
        parent.TryDeclareValue(variable);

        var found = child.LookupLocalValueCandidates("x");

        Assert.Empty(found);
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
    public void GetDeclaredValues_ReturnsOnlyLocalSymbols()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var parentVariable = new VariableSymbol("x", TypeSymbol.Int);
        var childVariable = new VariableSymbol("y", TypeSymbol.String);
        parent.TryDeclareValue(parentVariable);
        child.TryDeclareValue(childVariable);

        var declaredSymbols = child.GetDeclaredValues().ToList();

        Assert.Single(declaredSymbols);
        Assert.Same(childVariable, declaredSymbols[0]);
    }

    [Fact]
    public void LookupValueCandidates_NonExistingName_ReturnsEmpty()
    {
        var scope = new TestScope();

        var candidates = scope.LookupValueCandidates("Describe");

        Assert.Empty(candidates);
    }

    [Fact]
    public void LookupValueCandidates_SingleDeclaration_ReturnsIt()
    {
        var scope = new TestScope();
        var variable = new VariableSymbol("x", TypeSymbol.Int);
        scope.TryDeclareValue(variable);

        var candidates = scope.LookupValueCandidates("x");

        Assert.Same(variable, Assert.Single(candidates));
    }

    [Fact]
    public void LookupValueCandidates_SeveralCandidates_ReturnsAllInDeclarationOrder()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        scope.AddValueCandidate(describeInt);
        scope.AddValueCandidate(describeDouble);

        var candidates = scope.LookupValueCandidates("Describe");

        Assert.Equal<ValueSymbol>([describeInt, describeDouble], candidates);
    }

    [Fact]
    public void LookupValueCandidates_CandidatesInParentScope_ReturnsThem()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        parent.AddValueCandidate(describeInt);
        parent.AddValueCandidate(describeDouble);

        var candidates = child.LookupValueCandidates("Describe");

        Assert.Equal<ValueSymbol>([describeInt, describeDouble], candidates);
    }

    [Fact]
    public void LookupValueCandidates_InnerLevelDeclaresName_ReturnsOnlyInnerCandidates()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        parent.AddValueCandidate(Describe(TypeSymbol.Int));
        parent.AddValueCandidate(Describe(TypeSymbol.Double));
        var inner = Describe(TypeSymbol.String);
        child.AddValueCandidate(inner);

        var candidates = child.LookupValueCandidates("Describe");

        Assert.Same(inner, Assert.Single(candidates));
    }

    [Fact]
    public void LookupLocalValueCandidates_CandidatesOnlyInParentScope_ReturnsEmpty()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        parent.AddValueCandidate(Describe(TypeSymbol.Int));

        var candidates = child.LookupLocalValueCandidates("Describe");

        Assert.Empty(candidates);
    }

    [Fact]
    public void LookupLocalValueCandidates_SeveralCandidates_ReturnsAll()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        scope.AddValueCandidate(describeInt);
        scope.AddValueCandidate(describeDouble);

        var candidates = scope.LookupLocalValueCandidates("Describe");

        Assert.Equal<ValueSymbol>([describeInt, describeDouble], candidates);
    }

    [Fact]
    public void TryDeclareValue_NameAlreadyHasCandidates_ReturnsFalse()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        scope.AddValueCandidate(describeInt);

        var result = scope.TryDeclareValue(Describe(TypeSymbol.Double));

        Assert.False(result);
        Assert.Same(describeInt, Assert.Single(scope.LookupValueCandidates("Describe")));
    }

    [Fact]
    public void LookupValue_SeveralCandidates_ReturnsFirstDeclared()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        scope.AddValueCandidate(describeInt);
        scope.AddValueCandidate(Describe(TypeSymbol.Double));

        var found = scope.LookupValue("Describe");

        Assert.Same(describeInt, found);
    }

    [Fact]
    public void GetDeclaredValues_SeveralCandidates_ReturnsEach()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        scope.AddValueCandidate(describeInt);
        scope.AddValueCandidate(describeDouble);

        var declaredSymbols = scope.GetDeclaredValues();

        Assert.Equal([describeInt, describeDouble], declaredSymbols);
    }

    [Fact]
    public void AddValueCandidate_NameDeclaredByTryDeclareValue_AppendsCandidate()
    {
        var scope = new TestScope();
        var describeInt = Describe(TypeSymbol.Int);
        var describeDouble = Describe(TypeSymbol.Double);
        scope.TryDeclareValue(describeInt);

        scope.AddValueCandidate(describeDouble);

        Assert.Equal<ValueSymbol>([describeInt, describeDouble], scope.LookupValueCandidates("Describe"));
    }

    // ---- Type and value namespaces ----

    private sealed class AliasScope : Scope
    {
        public bool DeclareAlias(string name, TypeSymbol type) => TryDeclareType(name, type);
    }

    [Fact]
    public void LookupType_DeclaredType_ReturnsIt()
    {
        var scope = new TestScope();
        scope.TryDeclareType(TypeSymbol.Int);

        Assert.Same(TypeSymbol.Int, scope.LookupType("Int"));
    }

    [Fact]
    public void LookupType_UndeclaredName_ReturnsNull()
    {
        var scope = new TestScope();

        Assert.Null(scope.LookupType("Int"));
    }

    [Fact]
    public void LookupType_TypeInParentScope_ReturnsIt()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        parent.TryDeclareType(TypeSymbol.String);

        Assert.Same(TypeSymbol.String, child.LookupType("String"));
    }

    [Fact]
    public void LookupType_TypeDeclaredUnderAnAlias_ReturnsIt()
    {
        var scope = new AliasScope();
        scope.DeclareAlias("Text", TypeSymbol.String);

        Assert.Same(TypeSymbol.String, scope.LookupType("Text"));
    }

    [Fact]
    public void TryDeclareType_DuplicateType_ReturnsFalse()
    {
        var scope = new AliasScope();
        scope.TryDeclareType(TypeSymbol.Int);

        var result = scope.DeclareAlias("Int", TypeSymbol.Long);

        Assert.False(result);
        Assert.Same(TypeSymbol.Int, scope.LookupType("Int"));
    }

    [Fact]
    public void TryDeclareValue_NameOfATypeInTheSameScope_ReturnsTrue()
    {
        var scope = new TestScope();
        scope.TryDeclareType(TypeSymbol.Int);
        var function = new FunctionSymbol("Int", [], TypeSymbol.Int);

        var result = scope.TryDeclareValue(function);

        Assert.True(result);
        Assert.Same(function, scope.LookupValue("Int"));
        Assert.Same(TypeSymbol.Int, scope.LookupType("Int"));
    }

    [Fact]
    public void LookupType_ValueOfTheSameNameInAChildScope_StillFindsTheOuterType()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        parent.TryDeclareType(TypeSymbol.String);
        child.TryDeclareValue(new VariableSymbol("String", TypeSymbol.Int));

        Assert.Same(TypeSymbol.String, child.LookupType("String"));
    }

    [Fact]
    public void LookupValue_TypeOfTheSameNameInAChildScope_StillFindsTheOuterValue()
    {
        var parent = new TestScope();
        var child = new TestScope(parent);
        var variable = new VariableSymbol("Int", TypeSymbol.Int);
        parent.TryDeclareValue(variable);
        child.TryDeclareType(TypeSymbol.Int);

        Assert.Same(variable, child.LookupValue("Int"));
    }

    [Fact]
    public void GetDeclaredValues_TypeDeclaredInScope_LeavesItOut()
    {
        var scope = new TestScope();
        var variable = new VariableSymbol("x", TypeSymbol.Int);
        scope.TryDeclareType(TypeSymbol.Int);
        scope.TryDeclareValue(variable);

        Assert.Same(variable, Assert.Single(scope.GetDeclaredValues()));
    }
}
