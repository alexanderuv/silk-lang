using System.Globalization;
using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Analysis;

/// <summary>
/// The warning about an initializer at the top level that uses a function which reads the property being
/// initialized or a later one.
/// </summary>
public sealed class EarlyReadTests
{
    [Fact]
    public void FunctionThatReadsALaterProperty_IsReportedAtItsUse() => AssertWarnings(
        """
        let Greeting = Build()
        let Total = Compute(5)
        let Name = "Ann"
        let Rate = 3
        func Build(): String = "Hi " + Name
        func Compute(n: Int): Int = n * Rate
        func Main() { }
        """,
        "1:16: 'Build' reads 'Name' before it is initialized; declare 'Name' above 'Greeting'",
        "2:13: 'Compute' reads 'Rate' before it is initialized; declare 'Rate' above 'Total'");

    [Theory]
    [InlineData("F()", "func F(): Int = Late", "F")]
    [InlineData("P", "var P: Int get() = Late", "P")]
    [InlineData("C().N", "class C { let N: Int = Late }", "C")]
    [InlineData("C().N", "class C { var N: Int; init { N = Late } }", "C")]
    [InlineData("C(1).N", "class C(let N: Int) { init(a: Int, b: Int) : self(a) { }; init { Print(Late) } }", "C")]
    [InlineData("C(1, 2).N", "class C(let N: Int) { init(a: Int, b: Int) : self(a) { }; init { Print(Late) } }", "C")]
    [InlineData("C(1, 2).N", "class C(let N: Int) { init(a: Int, b: Int) : self(a) { Print(Late) } }", "C")]
    [InlineData("C(1, 2).N", "class C(let N: Int) { init(a: Int, b: Int) : self(Late) { } }", "C")]
    [InlineData("C().N", "open class B { let N: Int = Late }\nclass C : B() { }", "C")]
    [InlineData("C().N", "open class B(let N: Int)\nclass C : B(Late) { }", "C")]
    [InlineData("S(1).N", "struct S(let N: Int) { init { Print(Late) } }", "S")]
    [InlineData("C.D().N", "class C { class D { let N: Int = Late } }", "D")]
    [InlineData("C().F()", "class C { func F(): Int = Late }", "F")]
    [InlineData("C().P", "class C { var P: Int get() = Late }", "P")]
    [InlineData("C().F()", "open class B { func F(): Int = Late }\nclass C : B() { }", "F")]
    [InlineData("(C() as B).F()", "open class B { open func F(): Int = Late }\nclass C : B() { }", "F")]
    [InlineData("(C() as I).F()", "interface I { func F(): Int = Late }\nclass C : I { }", "F")]
    [InlineData("C().F()", "open class B { open func F(): Int = Late }\nclass C : B() { override func F(): Int = super.F() }", "F")]
    [InlineData("Get()?.F() ?? 1", "class C { func F(): Int = Late }\nfunc Get(): C? = C()", "F")]
    [InlineData("F()", "func F(n: Int = Late): Int = n", "F")]
    [InlineData("C().N", "class C(let N: Int = Late)", "C")]
    [InlineData("C().F()", "interface I { func F(n: Int = Late): Int }\nclass C : I { override func F(n: Int): Int = n }", "F")]
    [InlineData("F(b: 1)", "func F(a: Int = Late, b: Int = 2): Int = a", "F")]
    [InlineData("F()", "func F(): Int = G()\nfunc G(): Int = C().N\nclass C { let N: Int = P }\nvar P: Int get() = Late", "F")]
    [InlineData("F(3)", "func F(n: Int): Int = n == 0 ? Late : F(n - 1)", "F")]
    [InlineData("F(3)", "func F(n: Int): Int = n == 0 ? 1 : G(n - 1)\nfunc G(n: Int): Int = n == 0 ? Late : F(n - 1)", "F")]
    [InlineData("F()", "func F(): Int { var n = 0; while n < 3 { for i in 0..<2 { n += Late + 1 } }; return n }", "F")]
    public void EachKindOfStep_IsFollowed(string initializer, string declarations, string name)
        => AssertWarnings(
            $"let First: Int = {initializer}\nlet Late = 5\n{declarations}\nfunc Main() {{ }}",
            $"1:{18 + initializer.IndexOf(name, StringComparison.Ordinal)}: '{name}' reads 'Late' before it is initialized; declare 'Late' above 'First'");

    [Theory]
    [InlineData("func F(): Int { Late += 1; return 1 }")]
    [InlineData("func F(): Int { Late++; return 1 }")]
    [InlineData("func F(): Int { let n = Late--; return n }")]
    [InlineData("func F(): Int { if Late == 0 { Late = 1 }; return 1 }")]
    public void ChangeThatNeedsTheOldValue_IsARead(string function)
        => AssertWarnings(
            $"let First = F()\nvar Late = 5\n{function}\nfunc Main() {{ }}",
            "1:13: 'F' reads 'Late' before it is initialized; declare 'Late' above 'First'");

    [Fact]
    public void FieldPassedByReference_IsARead()
        => AssertWarnings(
            """
            let First = F()
            var Late = System.Numerics.Vector2(1f, 2f)
            func F(): Bool = Float.TryParse("8", &Late.X)
            func Main() { }
            """,
            "1:13: 'F' reads 'Late' before it is initialized; declare 'Late' above 'First'");

    /// <summary>
    /// The type of a struct says which <c>ToString</c> gives its text, whatever type the value has been converted to.
    /// </summary>
    [Theory]
    [InlineData("return \"${S(1)}\"")]
    [InlineData("return \"a\" + 1 + S(1) + 2")]
    [InlineData("Print(S(1)); return \"\"")]
    [InlineData("let s: S? = S(1); return \"$s\"")]
    [InlineData("return \"${S(1) as Any}\"")]
    [InlineData("return \"${if Environment.HasShutdownStarted { 1 as Any } else { S(1) }}\"")]
    [InlineData("return \"${when Environment.ProcessorCount { 1 -> 1 as Any; else -> S(1) }}\"")]
    [InlineData("let a: Any? = null; return \"${a ?? S(1)}\"")]
    [InlineData("let s: S? = S(1); return \"${s ?? (1 as Any)}\"")]
    [InlineData("let a: Any? = null; Print(a ?? S(1)); return \"\"")]
    [InlineData("return \"${Outer(S(1))}\"")]
    public void TextOfAStruct_IsWhatItsToStringReads(string body)
        => AssertWarnings(
            $"let First = F()\nlet Late = 5\nfunc F(): String {{ {body} }}\nstruct S(let N: Int) {{ override func ToString(): String = \"$Late\" }}\nstruct Outer(let Inner: S)\nfunc Main() {{ }}",
            "1:13: 'F' reads 'Late' before it is initialized; declare 'Late' above 'First'");

    [Fact]
    public void AccessorsOfALaterProperty_CountForWhatTheyDoWithTheField()
        => AssertWarnings(
            """
            let First = Get()
            let Second = Set()
            let Third = SetChecked()
            var Read: Int = 1
                get() = field + 1
                set(v) { field = v }
            var Constant: Int = 1
                get() = 2
                set(v) { field = v }
            var Checked: Int = 1
                set(v) { if v != field { field = v } }
            func Get(): Int = Read + Constant
            func Set(): Int { Read = 1; Constant = 2; return 1 }
            func SetChecked(): Int { Checked = 3; return 1 }
            func Main() { }
            """,
            "1:13: 'Get' reads 'Read' before it is initialized; declare 'Read' above 'First'",
            "3:13: 'SetChecked' reads 'Checked' before it is initialized; declare 'Checked' above 'Third'");

    [Theory]
    [InlineData("let Late = 5\nlet First = F()\nfunc F(): Int = Late")]
    [InlineData("let First = 1\nlet Late = 5\nfunc F(): Int = Late")]
    [InlineData("let First = F()\nvar Late = 5\nfunc F(): Int { Late = 1; return 1 }")]
    [InlineData("let First = F()\nvar Late: Int get() = 5\nfunc F(): Int = Late")]
    [InlineData("let First = F()\nlet Late = 5\nfunc F(): Int = 1\nfunc G(): Int = Late")]
    [InlineData("let First = F(1)\nlet Late = 5\nfunc F(n: Int = Late): Int = n")]
    [InlineData("let First = F(1)\nlet Late = 5\nfunc F(n: Int): Int = n\nfunc F(n: String): Int = Late")]
    [InlineData("let First: Int = C(1, 2).N\nlet Late = 5\nclass C { let N: Int; init(n: Int) { N = Late }; init(a: Int, b: Int) { N = a } }")]
    [InlineData("let First: String = \"${C()}\"\nlet Late = 5\nclass C { override func ToString(): String = \"$Late\" }")]
    [InlineData("let First: Int = Make().F()\nlet Late = 5\nabstract class B { abstract func F(): Int }\nclass C : B() { override func F(): Int = Late }\nfunc Make(): B = C()")]
    [InlineData("let First: Int = Make().F()\nlet Late = 5\nopen class B { open func F(): Int = 1 }\nclass C : B() { override func F(): Int = Late }\nfunc Make(): B = C()")]
    public void WhatReadsNoLaterProperty_IsNotReported(string declarations)
        => AssertWarnings($"{declarations}\nfunc Main() {{ }}");

    [Fact]
    public void CodeThatIsNeverReached_IsNotFollowed()
    {
        var (_, diagnostics, _) = Analyze("""
            let First = F()
            let Late = 5
            func F(): Int { return 1; Print(Late) }
            func Main() { }
            """);

        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("let Own: Int = F()\nfunc F(): Int = Own")]
    [InlineData("var Own: Int = F()\nfunc F(): Int = Own++")]
    [InlineData("let Own: Int = F()\nfunc F(): Int = G()\nfunc G(): Int = C().N\nclass C { let N: Int = Own }")]
    [InlineData("var Own: Int = F()\nget() = field + 1\nfunc F(): Int = Own")]
    [InlineData("let Own: Int = F()\nlet Later = 1\nfunc F(): Int = Own")]
    public void FunctionThatReadsThePropertyBeingInitialized_IsReportedWithoutAdvice(string declarations)
        => AssertWarnings($"{declarations}\nfunc Main() {{ }}", "1:16: 'F' reads 'Own' before it is initialized");

    [Theory]
    [InlineData("var Own: Int = F()\nfunc F(): Int { Own = 1; return 2 }")]
    [InlineData("var Own: Int = F()\nget() = 1\nset(v) { field = v }\nfunc F(): Int = Own")]
    public void FunctionThatDoesNotReadTheFieldOfThePropertyBeingInitialized_IsNotReported(string declarations)
        => AssertWarnings($"{declarations}\nfunc Main() {{ }}");

    [Fact]
    public void OwnAndLaterProperty_AreBothReported_AndOnlyTheLaterOneCanMove()
        => AssertWarnings(
            """
            let Own: Int = F()
            let Late = 1
            func F(): Int = Own + Late
            func Main() { }
            """,
            "1:16: 'F' reads 'Own' before it is initialized",
            "1:16: 'F' reads 'Late' before it is initialized; declare 'Late' above 'Own'");

    [Fact]
    public void EachUseAndEachProperty_IsReportedOnce()
        => AssertWarnings(
            """
            let First = F() + F() + G(G(1))
            let A = 1
            let B = 2
            var Both: Int
                get() = A
                set(v) { Print(A) }
            let Block: Int = if A > 0 { Both += 1; 1 } else { 2 }
            func F(): Int = B + A + B + G(A)
            func G(n: Int): Int = n
            func Main() { }
            """,
            "1:13: 'F' reads 'A' before it is initialized; declare 'A' above 'First'",
            "1:13: 'F' reads 'B' before it is initialized; declare 'B' above 'First'",
            "1:19: 'F' reads 'A' before it is initialized; declare 'A' above 'First'",
            "1:19: 'F' reads 'B' before it is initialized; declare 'B' above 'First'");

    [Fact]
    public void CompoundAssignment_IsOneUse()
        => AssertWarnings(
            """
            let First: Int = if true { Both += 1; 1 } else { 2 }
            let Late = 1
            var Both: Int
                get() = Late
                set(v) { Print(Late) }
            func Main() { }
            """,
            "1:28: 'Both' reads 'Late' before it is initialized; declare 'Late' above 'First'");

    [Theory]
    [InlineData("let Late: Int = First + 1")]
    [InlineData("let Late: Int = G()\nfunc G(): Int = First")]
    [InlineData("let Middle = 1\nlet Late: Int = Middle + 1")]
    [InlineData("let Middle = 1\nlet Late: Int = G()\nfunc G(): Int = Middle")]
    [InlineData("var Middle = 1\nlet Late: Int = G()\nfunc G(): Int { Middle = 7; return 1 }")]
    [InlineData("let Late: Int = Make().G()\nabstract class B { abstract func G(): Int }\nclass C : B() { override func G(): Int = First }\nfunc Make(): B = C()")]
    [InlineData("let Late: Int = (C() as I).G()\ninterface I { func G(): Int }\nclass C : I { override func I.G(): Int = First }")]
    [InlineData("let Late: Int = (C() as I).P\ninterface I { let P: Int }\nclass C : I { override var I.P: Int get() = First }")]
    [InlineData("var Middle: Int = 1\nget() = 2\nset(v) { field = v }\nlet Late: Int = Middle + 1")]
    [InlineData("var Zero = 0\nlet Middle: Int = G()\nlet Late: Int = Zero + 1\nfunc G(): Int { Zero = 3; return 1 }")]
    [InlineData("let Middle: Int = Shared + 1\nlet Late: Int = G()\nfunc G(): Int { Shared = 3; return 1 }")]
    [InlineData("let Late: Int = C() == C() ? 1 : 2\nclass C { override func Equals(other: Any?): Bool = First == 7; override func GetHashCode(): Int = 1 }")]
    [InlineData("let Late: Int = S(C()).Equals(S(C())) ? 1 : 2\nstruct S(let V: C)\nclass C { override func Equals(other: Any?): Bool = First == 7; override func GetHashCode(): Int = 1 }")]
    [InlineData("let Late: Int = when C() { C() -> 1; else -> 2 }\nclass C { override func Equals(other: Any?): Bool = First == 7; override func GetHashCode(): Int = 1 }")]
    [InlineData("let Late: Int = String.Format(\"{0}\", C()).Length\nclass C { override func ToString(): String = \"$First\" }")]
    [InlineData("let Late: Int = String.Format(\"{0}\", S(1)).Length\nstruct S(let N: Int) { override func ToString(): String = \"$First\" }")]
    [InlineData("let Late: Int = String.Format(\"{0}\", D()).Length\nopen class C { override func ToString(): String = \"c\" }\nclass D : C() { override func ToString(): String = \"$First\" }")]
    [InlineData("let Late: Int = \"${C()}\".Length\nclass C { override func ToString(): String = \"$First\" }")]
    public void PropertyThatCannotMoveUp_IsReportedWithoutAdvice(string declarations)
        => AssertWarnings(
            $"var Shared = 0\nlet First: Int = F()\n{declarations}\nfunc F(): Int = Late\nfunc Main() {{ }}",
            "2:18: 'F' reads 'Late' before it is initialized");

    [Fact]
    public void PropertyThatIsOnlyNamed_WhereNothingRuns_LeavesTheAdviceOut()
    {
        var diagnostics = Describe("""
            let First: Int = F()
            let Late: Int = if B() { while true { }; First } else { 3 }
            func B(): Bool = false
            func F(): Int = Late
            func Main() { }
            """);

        Assert.Equal(["2:42: Unreachable code", "1:18: 'F' reads 'Late' before it is initialized"], diagnostics);
    }

    [Theory]
    [InlineData("String.Format(\"{0}\", 1).Length\nopen class C { open func Show(): String = \"$First\" }\nclass D : C() { override func Show(): String = \"$First\" }")]
    [InlineData("Make().G()\ninterface I { func G(): Int }\nabstract class A : I\nclass C : A() { override func G() = 1; override func ToString(): String = \"$First\" }\nfunc Make(): A = C()")]
    public void OverrideThatTheCallCannotRun_DoesNotLeaveTheAdviceOut(string declarations)
        => AssertWarnings(
            $"let First: Int = F()\nlet Late: Int = {declarations}\nfunc F(): Int = Late\nfunc Main() {{ }}",
            "1:18: 'F' reads 'Late' before it is initialized; declare 'Late' above 'First'");

    [Fact]
    public void TypeUsedByTheNameOfAnImport_IsReported()
        => AssertWarnings(
            """
            namespace Shop
            import Shop.C as D
            let First: Int = D().N
            let Late = 3
            class C { let N: Int = Late }
            func Main() { }
            """,
            "3:18: 'C' reads 'Late' before it is initialized; declare 'Late' above 'First'");

    [Fact]
    public void Advice_CountsOnlyWhatTheMoveWouldPass()
        => AssertWarnings(
            """
            let Zero = 0
            let First: Int = F()
            let Second: Int = F()
            let Late: Int = Zero + First + G()
            let Last = 1
            func F(): Int = Late
            func G(): Int = Last
            func Main() { }
            """,
            "2:18: 'F' reads 'Late' before it is initialized",
            "3:19: 'F' reads 'Late' before it is initialized; declare 'Late' above 'Second'",
            "4:32: 'G' reads 'Last' before it is initialized; declare 'Last' above 'Late'");

    [Theory]
    [InlineData("let First: Int = F() + Late\nlet Late = 5\nfunc F(): Int = 1", "1:24: 'Late' cannot be used in this initializer because it is not initialized yet")]
    [InlineData("let First: Int = F(\"\")\nlet Late = 5\nfunc F(n: Int): Int = Late", "1:20: Argument for parameter 'n' of 'F': cannot convert type 'String' to 'Int'")]
    [InlineData("let First: Int = F()\nlet Late: Int\nfunc F(): Int = Late", "2:5: Top-level property 'Late' must have an initializer")]
    [InlineData("let First: Int = F()\nconst let Late = 5\nfunc F(): Int = Late", "2:1: The modifier 'const' is not yet supported by the compiler")]
    [InlineData("let First = 1\nlet Wrong = F() + x\nlet Late = 5\nfunc F(): Int = Late", "2:19: The name 'x' does not exist in the current context")]
    public void Error_IsNotReportedAgain(string declarations, string error)
        => Assert.Equal([error], Describe($"{declarations}\nfunc Main() {{ }}"));

    [Fact]
    public void ErrorInTheLaterInitializer_LeavesTheAdviceOut()
        => Assert.Equal(
            ["2:19: The name 'x' does not exist in the current context", "1:18: 'F' reads 'Late' before it is initialized"],
            Describe("let First: Int = F()\nlet Late: Int = G(x)\nfunc F(): Int = Late\nfunc G(n: Int): Int = n\nfunc Main() { }"));

    [Fact]
    public void ManyInitializersThatShareALongChain_AreAllReported()
    {
        const int Count = 1_000;
        var early = Lines(static i => $"let P{i}: Int = F0()");
        var late = Lines(static i => $"let Q{i}: Int = G0()");
        var reads = Lines(static i => $"Print(Q{i})");
        var chains = Lines(static i => $"func F{i}(): Int = F{i + 1}()\nfunc G{i}(): Int = G{i + 1}()");

        // Each of the later properties is reported once at the first initializer, and one of them at each of the others.
        Assert.Equal(
            Count + Count,
            Describe($$"""
                let First: Int = ReadAll()
                {{early}}
                {{late}}
                {{chains}}
                func F{{Count}}(): Int = Q0
                func G{{Count}}(): Int = 1
                func ReadAll(): Int {
                {{reads}}
                return 1
                }
                func Main() { }
                """).Count);

        static string Lines(Func<int, string> line) => string.Join('\n', Enumerable.Range(0, Count).Select(line));
    }

    /// <summary>
    /// Asserts that <paramref name="source"/> has exactly the warnings <paramref name="expected"/>, in order, and no error.
    /// </summary>
    private static void AssertWarnings(string source, params string[] expected)
    {
        var (_, diagnostics, _) = Analyze(source);
        Assert.All(diagnostics, static diagnostic => Assert.Equal(("SILK2364", DiagnosticSeverity.Warning), (diagnostic.Descriptor.Id, diagnostic.Severity)));
        Assert.Equal(expected, Describe(source));
    }

    /// <summary>
    /// Gets each diagnostic of <paramref name="source"/> as <c>line:column: message</c>.
    /// </summary>
    private static List<string> Describe(string source)
    {
        var (_, diagnostics, text) = Analyze(source);
        return [.. diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return string.Create(CultureInfo.InvariantCulture, $"{line}:{column}: {diagnostic.Message}");
        })];
    }
}
