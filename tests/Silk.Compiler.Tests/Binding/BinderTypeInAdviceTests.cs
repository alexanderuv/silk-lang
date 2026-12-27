using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The code that a message shows for the user to write names a type so that it is found where the code goes.
/// </summary>
public sealed class BinderTypeInAdviceTests
{
    [Theory]
    [InlineData(
        "class Outer { open class Inner }\nclass C : Outer.Inner",
        "SILK2190 2:11: Base class 'Inner' must be called with parentheses: 'Outer.Inner(...)'")]
    [InlineData(
        "class Outer { open class `object` }\nclass C : Outer . `object`",
        "SILK2190 2:11: Base class 'object' must be called with parentheses: 'Outer.`object`(...)'")]
    [InlineData(
        "class Outer { open class Inner\nclass C : Inner }",
        "SILK2190 2:11: Base class 'Inner' must be called with parentheses: 'Inner(...)'")]
    [InlineData(
        "class Outer { open class Inner }\nclass C : Outer.Inner() { init() : super() { } }",
        "SILK2240 2:11: 'C' calls its base constructor with ': super(...)'; list 'Outer.Inner' without parentheses")]
    [InlineData(
        "class Outer { interface I }; struct S : Outer.I; open class A { open func F(): Outer.I = S() }\nclass C : A() { override func F() = S() }",
        "SILK2197 2:31: 'F' returns the inferred type 'S', but 'A.F' returns 'I'; add the return type ': Outer.I'\n1:75: 'A.F' is declared here")]
    [InlineData(
        "class Outer { interface I { func F(); func G() { F() } } }; struct S : Outer.I { var n = 0; override mutating func F() { n = 1 } }; func H() { var s = S()\ns.G() }",
        "SILK2285 2:3: Calling the default 'I.G' would change a copy of 'S', because its 'F' is 'mutating'; call it on '(s as Outer.I)'\n1:116: 'S.F' is declared here")]
    [InlineData(
        "class Outer { interface I { func Next(): Int\nvar P: Int get() = Next() }\nstruct S : I { var n = 0; override mutating func Next(): Int { n = 1; return n }; func G() { P } } }",
        "SILK2285 3:94: Calling the default 'I.P' would change a copy of 'S', because its 'Next' is 'mutating'; call it on '(self as I)'\n3:50: 'S.Next' is declared here")]
    [InlineData(
        "class Outer { interface I { func F() }; class C : I { override func I.F() { } } }; func G(c: Outer.C) {\nc.F() }",
        "SILK2315 2:3: 'C' implements 'I.F' only for 'I'; use it on '(c as Outer.I)'\n1:71: 'C.I.F' is declared here")]
    public void TypeInAdvice_IsFoundWhereTheCodeGoes(string source, string error)
        => AssertErrors($"{source}\nfunc Main() {{ }}", error);

    /// <summary>
    /// The code that <see cref="TypeInAdvice_IsFoundWhereTheCodeGoes"/> asks for is correct.
    /// </summary>
    [Theory]
    [InlineData("class Outer { open class Inner }; class C : Outer.Inner()")]
    [InlineData("class Outer { open class `object` }; class C : Outer.`object`()")]
    [InlineData("class Outer { open class Inner }; class C : Outer.Inner { init() : super() { } }")]
    [InlineData("class Outer { interface I }; struct S : Outer.I; open class A { open func F(): Outer.I = S() }; class C : A() { override func F(): Outer.I = S() }")]
    [InlineData("class Outer { interface I { func F(); func G() { F() } } }; struct S : Outer.I { var n = 0; override mutating func F() { n = 1 } }; func H() { var s = S(); (s as Outer.I).G() }")]
    [InlineData("class Outer { interface I { func F() }; class C : I { override func I.F() { } } }; func G(c: Outer.C) { (c as Outer.I).F() }")]
    public void CodeThatAMessageAsksFor_HasNoErrors(string source)
        => AssertNoDiagnostics($"{source}\nfunc Main() {{ }}");

    /// <summary>
    /// The cast is of the value as the program names it, if that is a name or several separated by dots. Anything else is not repeated,
    /// because it may be long or do something.
    /// </summary>
    [Theory]
    [InlineData("c.F()", "c as I")]
    [InlineData("(c).F()", "c as I")]
    [InlineData("o . In.`is`.F()", "o.In.`is` as I")]
    [InlineData("n?.F()", "n as I?")]
    [InlineData("o.Maybe?.F()", "o.Maybe as I?")]
    [InlineData("if n != null { n.F() }", "n as I")]
    [InlineData("if v is C { v.F() }", "v as I")]
    [InlineData("n!!.F()", "... as I")]
    [InlineData("C().F()", "... as I")]
    [InlineData("o.Get().F()", "... as I")]
    [InlineData("o.Get().In.`is`.F()", "... as I")]
    [InlineData("(v as C).F()", "... as I")]
    public void CastInAdvice_NamesTheValue(string statement, string cast)
        => AssertErrors(
            $$"""
            interface I { func F() }
            class C : I { override func I.F() { } }
            class Inner(let `is`: C)
            class Outer(let In: Inner, let Maybe: C?) { func Get(): Outer = self }
            func Use(c: C, n: C?, v: Any, o: Outer) {
            {{statement}} }
            func Main() { }
            """,
            $"SILK2315 6:{statement.LastIndexOf("F()", StringComparison.Ordinal) + 1}: 'C' implements 'I.F' only for 'I'; use it on '({cast})'\n2:29: 'C.I.F' is declared here");
}
