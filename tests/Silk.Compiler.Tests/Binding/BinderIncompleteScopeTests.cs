using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding beside a syntax error. What has one directly in it isn't checked: a body, a type or the file. The names that the broken text may
/// declare are not known, so what a use of any name there means isn't either. Mistakes elsewhere are reported.
/// </summary>
public sealed class BinderIncompleteScopeTests
{
    [Theory]
    [InlineData("class C {\nlet P: Int\nfunc S() {\n}\nconstructor(n: Int) {\nP = n\n}\nstatik func Z() {\n}\n}\nfunc Main() { }")]
    [InlineData("fun Main() { }")]
    [InlineData("let X Int = 1\nfunc Main() { Print(X + 1) }")]
    [InlineData("var X Int = 1\nfunc Main() { X = 2 }")]
    [InlineData("func F() -> Int { return 1 }\nfunc Main() { let x: Int = F() }")]
    [InlineData("func F(a: Int) { }\nfunc F(a String) { }\nfunc Main() { F(\"a\") }")]
    [InlineData("clas C { }\nfunc F(c: C): C { return C() }\nfunc Main() { }")]
    [InlineData("namespace N.M\nclas C { }\nfunc F(c: N.M.C) { }\nfunc Main() { }")]
    [InlineData("namespace N\nimport N.C\nclass C(x Int) { }\nfunc Main() { }")]
    [InlineData("func Main() { let x Int = 1; Print(x) }")]
    [InlineData("func F(): Int { retrun 1 }\nfunc Main() { }")]
    [InlineData("func F(): Int\n{ return 1 ) }\nfunc Main() { }")]
    [InlineData("let X: Int\ngte() = 1\nfunc Main() { }")]
    [InlineData("func F(): Int\n= = 1\nfunc Main() { }")]
    [InlineData("func F() { let x = = 1; return 2 }\nfunc G() = F()\nfunc Main() { let x: Int = F() + G(); Print(F()) }")]
    [InlineData("class C {\nfunc F() {\nif true { return 2 }\nlet x = = 1\n}\n}\nfunc Main() { Print(C().F() - 1) }")]
    [InlineData("func F() { return 2 + }\nfunc Main() { Print(F()); let x: Int = F(); Print(F() + 1) }")]
    [InlineData("func F(b: Bool) { if b { return = 1 }; Print(1) }\nfunc Main() { Print(F(true)) }")]
    [InlineData("func F() = if true { 1 1 } else { 2 }\nfunc Main() { let x: Int = F() }")]
    [InlineData("class C {\ninit {\nmissing()\nlet x = = 1\n}\n}\nfunc Main() { }")]
    [InlineData("class C {\ninit(n: Int) {\nmissing()\nlet x = = 1\n}\n}\nfunc Main() { }")]
    [InlineData("func Main() { F() }\n/* helper\nfunc F() { }")]
    [InlineData("/* start\nfunc Main() { }")]
    [InlineData("let X: Int = 1 /* x\nfunc Main() { Print(X) }")]
    public void NothingIsMissingInAFileWithASyntaxError(string source) => AssertSyntaxErrors(1, source);

    [Theory]
    [InlineData("let X Int = 1", "C().X")]
    [InlineData("let X Int = 1", "C().X.Foo")]
    [InlineData("init(x Int) { }", "C(1)")]
    [InlineData("statik func F() { }", "C.F()")]
    [InlineData("statik func F() { }", "C().F()")]
    [InlineData("clas D { }", "C.D()")]
    [InlineData("statik func F() { }\nfunc G() { F(); self.F() }", "C()")]
    [InlineData("let X: Int\nfunc F(a Int) { }", "C()")]
    [InlineData("subscript(i Int): Int { get() = 1 }", "C()[1]")]
    public void NothingIsMissingInATypeWithASyntaxError(string members, string use)
    {
        foreach (var type in new[] { "open class C", "struct C" })
            AssertSyntaxErrors(1, $"{type} {{\n{members}\n}}\nfunc Main() {{ {use} }}");

        AssertSyntaxErrors(1, $"open class B {{\n{members}\n}}\nclass C : B() {{ }}\nfunc Main() {{ {use.Replace("C(1)", "B(1)")} }}");
    }

    [Theory]
    [InlineData("open class B { opn func F() { } }\nclass C : B() { override func F() { } }")]
    [InlineData("interface I { func F(): Int; let P: Int }\nclass C : I { func F( : Int = 1 }")]
    [InlineData("interface I { func F(): Int; let P: Int }\nstruct C : I { let P Int = 1 }")]
    [InlineData("interface I { func F(: Int }\nclass C : I { override func F(): Int = 1 }")]
    [InlineData("abstract class B { abstract func F() }\nclass C : B() { overide func F() { } }")]
    [InlineData("class C {\nvar X: Int\nget() { return 1 1 }\n}")]
    public void NothingIsMissingWhereATypeWithASyntaxErrorInherits(string declarations)
        => AssertSyntaxErrors(1, $"{declarations}\nfunc Main() {{ }}");

    /// <summary>
    /// The broken declaration may be the one that is meant, also if something further out has its name.
    /// </summary>
    [Theory]
    [InlineData("import System\nclass Random(let Seed Int)\nfunc Main() { Print(Random(1).Seed) }")]
    [InlineData("class Print(let X Int)\nfunc Main() { Print(1).X }")]
    [InlineData("func P(n: Int): Int = n\nclass C { class P(let X Int); func F() { P(1).X } }\nfunc Main() { }")]
    [InlineData("class P { }\nclass C { class P(let X Int); func F(): P = P(1) }\nfunc Main() { let p: Int = C().F().X }")]
    [InlineData("class P { }\nclass C { class P { let X Int }; func F(): Int = P().X }\nfunc Main() { }")]
    [InlineData("class P { }\nfunc Main() { class P(let X Int); P(1).X }")]
    public void NameOfABrokenDeclaration_IsNotTheOneFurtherOut(string source) => AssertSyntaxErrors(1, source);

    [Theory]
    [InlineData("func F() { let x = = 1 }\nfunc Main() { Print(missing) }", "SILK2001 2:21")]
    [InlineData("func F() {\nfunc Main( { }\n}", "SILK2004 1:1")]
    [InlineData("class C { statik let X: Int = 1 }\nfunc Main() { missing() }", "SILK2002 2:15")]
    [InlineData("class C { statik let X: Int = 1 }\nclass D { let Y: Int }\nfunc Main() { }", "SILK2138 2:15")]
    [InlineData("class C { statik let X: Int = 1 }\nfunc F(): Int { }\nfunc Main() { }", "SILK2010 2:6")]
    [InlineData("class C { func F() { let x = = 1 }; let Y: Int }\nfunc Main() { }", "SILK2138 1:41")]
    public void OtherMistakes_AreReported(string source, string expected)
    {
        var text = SourceText.From(source);
        Assert.Equal([expected], AnalyzeWithSyntaxErrors(source).Diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return $"{diagnostic.Descriptor.Id} {line}:{column}";
        }));
    }
}
