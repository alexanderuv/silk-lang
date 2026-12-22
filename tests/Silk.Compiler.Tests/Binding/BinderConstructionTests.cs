using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Initializer blocks and additional constructors in the body of a class (rules 4.4.9 to 4.6.4): what
/// they declare, what the names in them mean, and which constructor a call chooses.
/// </summary>
public sealed class BinderConstructionTests
{
    private static BoundDeclaredType BindClass(string source) => Assert.Single(AssertNoDiagnostics($"{source}\nfunc Main() {{ }}").Types);

    [Theory]
    [InlineData("class C", true, "")]
    [InlineData("class C { init { } }", true, "")]
    [InlineData("class C(a: Int, let B: Int)", true, "a, B")]
    [InlineData("class C { init(a: Int) { } }", false, "a")]
    [InlineData("class C {\ninit() { }\ninit(a: Int, b: Int) { }\n}", false, "", "a, b")]
    public void Class_HasItsPrimaryConstructor_OrTheOnesInItsBody(string source, bool hasPrimary, params string[] parameters)
    {
        var type = BindClass(source);

        Assert.Equal(hasPrimary, type.Symbol.PrimaryConstructor is not null);
        Assert.Equal(parameters, type.Constructors.Select(static constructor => string.Join(", ", constructor.Parameters.Select(static parameter => parameter.Name))));
        Assert.Equal(type.Symbol.Constructors, type.Constructors.Select(static constructor => constructor.Symbol));
        Assert.All(type.Constructors, constructor => Assert.Equal<TypeSymbol>(type.Symbol, constructor.Symbol.ReturnType));
    }

    [Fact]
    public void InitializersAndBlocks_AreBoundInSourceOrder_ApartFromTheBodies()
    {
        var type = BindClass("class C {\nlet A: Int = 1\ninit { A.ToString() }\nlet B = 2\ninit(n: Int) { n.ToString(); return }\ninit { }\n}");

        Assert.Collection(
            type.Initializers.Statements,
            static statement => Assert.Equal("A", PropertyStoredBy(statement)),
            static statement => Assert.Single(Assert.IsType<BoundBlockStatement>(statement).Statements),
            static statement => Assert.Equal("B", PropertyStoredBy(statement)),
            static statement => Assert.Empty(Assert.IsType<BoundBlockStatement>(statement).Statements));
        Assert.Equal(2, Assert.Single(type.Constructors).Body.Statements.Count);
        Assert.Equal(["A", "B"], type.PropertiesToAssign.Select(static property => property.Name));

        static string PropertyStoredBy(BoundStatement statement)
            => Assert.IsType<BackingFieldSymbol>(Assert.IsType<BoundFieldAssignmentStatement>(statement).Field).Property.Name;
    }

    /// <summary>
    /// A <c>let</c> has no setter, so its backing field is assigned. A <c>var</c> is assigned by its setter (rule 4.22.4).
    /// </summary>
    [Fact]
    public void Assignment_StoresALetInItsBackingField_AndCallsTheSetterOfAVar()
    {
        var type = BindClass("class C {\nlet A: Int\nvar B: Int\ninit { A = 1; self.B = 2 }\n}");

        var block = Assert.IsType<BoundBlockStatement>(Assert.Single(type.Initializers.Statements));
        Assert.Same(type.Symbol.Properties[0].BackingField, Assert.IsType<BoundFieldAssignmentStatement>(block.Statements[0]).Field);
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(block.Statements[1]).Expression);
        Assert.Same(type.Symbol.Properties[1].Setter, call.Function);
    }

    [Theory]
    [InlineData("x", "BoundParameterExpression")]
    [InlineData("P", "BoundCallExpression")]
    public void NameOfAConstructorParameter_InABlock_MeansTheParameter_OrThePropertyThatItDeclares(string name, string expected)
    {
        var type = BindClass($"class C(x: Int, let P: Int) {{\nlet x: String = \"\"\ninit {{ let n = {name} }}\n}}");

        var block = Assert.IsType<BoundBlockStatement>(type.Initializers.Statements[1]);
        Assert.Equal(expected, Assert.IsType<BoundVariableDeclaration>(Assert.Single(block.Statements)).Initializer?.GetType().Name);
    }

    [Theory]
    [InlineData("class C(x: Int) {\ninit { x = 2 } }", "SILK2023 2:8: Cannot assign to parameter 'x'; parameters are read-only")]
    [InlineData("class C(x: Int) {\ninit { let x = 1 } }", "SILK2003 2:12: A symbol named 'x' is already defined in this scope")]
    [InlineData("class C {\ninit(x: Int) { let x = 1 } }", "SILK2003 2:20: A symbol named 'x' is already defined in this scope")]
    [InlineData("class C {\ninit(x: Int, x: Int) { } }", "SILK2003 2:14: A symbol named 'x' is already defined in this scope")]
    [InlineData("class C {\ninit(x: Int = F()) { }\nfunc F(): Int = 1 }", "SILK2120 2:15: The default value of constructor parameter 'x' cannot use 'self'\n3:6: 'C.F' is a method, so calling it by its name alone uses 'self'")]
    [InlineData("class C {\ninit(x: Int = y, y: Int = 1) { } }", "SILK2057 2:15: The default value of 'x' can refer only to parameters declared before it, not to 'y'")]
    [InlineData("class C {\ninit(x: Int = \"\") { } }", "SILK2051 2:15: Default value of parameter 'x' of 'C': cannot convert type 'String' to 'Int'")]
    [InlineData("class C {\ninit { let n = 1 }\ninit { n } }", "SILK2001 3:8: The name 'n' does not exist in the current context")]
    public void ParameterOrLocal_FollowsTheRulesOfAFunction(string source, string error)
        => AssertErrors($"{source}\nfunc Main() {{ }}", error);

    [Theory]
    [InlineData("init { return }", "SILK2145 2:8: 'return' is not allowed in an 'init' block")]
    [InlineData("init { if true { return } }", "SILK2145 2:18: 'return' is not allowed in an 'init' block")]
    [InlineData("init() { return 1 }", "SILK2147 2:17: A constructor cannot return a value")]
    [InlineData("init() { return Missing }", "SILK2147 2:17: A constructor cannot return a value", "SILK2001 2:17: The name 'Missing' does not exist in the current context")]
    public void ReturnThatIsNotAllowed_IsAnError(string member, params string[] errors)
        => AssertErrors($"class C {{\n{member}\n}}\nfunc Main() {{ }}", errors);

    [Theory]
    [InlineData("class C(let A: Int) {\ninit(b: Int) { } }", "SILK2054 2:1: Function 'C(Int)' is already declared; overloads must differ in parameter types\n1:7: Constructor 'C(A: Int)'")]
    [InlineData("class C {\ninit(a: Int, b: String) { }\ninit(b: Int, a: String = \"\") { } }", "SILK2054 3:1: Function 'C(Int, String)' is already declared; overloads must differ in parameter types\n2:1: Constructor 'C(a: Int, b: String)'")]
    [InlineData("class C {\ninit(s: String) { }\ninit(a: Int) { } }\nfunc C(b: Int): Int = b", "SILK2054 4:6: Function 'C(Int)' is already declared; overloads must differ in parameter types\n3:1: Constructor 'C(a: Int)'")]
    [InlineData("func C(b: Int): Int = b\nclass C {\ninit(s: String) { }\ninit(a: Int) { } }", "SILK2054 4:1: Function 'C(Int)' is already declared; overloads must differ in parameter types\n1:6: Previous declaration of 'C(b: Int)'")]
    public void ConstructorWithTheParameterTypesOfAnother_IsAnErrorAtTheSecond(string source, string error)
        => AssertErrors($"{source}\nfunc Main() {{ }}", error);

    [Theory]
    [InlineData("C(1)", 0)]
    [InlineData("C(\"\")", 1)]
    [InlineData("C(b: 2)", 1)]
    [InlineData("C(1, 2)", 2)]
    public void Call_ChoosesAmongTheConstructors(string call, int expected)
    {
        var program = AssertNoDiagnostics(
            $"class C {{\ninit(a: Int) {{ }}\ninit(s: String = \"\", b: Int = 1) {{ }}\ninit(a: Int, b: Int) {{ }}\n}}\nfunc Main() {{ {call} }}");

        var creation = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Body.Statements)).Expression);
        Assert.Same(Assert.Single(program.Types).Constructors[expected].Symbol, creation.Function);
    }

    [Fact]
    public void MemberOfAClassAroundTheType_NeedsAnObject()
        => AssertErrors(
            "class C {\nvar A: Int = 1\nfunc F() { }\nclass Inner {\ninit { F() }\ninit(n: Int) { A = n } } }\nfunc Main() { }",
            "SILK2067 5:8: 'C.F' is not static; use it through a value of type 'C'",
            "SILK2067 6:16: 'C.A' is not static; use it through a value of type 'C'");

    [Fact]
    public void ClassWithOnlyAConstructorWithParameters_IsNotCreatedWithoutArguments()
        => AssertErrors("class C { init(x: Int) { } }\nfunc Main() { C() }", "SILK2050 2:17: No argument for parameter 'x' of 'C'");

    [Theory]
    [InlineData("private init { }", "SILK2109 2:1: 'private' does not apply to an 'init' block")]
    [InlineData("public init { }", "SILK2109 2:1: 'public' does not apply to an 'init' block")]
    [InlineData("final init { }", "SILK2109 2:1: 'final' does not apply to an 'init' block")]
    [InlineData("mutating init { }", "SILK2061 2:1: 'mutating' applies only to struct members")]
    [InlineData("private init() { }", "SILK2015 2:1: The modifier 'private' is not yet supported by the compiler")]
    [InlineData("open init() { }", "SILK2109 2:1: 'open' does not apply to a constructor")]
    [InlineData("mutating init() { }", "SILK2061 2:1: 'mutating' applies only to struct members")]
    [InlineData("public public init() { }", "SILK2107 2:8: The modifier 'public' is repeated")]
    public void ModifierThatCannotBeUsed_IsAnError(string member, string error)
        => AssertErrors($"class C {{\n{member}\n}}\nfunc Main() {{ C() }}", error);

    /// <summary>
    /// Until a constructor can call another one, what depends on that is reported once.
    /// </summary>
    [Theory]
    [InlineData("class C(let A: Int) {\ninit(s: String) { } }", "C(\"a\")", "SILK2015 2:1: An 'init(...)' constructor in a class with a primary constructor is not yet supported by the compiler")]
    [InlineData("class C(let A: Int) {\ninit(s: String) { self.init(1); Print(A) } }", "C(\"a\")", "SILK2015 2:19: Calling 'init' is not yet supported by the compiler")]
    [InlineData("class C {\nlet A: Int\ninit(n: Int) { A = n }\ninit(s: String) { self.init(1) } }", "C(\"a\")", "SILK2015 4:19: Calling 'init' is not yet supported by the compiler")]
    [InlineData("class C {\ninit(n: Int) { }\nfunc F(c: C) { c.init(1) } }", "C(1)", "SILK2015 3:16: Calling 'init' is not yet supported by the compiler")]
    public void Delegation_IsNotYetSupported(string source, string call, string error)
        => AssertErrors($"{source}\nfunc Main() {{ {call} }}", error);

    /// <summary>
    /// What an <c>init</c> with a syntax error would have assigned, and which arguments it would have
    /// taken, is not known.
    /// </summary>
    [Theory]
    [InlineData("init(a Int) { A = a }")]
    [InlineData("init(a: Int)")]
    public void InitWithASyntaxError_ReportsNothingElse(string member)
        => AssertOnlySyntaxErrors($"class C {{\nlet A: Int\n{member}\nfunc F(): Int = A }}\nfunc Main() {{ C(1).F(); C() }}");

    [Fact]
    public void ErrorInOneInit_LeavesTheOtherMembersBound()
        => AssertErrors(
            "class C {\nlet A: Missing\nlet B: Int\ninit { A = 1; B = \"\" }\ninit(n: Foo) { n.X; Bar() }\nfunc F(): Int = \"\" }\nfunc Main() { C(1).A.X }",
            "SILK2014 2:8: The type 'Missing' could not be found",
            "SILK2009 4:19: Cannot convert type 'String' to 'Int'",
            "SILK2014 5:9: The type 'Foo' could not be found",
            "SILK2002 5:21: The function 'Bar' does not exist",
            "SILK2009 6:17: Cannot convert type 'String' to 'Int'");
}
