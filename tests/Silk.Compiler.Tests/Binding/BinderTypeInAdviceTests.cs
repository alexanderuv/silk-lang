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
        "SILK2285 2:3: Calling the default 'I.G' would change a copy of 'S', because its 'F' is 'mutating'; convert it to 'Outer.I' first and use that value\n1:116: 'S.F' is declared here")]
    [InlineData(
        "class Outer { interface I { func Next(): Int\nvar P: Int get() = Next() }\nstruct S : I { var n = 0; override mutating func Next(): Int { n = 1; return n }; func G() { P } } }",
        "SILK2285 3:94: Calling the default 'I.P' would change a copy of 'S', because its 'Next' is 'mutating'; convert 'self' to 'I' first and use that value\n3:50: 'S.Next' is declared here")]
    [InlineData(
        "class Outer { interface I { func F() }; class C : I { override func I.F() { } } }; func G(c: Outer.C) {\nc.F() }",
        "SILK2315 2:3: 'C' implements 'I.F' only for 'I'; convert it to 'Outer.I' first\n1:71: 'C.I.F' is declared here")]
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
    [InlineData("class Outer { interface I { func F(); func G() { F() } } }; struct S : Outer.I { var n = 0; override mutating func F() { n = 1 } }; func H() { var s = S(); let i: Outer.I = s; i.G() }")]
    [InlineData("class Outer { interface I { func F() }; class C : I { override func I.F() { } } }; func G(c: Outer.C) { (c as Outer.I).F() }")]
    public void CodeThatAMessageAsksFor_HasNoErrors(string source)
        => AssertNoDiagnostics($"{source}\nfunc Main() {{ }}");

    /// <summary>
    /// The advice to convert <c>self</c> names it if the program does not write it, and is there only where a program can use it as a value.
    /// </summary>
    [Theory]
    [InlineData("func G() { F() }", 12, "'self'")]
    [InlineData("func G(n: Int = F()) { }", 17, "'self'")]
    [InlineData("var P: Int get() = F()", 20, "'self'")]
    [InlineData("let P: Int = F()", 14)]
    [InlineData("init { F() }", 8)]
    [InlineData("func G() { self.F() }", 17, "it")]
    [InlineData("func G() { self@C.F() }", 19, "it")]
    [InlineData("func G(n: Int = self.F()) { }", 22, "it")]
    [InlineData("let P: Int = self.F()", 19)]
    [InlineData("init { (self).F() }", 15)]
    [InlineData("init(s: String) : self(F()) { }", 24)]
    [InlineData("init(n: Int = F(), s: String) : self(n) { }", 15)]
    public void AdviceOnSelf_IsThereWhereItCanBeConverted(string member, int column, string? value = null)
    {
        AssertErrors(
            $"interface I {{ func F(): Int }}; class C(let X: Int) : I {{ override func I.F(): Int = 1\n{member} }}\nfunc Main() {{ }}",
            $"SILK2315 2:{column}: 'C' implements 'I.F' only for 'I'{(value is null ? "" : $"; convert {value} to 'I' first")}\n1:74: 'C.I.F' is declared here");

        // The default of an interface has another error where there is no 'self'.
        if (member.Contains(": self(", StringComparison.Ordinal))
            return;

        AssertErrors(
            $"interface I {{ func N(); func F(): Int {{ N(); return 1 }} }}; struct C(var X: Int) : I {{ override mutating func N() {{ X = 1 }}\n{member} }}\nfunc Main() {{ }}",
            $"SILK2285 2:{column}: Calling the default 'I.F' would change a copy of 'C', because its 'N' is 'mutating'{(value is null ? "" : $"; convert {value} to 'I' first and use that value")}\n1:110: 'C.N' is declared here");
    }
}
