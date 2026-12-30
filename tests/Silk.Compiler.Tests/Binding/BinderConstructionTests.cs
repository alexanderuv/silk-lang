using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Initializer blocks and additional constructors in the body of a class: what
/// they declare, what the names in them mean, and which constructor a call chooses.
/// </summary>
public sealed class BinderConstructionTests
{
    private const string NoCall = "A constructor of 'C' must call another one with ': self(...)' because 'C' has a primary constructor";
    private const string OutsideHeader = "A constructor is called in the header of another one: 'init(...) : self(...)'";
    private const string Declare = "constructor parameter; declare it with 'let' or 'var' to use it in members";
    private const string OnlyInHeader = "A constructor is called only in the header of another one";
    private const string CreateInstead = $"{OnlyInHeader}; create a new object with 'C(...)'";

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
    /// A <c>let</c> has no setter, so its backing field is assigned. A <c>var</c> is assigned by its setter.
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

    [Fact]
    public void LocalInABlock_MayHaveTheNameOfAPropertyInTheHeader()
        => AssertNoDiagnostics("class C(let P: Int) {\ninit { let P = \"local\"; Print(P.Length) } }\nfunc Main() { }");

    [Theory]
    [InlineData("class C(x: Int) {\ninit { x = 2 } }", "SILK2023 2:8: Cannot assign to 'x' because it is a parameter; copy it into a 'var' first")]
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
    [InlineData("class C(let A: Int) {\ninit(A: Int) { return } }", "SILK2054 2:1: Function 'C(Int)' is already declared; overloads must differ in parameter types\n1:7: Constructor 'C(A: Int)'")]
    [InlineData("class C(let A: Int) {\ninit(A: Int): self(A) { } }", "SILK2054 2:1: Function 'C(Int)' is already declared; overloads must differ in parameter types\n1:7: Constructor 'C(A: Int)'")]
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

        var creation = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Statements)).Expression);
        Assert.Same(Assert.Single(program.Types).Constructors[expected].Symbol, creation.Function);
    }

    [Fact]
    public void MemberOfAClassAroundTheType_NeedsAnObject()
        => AssertErrors(
            "class C {\nvar A: Int = 1\nfunc F() { }\nclass Inner {\ninit { F() }\ninit(n: Int) { A = n } } }\nfunc Main() { }",
            "SILK2067 5:8: 'C.F' is not static; use it through a value of type 'C'",
            "SILK2067 6:16: 'C.A' is not static; use it through a value of type 'C'");

    /// <summary>
    /// The error names the innermost member that the code could use on an object, so not a private one of a base class.
    /// </summary>
    [Fact]
    public void MemberOfSeveralTypesAroundTheType_IsTheInnermostThatAnObjectHas()
        => AssertErrors(
            """
            func Top() { }
            open class Base { private var Hidden: Int = 1 }
            class Outer {
            var Hidden: Int = 1; var Failed: Missing = 1
            class Middle : Base(), Missing2 {
            var Failed: Int = 1
            class Inner { func F() {
            Failed
            Top } } }
            class Other : Base() { class Inner { func F() {
            Hidden } } } }
            func Main() { }
            """,
            "SILK2014 4:34: The type 'Missing' could not be found",
            "SILK2014 5:24: The type 'Missing2' could not be found",
            "SILK2067 8:1: 'Middle.Failed' is not static; use it through a value of type 'Middle'",
            "SILK2084 9:1: 'Top' is a function and must be called",
            "SILK2067 11:1: 'Outer.Hidden' is not static; use it through a value of type 'Outer'");

    [Fact]
    public void ClassWithOnlyAConstructorWithParameters_IsNotCreatedWithoutArguments()
        => AssertErrors("class C { init(x: Int) { } }\nfunc Main() { C() }", "SILK2050 2:17: No argument for parameter 'x' of 'C'");

    [Theory]
    [InlineData("private init { }", "SILK2109 2:1: 'private' does not apply to an 'init' block")]
    [InlineData("public init { }", "SILK2109 2:1: 'public' does not apply to an 'init' block")]
    [InlineData("final init { }", "SILK2109 2:1: 'final' does not apply to an 'init' block")]
    [InlineData("mutating init { }", "SILK2061 2:1: 'mutating' applies only to struct members")]
    [InlineData("open init() { }", "SILK2109 2:1: 'open' does not apply to a constructor")]
    [InlineData("mutating init() { }", "SILK2061 2:1: 'mutating' applies only to struct members")]
    [InlineData("public public init() { }", "SILK2107 2:8: The modifier 'public' is repeated")]
    public void ModifierThatCannotBeUsed_IsAnError(string member, string error)
        => AssertErrors($"class C {{\n{member}\n}}\nfunc Main() {{ C() }}", error);

    // ---- self(...) in the header of a constructor ----

    [Theory]
    [InlineData(": self(1)", 0)]
    [InlineData("\n: self(n: 1)\n", 0)]
    [InlineData(":\nself\n(\n1\n)\n", 0)]
    [InlineData(": self(c ? 1 : 2)", 0)]
    [InlineData(": self()", 1)]
    [InlineData(": self(b: \"x\")", 1)]
    [InlineData(": self(if c { 1 } else { 2 }, \"\")", 1)]
    public void Delegation_ChoosesAmongTheConstructorsOfTheType(string call, int expected)
    {
        var type = BindClass(
            $"class C(n: Int) {{\ninit(a: Int = 1, b: String = \"\") : self(a) {{ }}\ninit(c: Bool) {call} {{ }}\nfunc `init`(s: String) {{ }} }}\nfunc C(n: Int, b: Int): Int = n");

        Assert.Empty(type.Constructors[2].Body.Statements);
        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(type.Constructors[2].Call!.Statements));
        var delegation = Assert.IsType<BoundCallExpression>(statement.Expression);
        Assert.Same(type.Constructors[expected].Symbol, delegation.Function);
        Assert.IsType<BoundSelfExpression>(delegation.Receiver);
        Assert.Equal(TypeSymbol.Unit, delegation.Type);
        Assert.Equal([false, true, true], type.Constructors.Select(static constructor => constructor.Delegates));
    }

    [Theory]
    [InlineData("self(true)", "SILK2055 3:10: No overload of 'C' accepts these arguments\n1:7: Candidate: C(N: Int)\n2:1: Candidate: C(s: String)\n3:1: Candidate: C()")]
    [InlineData("self(Missing)", "SILK2001 3:15: The name 'Missing' does not exist in the current context")]
    [InlineData("self(later)", "SILK2001 3:15: The name 'later' does not exist in the current context")] // The body comes later.
    public void DelegationThatFails_IsReportedOnce(string call, string error)
        => AssertErrors($"class C(let N: Int) {{\ninit(s: String) : self(1) {{ }}\ninit() : {call} {{ let later = N; Print(later) }} }}\nfunc Main() {{ C() }}", error);

    [Theory]
    [InlineData("s: String", "")]
    [InlineData("s: String", "A = 1; Print(B)")]
    // The name in backticks is that of the method.
    [InlineData("s: String", "self.`init`(1)")]
    [InlineData("", "", "; for code that always runs, write 'init { ... }'", "SILK2149")]
    [InlineData("", "B = 2; return", "; for code that always runs, write 'init { ... }'", "SILK2149")]
    public void ConstructorBesideAPrimaryOne_MustDelegate(string parameters, string body, string hint = "", string id = "SILK2148")
        => AssertErrors(
            $"class C(let A: Int) {{\ninit({parameters}) {{ {body} }}\nvar B: Int = 1\nfunc `init`(n: Int) {{ }} }}\nfunc Main() {{ }}",
            $"{id} 2:1: A constructor of 'C' must call another one with ': self(...)' because 'C' has a primary constructor{hint}");

    /// <summary>
    /// Only the call is reported: not that the header has none, and not that a property is left unassigned.
    /// </summary>
    [Theory]
    [InlineData("init(s: String) { self.init(1) }", 24)]
    [InlineData("init(s: String) { self.init(1); Print(A) }", 24)]
    [InlineData("init(s: String) { self.init(A, Missing) }", 24)]
    [InlineData("init(s: String) { Print(s); self.init(1) }", 34)]
    [InlineData("init(s: String) { if s == \"\" { self.init(1) } else { self.init(2) } }", 37, 59)]
    [InlineData("init(s: String) { if s == \"\" { self.init(1) } }", 37)]
    [InlineData("init(s: String) { F(s); self.init(1) }\nfunc F(s: String) { }", 30)]
    [InlineData("init(s: String) { self.init(1); self.init(2) }", 24, 38)]
    [InlineData("init(s: String) { self.init(1) }\nfunc `init`(n: Int) { }", 24)]
    [InlineData("init(s: String) { (self.init(1)) }", 25)]
    [InlineData("init(s: String) { (self).init(1) }", 26)]
    [InlineData("init(s: String) { (self.init)(1) }", 25)]
    [InlineData("init(s: String) { self?.init(1) }", 25)]
    [InlineData("init(s: String) { self@C.init(1) }", 26)]
    [InlineData("init(s: String) { self.init<Int>(1) }", 24)]
    [InlineData("init(s: String) { self.init(1) { 2 } }", 24)]
    [InlineData("init(s: String) { let n = self.init(1) }", 32)]
    [InlineData("init(s: String) : self(1) { self.init(1) }", 34)]
    [InlineData("init(s: String) { .init(1) }", 20)]
    [InlineData("init(s: String) { Print(s); .init(1) }", 30)]
    [InlineData("init(s: String) { if s == \"\" { .init(1) } else { .init(2) } }", 33, 51)]
    [InlineData("init(s: String) { when s { \"a\" -> .init(1); else -> .init(2) } }", 36, 54)]
    public void ConstructorCalledOutsideAHeader_IsReportedOnce(string member, params int[] columns)
    {
        string[] errors = [.. columns.Select(static column => $"SILK2150 2:{column}: {OutsideHeader}")];
        AssertErrors($"class C(let A: Int) {{\n{member} }}\nfunc Main() {{ }}", errors);
        AssertErrors($"struct C(let A: Int) {{\n{member} }}\nfunc Main() {{ }}", errors);
        AssertErrors($"class C {{\n{member}\nlet A: Int\ninit(n: Int) {{ A = n }} }}\nfunc Main() {{ }}", errors);
    }

    /// <summary>
    /// Outside the body of a constructor, no header can have the call, so the message leads to a new object, if one can be created there.
    /// While an object is created, that would run the same code again.
    /// </summary>
    [Theory]
    [InlineData("init(s: String) : self(1) { let c = C(1); c.init(1) }", 45, true)]
    [InlineData("init(s: String) : self(self.init(1)) { }", 29, false)]
    [InlineData("init(s: String, n: Int = self.init(1)) : self(1) { }", 31, false)]
    [InlineData("init { self.init(1) }", 13, false)]
    [InlineData("func F() { self.init(1) }", 17, true)]
    [InlineData("func F(c: C) { c.init() }", 18, true)]
    [InlineData("var P: Int get() { self.init(1); return 1 }", 25, true)]
    public void ConstructorCalledWithoutAHeaderForIt_IsReportedOnce(string member, int column, bool canCreate)
    {
        var error = $"SILK2150 2:{column}: {(canCreate ? CreateInstead : OnlyInHeader)}";
        AssertErrors($"class C(let A: Int) {{\n{member} }}\nfunc Main() {{ }}", error);
        AssertErrors($"struct C(let A: Int) {{\n{member} }}\nfunc Main() {{ }}", error);
        AssertErrors($"class C {{\n{member}\nlet A: Int\ninit(n: Int) {{ A = n }} }}\nfunc Main() {{ }}", error);
    }

    /// <summary>
    /// <c>self(...)</c> in the body of a constructor, as <c>this(...)</c> in Java, means what <c>self.init(...)</c> means there.
    /// </summary>
    [Theory]
    [InlineData("self(1)", 19)]
    [InlineData("self(1); Print(A)", 19)]
    [InlineData("self(A, Missing)", 19)]
    [InlineData("Print(s); self(1)", 29)]
    [InlineData("if s == \"\" { self(1) } else { self(2) }", 32, 49)]
    [InlineData("if s == \"\" { self(1) }", 32)]
    [InlineData("when s { \"a\" -> self(1); else -> self(2) }", 35, 52)]
    [InlineData("self(1); self(2)", 19, 28)]
    [InlineData("(self(1))", 20)]
    [InlineData("(self)(1)", 20)]
    [InlineData("self@C(1)", 19)]
    [InlineData("self(1) { 2 }", 19)]
    [InlineData("self(1).F()", 19)]
    [InlineData("let n = self(1)", 27)]
    public void SelfCalledInAConstructor_IsReportedOnceAsACallOfAnotherOne(string body, params int[] columns)
    {
        string[] errors = [.. columns.Select(static column => $"SILK2150 2:{column}: {OutsideHeader}")];
        AssertErrors($"class C(let A: Int) {{\ninit(s: String) {{ {body} }} }}\nfunc Main() {{ }}", errors);
        AssertErrors($"struct C(let A: Int) {{\ninit(s: String) {{ {body} }} }}\nfunc Main() {{ }}", errors);
        AssertErrors($"class C {{\ninit(s: String) {{ {body} }}\nlet A: Int\ninit(n: Int) {{ A = n }} }}\nfunc Main() {{ }}", errors);
        AssertErrors($"class C : B {{\ninit(s: String) {{ {body} }}\nlet A: Int\ninit(n: Int) : super(n) {{ A = n }} }}\nopen class B(n: Int)\nfunc Main() {{ }}", errors);
    }

    [Theory]
    [InlineData("class C(let A: Int) {\ninit(s: String) : self(1) { self(1) } }", 29)]
    [InlineData("class C : B {\ninit(s: String) : super(1) { self(1) } }\nopen class B(n: Int)", 30)]
    public void SelfCalledInAConstructorWithACallInItsHeader_IsReportedOnce(string declarations, int column)
        => AssertErrors($"{declarations}\nfunc Main() {{ }}", $"SILK2150 2:{column}: {OutsideHeader}");

    /// <summary>
    /// Only a call of the <c>self</c> of the type itself, in the body of a constructor, means another constructor.
    /// </summary>
    [Theory]
    [InlineData("init { self(1) }", "SILK2060 2:8: A value of type 'C' cannot be called")]
    [InlineData("func F() { self(1) }", "SILK2060 2:12: A value of type 'C' cannot be called")]
    [InlineData("var P: Int get() { self(1); return 1 }", "SILK2060 2:20: A value of type 'C' cannot be called")]
    [InlineData("let P: Int = self(1)", "SILK2060 2:14: A value of type 'C' cannot be called")]
    [InlineData("init(s: String) : self(self(1)) { }", "SILK2151 2:24: 'self' cannot be used in the arguments of 'self(...)', which run before the object exists")]
    [InlineData("init(s: String, n: Int = self(1)) : self(1) { }", "SILK2120 2:26: The default value of constructor parameter 'n' cannot use 'self'")]
    [InlineData("class D(let B: Int) { init() { self@C(1) } }", "SILK2149 2:23: A constructor of 'D' must call another one with ': self(...)' because 'D' has a primary constructor; for code that always runs, write 'init { ... }'", "SILK2236 2:37: 'C' has no object here; a nested class does not hold an object of the class around it")]
    [InlineData("init(s: String) { self }", $"SILK2148 2:1: {NoCall}")]
    public void AnyOtherSelf_IsNoCallOfAConstructor(string member, params string[] errors)
        => AssertErrors($"class C(let A: Int) {{\n{member} }}\nfunc Main() {{ }}", errors);

    /// <summary>
    /// Parentheses on the next line start another statement.
    /// </summary>
    [Fact]
    public void ParenthesesOnTheLineAfterSelf_AreNoCallOfAConstructor()
        => AssertNoDiagnostics("class C {\ninit(n: Int) { Print(self\n)\n(n) } }\nfunc Main() { }");

    /// <summary>
    /// Without a call, <c>self.init</c> is a property of that name and stands for no call of a constructor.
    /// </summary>
    [Theory]
    [InlineData("class C(let A: Int) {\nvar `init`: Int = 7\ninit(s: String) { Print(self.init) } }", $"SILK2148 3:1: {NoCall}")]
    [InlineData("class C(let A: Int) {\nvar `init`: Int = 7\ninit(s: String) { self.init = 1 } }", $"SILK2148 3:1: {NoCall}")]
    [InlineData("class C(let A: Int) {\ninit(s: String) { let n = self.init } }", $"SILK2148 2:1: {NoCall}", "SILK2065 2:32: The type 'C' has no member named 'init'")]
    [InlineData("class C {\nvar `init`: Int = 7\nlet A: Int\ninit(s: String) { Print(self.init) } }", "SILK2146 4:1: This constructor must assign property 'A' on every path")]
    [InlineData("class C {\nvar `init`: Int\ninit(s: String) { Print(self.init); self.init = 1 } }", "SILK2143 3:30: Property 'init' must be assigned before it is used")]
    [InlineData("class C {\nvar `init`: Int\ninit(s: String) { self.init = 1; Print((self).init) } }")]
    public void PropertyNamedInit_IsNoCallOfAConstructor(string declaration, params string[] errors)
        => AssertErrors(declaration + "\nfunc Main() { }", errors);

    [Theory]
    [InlineData("init { .init(1) }", 8)]
    [InlineData("func F() { .init(1) }", 12)]
    public void InitWithoutAType_OutsideAConstructor_IsAMemberOfNoKnownType(string member, int column)
        => AssertErrors(
            $"class C(let A: Int) {{\n{member} }}\nfunc Main() {{ }}",
            $"SILK2183 2:{column}: Nothing here says which type '.init' is a member of; write the type instead");

    [Fact]
    public void InitWithoutATypeOrACall_HasNoAdvice()
        => AssertErrors("func Main() { let a = .init }", "SILK2183 1:23: Nothing here says which type '.init' is a member of");

    /// <summary>
    /// Where no advice is known to lead to a program that works, the message gives none.
    /// </summary>
    [Theory]
    [InlineData("abstract class B { init() { }; func F() { self.init() } }", $"SILK2150 1:48: {OnlyInHeader}")]
    [InlineData("class O { class B { private init() { } }; func F(b: B) { b.init() } }", $"SILK2150 1:60: {OnlyInHeader}")]
    [InlineData("class B; class C { func B(): Int = 1; func F(b: B) { b.init() } }", $"SILK2150 1:56: {OnlyInHeader}")]
    [InlineData("struct S(let X: Int) { init { self = S(4) } }", "SILK2166 1:31: Cannot assign to 'self' during construction")]
    [InlineData("struct S(n: Int) { let M: Int = n; init { self = S(1) } }", "SILK2166 1:43: Cannot assign to 'self' during construction")]
    public void MistakeWithoutAClearCorrection_GetsNoAdvice(string declaration, string error) => AssertErrors(declaration + "\nfunc Main() { }", error);

    [Fact]
    public void SelfAssignedAfterACallOfAnotherConstructor_IsToldToPassTheValuesThere()
        => AssertErrors(
            "struct S(let N: Int) { init() : self(0) { self = S(1) } }\nfunc Main() { }",
            "SILK2166 1:43: Cannot assign to 'self' during construction; pass the values to 'self(...)' instead");

    [Fact]
    public void ConstructorCalledOutsideAHeader_IsAnErrorAlsoBesideAMethodInitThatFailed()
        => AssertErrors(
            "class C(let A: Int) {\nfunc `init`<T>(n: Int) { }\nfunc F(c: C) { c.init(1); self.init(1) }\ninit(s: String) { Print(s); self.init(1) } }\nfunc Main() { }",
            "SILK2015 2:12: A generic method is not yet supported by the compiler",
            $"SILK2150 3:32: {CreateInstead}",
            $"SILK2150 4:34: {OutsideHeader}");

    /// <summary>
    /// Another value may inherit a method <c>init</c> from the base type, which has been reported.
    /// </summary>
    [Fact]
    public void ConstructorCalledOutsideAHeader_IsAnErrorOnlyOnSelf_InAClassWithABaseType()
        => AssertErrors(
            "class B { func `init`(n: Int) { } }\nclass D : B {\nfunc F(d: D) { d.init(1); self.`init`(1); self.init(1) } }\nfunc Main() { D().init(2) }",
            "SILK2186 2:11: Class 'B' is final and cannot be extended; declare it 'open' to allow subclasses",
            $"SILK2150 3:48: {OnlyInHeader}; create a new object with 'D(...)'");

    /// <summary>
    /// Any keyword can be the name of a member, but <c>self.init(...)</c> means a constructor.
    /// </summary>
    [Fact]
    public void MemberNamedInit_IsUsedOnAnyOtherValue_AndInBackticksOnSelf()
    {
        AssertNoDiagnostics("class C(let A: Int) {\ninit(c: C) : self(1) { self.`init`(2); c.init(3) }\nfunc `init`(n: Int) { } }\nfunc Main() { C(1).init(2) }");
        AssertErrors(
            "class C(let `init`: Int)\nfunc Main() { C(1).init(2) }",
            "SILK2058 2:20: 'init' is a property of type 'Int' and cannot be called");
    }

    [Theory]
    [InlineData("self", "self", 24)]
    [InlineData("self.A", "self", 24)]
    [InlineData("A", "A", 24)]
    [InlineData("F()", "F", 24)]
    [InlineData("self.F()", "self", 24)]
    [InlineData("\"$A\".Length", "A", 25)]
    [InlineData("if true { A = 1; 1 } else { 2 }", "A", 34)]
    [InlineData("if true { B += 1; 1 } else { 2 }", "B", 34)]
    public void ObjectInTheArgumentsOfADelegation_IsAnError(string argument, string name, int column)
        => AssertErrors(
            $"class C(let A: Int) {{\ninit(s: String) : self({argument}) {{ F() }}\nvar B: Int = 1\nfunc F(): Int = A }}\nfunc Main() {{ }}",
            $"SILK2151 2:{column}: '{name}' cannot be used in the arguments of 'self(...)', which run before the object exists");

    [Fact]
    public void ReturnInTheArgumentsOfADelegation_IsAnError()
        => AssertErrors(
            "class C(let A: Int) {\ninit(s: String) : self(if s == \"\" { 1 } else { return }) { return } }\nfunc Main() { }",
            "SILK2145 2:48: 'return' is not allowed in the arguments of 'self(...)'");

    [Theory]
    [InlineData("init(a: Int) : self(a) { }", "3:16")]
    [InlineData("init(a: Int) : self(\"\") { }\ninit(b: String) : self(1) { }", "3:16", "4:19")]
    [InlineData("init(a: Int) : self(\"\") { }\ninit(b: String) : self('c') { }\ninit(c: Char) : self(1) { }", "3:16", "4:19", "5:17")]
    // The first only leads to the cycle, and the last leaves it.
    [InlineData("init(a: Int) : self(\"\") { }\ninit(b: String) : self('c') { }\ninit(c: Char) : self(\"\") { }\ninit(d: Bool) : self() { }\ninit() { X = 1 }", "4:19", "5:17")]
    [InlineData("init(a: Int) : self(\"\") { }\ninit(b: String) : self('c') { }\ninit(c: Char) : self(true) { }\ninit(d: Bool) { X = 1 }")]
    public void ConstructorsThatDelegateInACycle_AreAnErrorAtEachCall(string constructors, params string[] positions)
        => AssertErrors(
            $"class C {{\nvar X: Int\n{constructors} }}\nfunc Main() {{ }}",
            [.. positions.Select(static position => $"SILK2152 {position}: The constructors of 'C' delegate to each other in a cycle")]);

    [Fact]
    public void CycleBesideAPrimaryConstructor_IsAnError()
        => AssertErrors(
            "class C(let A: Int) {\ninit(s: String = \"\") : self() { } }\nfunc Main() { C(\"\") }",
            "SILK2152 2:24: The constructors of 'C' delegate to each other in a cycle");

    /// <summary>
    /// What is said about a parameter does not depend on where the type of a function is needed that uses it: the <c>&amp;</c> and the
    /// assignment to another <c>n</c> here are outside of the body.
    /// </summary>
    [Theory]
    [InlineData("init(s: String) : self(1) { Int.TryParse(s, &p) }")]
    [InlineData("init(n: System.Collections.ArrayList) : self(1) { n[p] = \"\" }")]
    public void ParameterInABodyThatIsBoundInsideAUse_IsReportedLikeAnyOther(string constructor)
        => AssertErrors(
            $"class C(n: Int) {{\n{constructor}\nvar p = F()\nfunc F() = n }}\nfunc Main() {{ }}",
            $"SILK2100 4:12: 'n' is only a {Declare}");

    /// <summary>
    /// A parameter without <c>let</c> or <c>var</c> exists only while the primary constructor runs.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int = x", 17, Declare)]
    [InlineData("var P: Int get() = x", 20, Declare)]
    [InlineData("init(s: String) : self(1) { Print(x) }", 35, Declare)]
    [InlineData("init(s: String) : self(x) { }", 24, "parameter of the primary constructor, which has no value here")]
    [InlineData("init(s: String, n: Int = x) : self(n) { }", 26, "parameter of the primary constructor, which has no value here")]
    [InlineData("init(s: String) : self(1) { x = 2 }", 29, "constructor parameter; declare it with 'var' to use it in members")]
    public void PlainConstructorParameter_IsNotVisibleOutsideInitializers(string member, int column, string message)
        => AssertErrors(
            $"class C(x: Int, y: Int = x) {{\n{member}\nlet A: Int = x\ninit {{ Print(x + y) }} }}\nfunc Main() {{ }}",
            $"SILK2100 2:{column}: 'x' is only a {message}");

    [Theory]
    [InlineData("init(s: String) : self( { }")]
    [InlineData("init(s: String) : self(1, { }")]
    [InlineData("init(s: String) : self(1 2) { }")]
    [InlineData("init(s: String) : self(1 { }")]
    [InlineData("init(s: String) : self(1)")]
    [InlineData("init(s: String) : self { }")]
    [InlineData("init(s: String) : self<Int>(1) { }")]
    [InlineData("init(s: String) : self.init(1) { }")]
    [InlineData("init(s: String) : C(1) { }")]
    [InlineData("init(s: String) : { }")]
    [InlineData("init(s: String) { self.init( }")]
    [InlineData("init(s: String) { self.init(1, }")]
    [InlineData("init(s: String) { self.init(1 2) }")]
    [InlineData("init(s: String) { Print(s); self.init( }")]
    [InlineData("init(s: String) { if s == \"\" { self.init( } }")]
    public void DelegationWithASyntaxError_ReportsNothingElse(string member)
        => AssertOnlySyntaxErrors($"class C(let A: Int) {{\n{member}\nfunc F(): Int = A }}\nfunc Main() {{ C(1).F() }}");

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
            "class C {\nlet A: Unknown\nlet B: Int\ninit { A = 1; B = \"\" }\ninit(n: Foo) { n.X; Bar() }\nfunc F(): Int = \"\" }\nfunc Main() { C(1).A.X }",
            "SILK2014 2:8: The type 'Unknown' could not be found",
            "SILK2009 4:19: Cannot convert type 'String' to 'Int'",
            "SILK2014 5:9: The type 'Foo' could not be found",
            "SILK2002 5:21: The function 'Bar' does not exist",
            "SILK2009 6:17: Cannot convert type 'String' to 'Int'");
}
