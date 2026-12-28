using Silk.Compiler;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Programs whose validity depends on flow analysis, compiled and executed.
/// </summary>
public sealed class FlowAnalysisTests
{
    [Fact]
    public async Task AssignmentOnBothBranches_RunsWithTheAssignedValue()
    {
        await AssertRunsAsync("""
            func Pick(c: Bool): String {
                let label: String
                if c { label = "yes" } else { label = "no" }
                return label
            }
            func Main() {
                Print(Pick(true))
                Print(Pick(false))
            }
            """, "yes\nno\n");
    }

    /// <summary>
    /// A branch reads what the condition assigns on the paths that lead to it, with a value for each path (rule 6.7.1).
    /// </summary>
    [Fact]
    public Task AssignmentInACondition_CanBeReadInItsBranch()
        => AssertRunsAsync("""
            class Box(var X: Int) {
                func Plus(n: Int): Box? = n > 0 ? Box(X + n) : null
                func Is(n: Int): Bool = X == n
            }
            func Parse(s: String?): Int {
                let n: Int
                if s != null && Int.TryParse(s, &n) { return n }
                return -1
            }
            func ParseOr(s: String?, other: Int): Int {
                var n: Int
                if s == null || !Int.TryParse(s, &n) { n = other }
                return n
            }
            func ParseLast(first: String, second: String): Int {
                let n: Int
                if !(first == "" || (first == "-" ? !Int.TryParse(second, &n) : !Int.TryParse(first, &n))) { return n }
                return -2
            }
            func Add(b: Box?, s: String): Int {
                let n: Int
                if b?.Plus(Int.TryParse(s, &n) ? n : 0)?.Is(n + 1) ?? false { return n }
                let r = b?.Plus(3)?.Plus(1)
                return r?.X ?? -3
            }
            func Find(text: String, other: String?): Int {
                var n: Int
                var i = 0
                outer@ while true {
                    while i == text.Length || !Int.TryParse(text[i].ToString(), &n) {
                        if i == text.Length { return Int.TryParse(other ?? break@outer, &n) ? n * 10 : -4 }
                        i++
                    }
                    return n
                }
                return -5
            }
            func Main() {
                Print("${Parse("5")} ${Parse("x")} ${Parse(null)}")
                Print("${ParseOr("6", 1)} ${ParseOr(null, 2)}")
                Print("${ParseLast("7", "")} ${ParseLast("-", "8")} ${ParseLast("-", "y")} ${ParseLast("", "9")}")
                Print("${Add(Box(1), "4")} ${Add(Box(1), "0")} ${Add(null, "4")}")
                Print("${Find("ab3d", null)} ${Find("ab", "6")} ${Find("ab", "y")} ${Find("ab", null)}")
            }
            """, "5 -1 -1\n6 2\n7 8 -2 -2\n4 5 -3\n3 60 -4 -5\n");

    [Fact]
    public async Task FunctionReturningFromBothBranches_Runs()
    {
        await AssertRunsAsync("""
            func Max(a: Int, b: Int): Int {
                if a > b { return a } else { return b }
            }
            func Main() {
                Print(Max(3, 7))
                Print(Max(9, 2))
            }
            """, "7\n9\n");
    }

    [Fact]
    public async Task FunctionEndingInWhileTrue_ReturnsFromInsideTheLoop()
    {
        await AssertRunsAsync("""
            func FirstSquareAbove(n: Int): Int {
                var i = 0
                while true {
                    if i * i > n { return i * i }
                    i++
                }
            }
            func Main() {
                Print(FirstSquareAbove(10))
            }
            """, "16\n");
    }

    [Fact]
    public async Task FunctionEndingInDoWhileTrue_ReturnsFromInsideTheLoop()
    {
        await AssertRunsAsync("""
            func Collatz(start: Int): Int {
                var n = start
                var steps = 0
                do {
                    if n == 1 { return steps }
                    if n % 2 == 0 { n = n / 2 } else { n = 3 * n + 1 }
                    steps++
                } while true
            }
            func Main() {
                Print(Collatz(6))
            }
            """, "8\n");
    }

    [Fact]
    public async Task ReturnInsideUnitFunction_StopsIt()
    {
        await AssertRunsAsync("""
            func Check(x: Int) {
                if x < 0 {
                    Print("negative")
                    return
                }
                Print("ok")
            }
            func Main() {
                Check(-1)
                Check(1)
            }
            """, "negative\nok\n");
    }

    [Fact]
    public async Task ReturnNestedInAnArgument_LeavesTheFunctionBeforeTheCall()
    {
        await AssertRunsAsync("""
            func Sum(a: Int, b: Int): Int {
                Print("called")
                return a + b
            }
            func F(): Int {
                return Sum(1, return 2)
            }
            func Main() {
                Print(F())
            }
            """, "2\n");
    }

    [Fact]
    public async Task UnreachableCode_IsAWarningAndTheProgramStillRuns()
    {
        await AssertRunsAsync("""
            func Main() {
                Print("before")
                return
                Print("after")
            }
            """, "before\n");
    }

    /// <summary>
    /// The first statement after a call that never returns, or after a <c>try</c> that cannot complete, never runs. The code in a
    /// <c>finally</c> and in a <c>catch</c> that nothing leads to is not reported (rule 6.28).
    /// </summary>
    [Fact]
    public async Task CodeAfterATryThatCannotComplete_IsAWarningAndTheProgramStillRuns()
    {
        const string Source = """
            func Fail(): Nothing {
                throw FormatException("failed")
            }

            func Leave(n: Int): Int {
                try {
                    if n == 0 {
                        Fail()
                        Print("after the call")
                    }
                    return n
                } catch e: FormatException {
                    throw TimeoutException(e.Message)
                } finally {
                    Print("finally ${n}")
                }
                Print("after the 'try'")
                Print("not reported again")
            }

            func Main() {
                try {
                } catch {
                    Print("nothing leads here")
                }
                Print(Leave(1))
                try {
                    Print(Leave(0))
                } catch e: TimeoutException {
                    Print(e.Message)
                }
                Environment.Exit(0)
                Print("after the end")
            }
            """;
        var text = SourceText.From(Source);
        var diagnostics = new Compilation(text, "program").Compile(new InMemoryAssemblyOutput());

        Assert.Equal(
            [("SILK2032", (9, 13)), ("SILK2032", (17, 5)), ("SILK2032", (33, 5))],
            diagnostics.Select(diagnostic => (diagnostic.Descriptor.Id, text.GetLineAndColumn(diagnostic.Span.Start))));

        // The test process would end with the call.
        await AssertRunsAsync(Source.Replace("Environment.Exit(0)", "return", StringComparison.Ordinal), "finally 1\n1\nfinally 0\nfailed\n");
    }

    /// <summary>
    /// A body that only runs after a condition that never ends is reported once, at its first statement, and the code after it is not
    /// reported again (rule 6.28).
    /// </summary>
    [Fact]
    public async Task BodyBehindAConditionThatNeverEnds_IsAWarningAndTheProgramStillRuns()
    {
        const string Source = """
            func Fail(name: String): Nothing {
                throw Exception(name)
            }

            func Last(n: Int): Int = n

            func Enter(construct: Int) {
                when construct {
                    1 -> {
                        if Fail("if") {
                            Print("a")
                        }
                        Print("not reported again")
                    }
                    2 -> {
                        while Fail("while") {
                            Print("b")
                            Print("c")
                        }
                    }
                    3 -> {
                        when {
                            Fail("when") -> Print("d")
                            else -> Print("e")
                        }
                    }
                    else -> {
                        for i in 1...Last(Fail("for")) {
                            Print(i)
                        }
                    }
                }
            }

            func Main() {
                for i in 1...4 {
                    try {
                        Enter(i)
                    } catch e: Exception {
                        Print(e.Message)
                    }
                }
                if false {
                    Print("a constant condition is not reported")
                }
            }
            """;
        var text = SourceText.From(Source);
        var diagnostics = new Compilation(text, "program").Compile(new InMemoryAssemblyOutput());

        Assert.Equal(
            [
                ("SILK2032", "Unreachable code", (11, 17)),
                ("SILK2032", "Unreachable code", (17, 17)),
                ("SILK2032", "Unreachable code", (23, 33)),
                ("SILK2032", "Unreachable code", (29, 17)),
            ],
            diagnostics.Select(diagnostic => (diagnostic.Descriptor.Id, diagnostic.Message, text.GetLineAndColumn(diagnostic.Span.Start))));
        await AssertRunsAsync(Source, "if\nwhile\nwhen\nfor\n");
    }

    [Fact]
    public async Task ConstructorBodyAfterAnInitBlockThatNeverEnds_IsAWarningAndTheProgramStillRuns()
    {
        const string Source = """
            class A {
                init { while true { } }
                init(n: Int) { Print("never") }
            }
            struct B {
                init { while true { } }
                init(n: Int) { Print("never") }
            }
            func Main() { Print("done") }
            """;
        var text = SourceText.From(Source);
        var diagnostics = new Compilation(text, "program").Compile(new InMemoryAssemblyOutput());

        Assert.Equal(
            [("SILK2032", "Unreachable code", (3, 20)), ("SILK2032", "Unreachable code", (7, 20))],
            diagnostics.Select(diagnostic => (diagnostic.Descriptor.Id, diagnostic.Message, text.GetLineAndColumn(diagnostic.Span.Start))));
        await AssertRunsAsync(Source, "done\n");
    }

    [Fact]
    public void UseBeforeAssignment_ProducesNoAssembly()
    {
        var (diagnostics, text) = CompileWithErrors("""
            func Main() {
                var x: Int
                Print(x)
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable.Id, diagnostic.Descriptor.Id);
        Assert.Equal((3, 11), text.GetLineAndColumn(diagnostic.Span.Start));
    }

    [Fact]
    public void MissingReturnOnOneBranch_ProducesNoAssembly()
    {
        var (diagnostics, _) = CompileWithErrors("""
            func F(c: Bool): Int {
                if c { return 1 }
            }
            func Main() { }
            """);
        Assert.Contains(diagnostics, d => d.Descriptor.Id == DiagnosticDescriptors.Binder.MissingReturnValue.Id);
    }

    [Fact]
    public async Task WhenConditionThatNeverCompletes_ReturnsFromTheFunction()
    {
        await AssertRunsAsync("""
            func F(x: Bool) {
                when {
                    x, (return) -> Print("matched")
                }
                Print("after")
            }
            func Main() {
                F(true)
                F(false)
            }
            """, "matched\nafter\n");
    }

    [Fact]
    public async Task WhenConditionThatNeverCompletesFirst_ReturnsBeforeTheOthers()
    {
        await AssertRunsAsync("""
            func F(x: Bool) {
                when {
                    (return), x -> Print("matched")
                }
                Print("after")
            }
            func Main() {
                F(true)
                Print("done")
            }
            """, "done\n");
    }

    /// <summary>
    /// A misspelled call of a function that never returns causes only its own error, and the corrected program runs.
    /// </summary>
    [Fact]
    public async Task MisspelledCallThatWouldNeverReturn_IsTheOnlyError()
    {
        const string Source = """
            func Fail(m: String): Nothing {
                throw Exception(m)
            }

            func F(c: Bool): Int {
                if c {
                    return 1
                }
                Fial("f")
            }

            func H(c: Bool): Int {
                let x: Int
                if c {
                    x = 2
                } else {
                    Fial("h")
                }
                return x
            }

            func Exit(c: Bool): Int {
                when c {
                    true -> return 3
                    else -> Environment.Exitt(1)
                }
            }

            func Leave(c: Bool): Int {
                if c {
                    return 4
                }
                Enviroment.Exit(1)
            }

            func Main() {
                Print(F(true) + H(true) + Exit(true) + Leave(true))
                try {
                    F(false)
                } catch e: Exception {
                    Print(e.Message)
                }
                H(false)
            }
            """;
        AssertDiagnostics(
            Source,
            "SILK2002 9:5: The function 'Fial' does not exist",
            "SILK2002 17:9: The function 'Fial' does not exist",
            "SILK2065 25:29: The type 'Environment' has no member named 'Exitt'",
            "SILK2001 33:5: The name 'Enviroment' does not exist in the current context");

        var result = await RunAsync(Source
            .Replace("Fial", "Fail", StringComparison.Ordinal)
            .Replace("Exitt", "Exit", StringComparison.Ordinal)
            .Replace("Enviroment", "Environment", StringComparison.Ordinal));
        Assert.Equal(("10\nf\n", "h"), (result.Output, result.Exception?.Message));
    }

    [Fact]
    public void FlowErrors_AreReportedWithBindingErrors()
    {
        var (diagnostics, text) = CompileWithErrors("""
            func F(x: Int): Int {
                when x {
                    "a" -> return 1
                }
            }
            func Main() {
                var y: Int
                Print(y)
            }
            """);
        // In source order: the missing return at F's name comes before the binding error in its body.
        Assert.Collection(diagnostics,
            d =>
            {
                Assert.Equal(DiagnosticDescriptors.Binder.MissingReturnValue.Id, d.Descriptor.Id);
                Assert.Equal((1, 6), text.GetLineAndColumn(d.Span.Start));
            },
            d => Assert.Equal(DiagnosticDescriptors.Binder.UndefinedBinaryOperator.Id, d.Descriptor.Id),
            d =>
            {
                Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable.Id, d.Descriptor.Id);
                Assert.Equal((8, 11), text.GetLineAndColumn(d.Span.Start));
            });
    }
}
