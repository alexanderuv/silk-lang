using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>this</c> and <c>base</c>, the names that C# has for <c>self</c> and <c>super</c>. In Silk they are ordinary names, and
/// the errors about them where nothing has them lead to the keywords.
/// </summary>
public sealed class BinderThisAndBaseTests
{
    private const string Main = "\nfunc Main() { }";
    private const string DelegationOutsideHeader = "A constructor is called in the header of another one: 'init(...) : self(...)'";
    private const string BaseCallOutsideHeader = "A base constructor is called in the header of a constructor: 'init(...) : super(...)'";
    private const string ThisIsSelf = "The name 'this' does not exist in the current context; Silk calls it 'self'";
    private const string BaseIsSuper = "The name 'base' does not exist in the current context; Silk calls it 'super'";
    private const string NoThis = "The name 'this' does not exist in the current context";
    private const string NoBase = "The name 'base' does not exist in the current context";
    private const string MustDelegate = "A constructor of 'C' must call another one with ': self(...)' because 'C' has a primary constructor";

    /// <summary>
    /// It is reported as <c>self(...)</c> is: only the call, and not that the header has none or that a property is unassigned.
    /// </summary>
    [Theory]
    [InlineData("this(1)", 19)]
    [InlineData("this(A, Missing)", 19)]
    [InlineData("Print(s); this(1)", 29)]
    [InlineData("if s == \"\" { this(1) } else { this(2) }", 32, 49)]
    [InlineData("(this)(1)", 20)]
    [InlineData("this(1) { 2 }", 19)]
    [InlineData("let n = this(1)", 27)]
    [InlineData("this.init(1)", 24)]
    public void ThisCalledInAConstructor_IsACallOfAnotherOne(string body, params int[] columns)
    {
        string[] errors = [.. columns.Select(static column => $"SILK2150 2:{column}: {DelegationOutsideHeader}")];
        AssertErrors($"class C(let A: Int) {{\ninit(s: String) {{ {body} }} }}{Main}", errors);
        AssertErrors($"struct C(let A: Int) {{\ninit(s: String) {{ {body} }} }}{Main}", errors);
        AssertErrors($"class C {{\ninit(s: String) {{ {body} }}\nlet A: Int\ninit(n: Int) {{ A = n }} }}{Main}", errors);
        AssertErrors($"class C : B {{\ninit(s: String) {{ {body} }}\nlet A: Int\ninit(n: Int) : super(n) {{ A = n }} }}\nopen class B(n: Int){Main}", errors);
    }

    [Theory]
    [InlineData("class C : B { init(n: Int) { base(n) } }", 30)]
    [InlineData("class C : B { init(n: Int) { base(N, Missing) } }", 30)]
    [InlineData("class C : B { init(n: Int) { Print(n); base(n) } }", 40)]
    [InlineData("class C : B { init(n: Int) { if n > 1 { base(n) } else { base(1) } } }", 41, 58)]
    [InlineData("class C : B { init(n: Int) { (base)(n) } }", 31)]
    [InlineData("class C : B { init(n: Int) { base.init(n) } }", 35)]
    [InlineData("class C : B { init(n: Int) : super(n) { base(n) } }", 41)]
    public void BaseCalledInAConstructor_IsACallOfTheBaseConstructor(string declaration, params int[] columns)
        => AssertErrors($"open class B(let N: Int)\n{declaration}{Main}", [.. columns.Select(static column => $"SILK2241 2:{column}: {BaseCallOutsideHeader}")]);

    [Theory]
    [InlineData("class C(n: Int) : B(n) { init() { base(1) } }", "SILK2241 2:35: A base constructor is called in the header of the class: 'class C(...) : B(...)'; write ': self(...)' in the header of this constructor")]
    [InlineData("class C { init() { base() } }", "SILK2243 2:20: 'C' has no base class whose constructor 'super(...)' could call")]
    public void BaseCalledInAConstructorWithoutAPlaceForIt_IsReportedAsSuperIs(string declaration, string error)
        => AssertErrors($"open class B(let N: Int)\n{declaration}{Main}", error);

    /// <summary>
    /// The call of the base constructor assigns no property of the class itself.
    /// </summary>
    [Fact]
    public void BaseCalledInAConstructor_LeavesThePropertiesToAssign()
        => AssertErrors(
            $"open class B(let N: Int)\nclass C : B {{ let A: Int; init(n: Int) {{ base(n) }} }}{Main}",
            "SILK2146 2:27: This constructor must assign property 'A' on every path",
            $"SILK2241 2:42: {BaseCallOutsideHeader}");

    /// <summary>
    /// <c>.init(...)</c> always means a constructor, in every member (rule 4.6).
    /// </summary>
    [Fact]
    public void InitOnThisOrBaseInAMethod_IsACallOfAConstructor()
        => AssertErrors(
            $"class C {{\nfunc F() {{ this.init(); base.init() }} }}{Main}",
            "SILK2150 2:17: A constructor is called only in the header of another one; create a new object with 'C(...)'",
            "SILK2241 2:30: A base constructor is called only in the header of a constructor or a class");

    /// <summary>
    /// What has the name, or an error that says more about it, is meant.
    /// </summary>
    [Theory]
    [InlineData("class C(let A: Int) {\ninit(s: String) { this(1) } }\nfunc this(n: Int) { }", $"SILK2148 2:1: {MustDelegate}")]
    [InlineData("class C(let A: Int) {\ninit(s: String) { base(1) } }\nfunc base(n: Int) { }", $"SILK2148 2:1: {MustDelegate}")]
    [InlineData("class C(let A: Int) {\ninit(s: String) { this(1) }; func this(n: Int) { } }", $"SILK2148 2:1: {MustDelegate}")]
    [InlineData("class C(let A: Int) : B() {\ninit(s: String) { base(1) } }\nopen class B { func base(n: Int) { } }", $"SILK2148 2:1: {MustDelegate}")]
    [InlineData("class C(let A: Int) {\ninit(s: String) { this(1) } }\nclass this(n: Int)", $"SILK2148 2:1: {MustDelegate}")]
    [InlineData("class C {\nlet A: Int; init(s: String) { base(1) } }\nfunc base(n: Int) { }", "SILK2146 2:13: This constructor must assign property 'A' on every path")]
    [InlineData("class C : B {\ninit(s: String) { base(1) } }\nopen class B(n: Int)\nfunc base(n: Int) { }", "SILK2244 2:1: The constructor must have ': super(...)' because 'B' has no accessible constructor without arguments")]
    [InlineData("class C(let A: Int) {\ninit(s: String) { let this = 1; this(1) } }", $"SILK2148 2:1: {MustDelegate}", "SILK2058 2:33: 'this' is a variable of type 'Int' and cannot be called")]
    [InlineData("class C(let A: Int, this: Int) {\ninit(s: String) { this(1) } }", $"SILK2148 2:1: {MustDelegate}", "SILK2100 2:19: 'this' is only a constructor parameter; declare it with 'let' or 'var' to use it in members")]
    [InlineData("func this(x: Unknown) { }\nclass C { init(s: String) { this(1) }; init() { } }", "SILK2014 1:14: The type 'Unknown' could not be found")]
    [InlineData("class C { init() { this.init(1) }\nlet this = Missing() }", "SILK2002 2:12: The function 'Missing' does not exist")]
    public void DeclaredThisOrBase_IsNoCallOfAConstructor(string declarations, params string[] errors) => AssertErrors(declarations + Main, errors);

    /// <summary>
    /// A type that is not known may have a method of the name. If it has none, the call is an error once that type is known.
    /// </summary>
    [Theory]
    [InlineData("class C : Missing { let A: Int; init(n: Int) { A = n }; init() { this(1) } }")]
    [InlineData("class C(let A: Int) : Missing { init() { this(1) } }")]
    [InlineData("class C(let A: Int) : Missing { init() { base(1) } }")]
    [InlineData("class C : Missing { init() { base(1) }; func F() { this.F(); base.F() } }")]
    [InlineData("class C : Missing { let A: Int; init(n: Int) { this.A = n } }")]
    [InlineData("class C : Missing { let A: Int; init() { Print(this); let a = this.A; A = a } }")]
    [InlineData("class C : Missing { func F() { let s: String = this; if this == 1 { } }; func G(): Int = this }")]
    public void ThisOrBaseWithAnUnknownBaseClass_ReportsOnlyThatClass(string declaration)
        => AssertErrors(declaration + Main, $"SILK2014 1:{declaration.IndexOf("Missing", StringComparison.Ordinal) + 1}: The type 'Missing' could not be found");

    [Theory]
    [InlineData("func F() { this.F() }", $"SILK2237 2:12: {ThisIsSelf}")]
    [InlineData("func F() { Print(this) }", $"SILK2237 2:18: {ThisIsSelf}")]
    [InlineData("func F() { Print(\"${this.N}\") }", $"SILK2237 2:21: {ThisIsSelf}")]
    [InlineData("func F(): C { return this }", $"SILK2237 2:22: {ThisIsSelf}")]
    [InlineData("func F() { this.N = 1 }", $"SILK2237 2:12: {ThisIsSelf}")]
    [InlineData("func F() { this.N += 1 }", $"SILK2237 2:12: {ThisIsSelf}")]
    [InlineData("func F(n: Int = this.N) { }", $"SILK2237 2:17: {ThisIsSelf}")]
    [InlineData("init { Print(this) }", $"SILK2237 2:14: {ThisIsSelf}")]
    [InlineData("func F() { base.G() }", $"SILK2237 2:12: {BaseIsSuper}")]
    [InlineData("func F() { Print(base.N) }", $"SILK2237 2:18: {BaseIsSuper}")]
    [InlineData("func F() { base.N = 1 }", $"SILK2237 2:12: {BaseIsSuper}")]
    [InlineData("override func ToString() = base.ToString()", $"SILK2237 2:28: {BaseIsSuper}")]
    public void ThisOrBaseInAMember_IsAnErrorThatNamesTheKeyword(string member, string error)
        => AssertErrors($"class C : B() {{\n{member} }}\nopen class B {{ var N: Int = 1; func G() {{ }} }}{Main}", error);

    [Fact]
    public void ThisOrBaseInAConstructor_IsAnErrorThatNamesTheKeyword()
        => AssertErrors($"class C {{ init() {{ Print(this); base.ToString() }} }}{Main}", $"SILK2237 1:26: {ThisIsSelf}", $"SILK2237 1:33: {BaseIsSuper}");

    /// <summary>
    /// A <c>this</c> that is meant as <c>self</c> may assign any property, so nothing is reported about properties that are not
    /// assigned, or are used before.
    /// </summary>
    [Theory]
    [InlineData("class C { let X: Int; init(x: Int) { this.X = x } }", 38)]
    [InlineData("struct C { let X: Int; init(x: Int) { this.X = x } }", 39)]
    [InlineData("class C { let X: Int; let Y: Int; init(x: Int) { this.X = x; this.Y = x } }", 50, 62)]
    [InlineData("class C : B { let X: Int; init(x: Int) : super(x) { this.X = x } }", 53)]
    [InlineData("class C { let X: Int; init(x: Int) { if x > 1 { this.X = x } else { self.X = 1 } } }", 49)]
    [InlineData("class C { let X: Int; init { this.X = 2 } }", 30)]
    [InlineData("class C { let X: Int; init() { Print(this); X = 1 } }", 38)]
    [InlineData("class C { let X: Int; init() { let y = this.X; X = y } }", 40)]
    [InlineData("class C { let X: Int; init() { (this).X = 2 } }", 33)]
    public void ThisInAConstructor_CausesNoErrorAboutUnassignedProperties(string declaration, params int[] columns)
        => AssertErrors($"{declaration}\nopen class B(n: Int){Main}", [.. columns.Select(static column => $"SILK2237 1:{column}: {ThisIsSelf}")]);

    /// <summary>
    /// The arguments of a call that is wrong itself are not bound, and may have a call of a constructor.
    /// </summary>
    [Theory]
    [InlineData("class C(let A: Int) { init() { Missing(this(1)) } }", 32)]
    [InlineData("class C(let A: Int) { init() { Missing(this.init(1)) } }", 32)]
    [InlineData("class C(let A: Int) { init() { Missing(base(1)) } }", 32)]
    [InlineData("class C : B { init() { Missing(base(1)) } }", 24)]
    public void ThisOrBaseInACallOfAnUnknownFunction_ReportsOnlyThatFunction(string declaration, int column)
        => AssertErrors($"{declaration}\nopen class B(n: Int){Main}", $"SILK2002 1:{column}: The function 'Missing' does not exist");

    /// <summary>
    /// Outside a class, <c>super</c> reaches the defaults of interfaces (rule 5.5.9).
    /// </summary>
    [Theory]
    [InlineData("struct S : I { override func A() { base.D() } }", $"SILK2237 1:36: {BaseIsSuper}")]
    [InlineData("struct S : I { override func D(): Int = base.D() + 1; override func A() { } }", $"SILK2237 1:41: {BaseIsSuper}")]
    [InlineData("interface S : I { func F() { Print(base.P) } }", $"SILK2237 1:36: {BaseIsSuper}")]
    [InlineData("interface S : I { func F() { base.A() } }", $"SILK2001 1:30: {NoBase}")]
    [InlineData("interface S : I { func F() { base.ToString() } }", $"SILK2001 1:30: {NoBase}")]
    public void BaseOutsideAClass_NamesSuperForADefaultOfAnInterface(string declaration, string error)
        => AssertErrors($"{declaration}\ninterface I {{ func A(); func D(): Int = 1; var P: Int get() = 1 }}{Main}", error);

    /// <summary>
    /// Only a struct that may change can be assigned as a whole (rule 4.4.4).
    /// </summary>
    [Theory]
    [InlineData("struct S { mutating func F(s: S) { this = s } }", $"SILK2237 1:36: {ThisIsSelf}")]
    [InlineData("struct S { func F(s: S) { this = s } }", $"SILK2001 1:27: {NoThis}")]
    [InlineData("struct S { init(s: S) { this = s } }", $"SILK2001 1:25: {NoThis}")]
    [InlineData("class S { func F(s: S) { this = s } }", $"SILK2001 1:26: {NoThis}")]
    public void AssignmentToThis_NamesSelfWhereThatCanBeAssigned(string declaration, string error) => AssertErrors(declaration + Main, error);

    /// <summary>
    /// The error does not name a keyword that is an error there too.
    /// </summary>
    [Theory]
    [InlineData("func F() { this.G() }", $"SILK2001 1:12: {NoThis}")]
    [InlineData("func F() { base.G() }", $"SILK2001 1:12: {NoBase}")]
    [InlineData("let P: Int = this.N", $"SILK2001 1:14: {NoThis}")]
    [InlineData("func F() { this(1); base(1) }", "SILK2002 1:12: The function 'this' does not exist", "SILK2002 1:21: The function 'base' does not exist")]
    [InlineData("class C { func F() { this(1); base(1) } }", "SILK2002 1:22: The function 'this' does not exist", "SILK2002 1:31: The function 'base' does not exist")]
    [InlineData("class C { func F(): Int = base * 2 }", $"SILK2001 1:27: {NoBase}")]
    [InlineData("class C { func F(s: String = base.ToString()) { } }", $"SILK2001 1:30: {NoBase}")]
    [InlineData("class C(let N: Int) { init() : self(this.N) { } }", $"SILK2001 1:37: {NoThis}")]
    [InlineData("class C(let N: Int) { init(s: String = this.ToString()) : self(1) { } }", $"SILK2001 1:40: {NoThis}")]
    [InlineData("open class B(n: Int)\nclass C : B { init() : super(base.N) { } }", $"SILK2001 2:30: {NoBase}")]
    [InlineData("struct S { func F() { base.ToString() } }", $"SILK2001 1:23: {NoBase}")]
    [InlineData("interface I { func F() { base.ToString() } }", $"SILK2001 1:26: {NoBase}")]
    public void ThisOrBaseWithoutAKeywordToUse_IsAnUndefinedName(string declarations, params string[] errors) => AssertErrors(declarations + Main, errors);
}
