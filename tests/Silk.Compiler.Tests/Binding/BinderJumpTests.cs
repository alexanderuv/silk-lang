using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>break</c> and <c>continue</c>, unlabeled and labeled, and <c>return@label</c>.
/// </summary>
public sealed class BinderJumpTests
{
    [Fact]
    public void Break_TargetsTheInnermostLoop()
    {
        var body = BindMainBody("""
            while true {
                for i in 1...3 { break }
            }
            """);
        var outer = Assert.IsType<BoundWhileStatement>(body[0]);
        var inner = Assert.IsType<BoundForRangeStatement>(outer.Body.Statements[0]);
        var jump = Assert.IsType<BoundBreakExpression>(Assert.IsType<BoundExpressionStatement>(inner.Body.Statements[0]).Expression);

        Assert.Same(inner.Target, jump.Target);
        Assert.Equal(TypeSymbol.Nothing, jump.Type);
    }

    [Fact]
    public void LabeledContinue_TargetsTheNamedLoop()
    {
        var body = BindMainBody("""
            outer@ while true {
                for i in 1...3 { continue@outer }
            }
            """);
        var outer = Assert.IsType<BoundWhileStatement>(body[0]);
        var inner = Assert.IsType<BoundForRangeStatement>(outer.Body.Statements[0]);
        var jump = Assert.IsType<BoundContinueExpression>(Assert.IsType<BoundExpressionStatement>(inner.Body.Statements[0]).Expression);

        Assert.Same(outer.Target, jump.Target);
        Assert.Equal("outer", outer.Target.Name);
        Assert.Null(inner.Target.Name);
    }

    [Theory]
    [InlineData("break", "'break' can only be used inside a loop")]
    [InlineData("continue", "'continue' can only be used inside a loop")]
    public void JumpOutsideALoop_IsAnError(string jump, string message)
    {
        var d = AssertSingleError($$"""
            func Main() {
                {{jump}}
            }
            """, DiagnosticDescriptors.Binder.JumpOutsideLoop, 2, 5);
        Assert.Equal(message, d.Message);
    }

    /// <summary>
    /// The condition of a loop and the bounds of a <c>for</c> are outside its body, so a jump there does not mean that loop.
    /// </summary>
    [Theory]
    [InlineData("while (break) { }", 8)]
    [InlineData("do { } while (continue)", 15)]
    [InlineData("for i in 1...(break) { }", 15)]
    public void JumpInTheHeaderOfALoop_IsOutsideThatLoop(string loop, int column)
        => AssertSingleError($"func Main() {{\n{loop}\n}}", DiagnosticDescriptors.Binder.JumpOutsideLoop, 2, column);

    [Fact]
    public void UnknownLabel_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                while true {
                    break@missing
                }
            }
            """, DiagnosticDescriptors.Binder.UnknownLoopLabel, 3, 15);
        Assert.Equal("There is no enclosing loop labeled 'missing'", d.Message);
    }

    [Fact]
    public void LabelOfASiblingLoop_IsNotInScope()
    {
        AssertSingleError("""
            func Main() {
                first@ while false { }
                while true { continue@first }
            }
            """, DiagnosticDescriptors.Binder.UnknownLoopLabel, 3, 27);
    }

    [Fact]
    public void DuplicateLabelOnNestedLoops_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                outer@ while true {
                    outer@ for i in 1...3 { break@outer }
                }
            }
            """, DiagnosticDescriptors.Binder.DuplicateLoopLabel, 3, 9);
        Assert.Equal("The label 'outer' is already used by an enclosing loop", d.Message);
    }

    [Fact]
    public void SameLabelOnSiblingLoops_IsAllowed()
    {
        AssertNoDiagnostics("""
            func Main() {
                again@ for i in 1...2 { break@again }
                again@ for i in 1...2 { break@again }
            }
            """);
    }

    [Theory]
    [InlineData("return@outer")]
    [InlineData("return@outer 1")]
    public void LabeledReturn_IsNotYetSupported(string statement)
    {
        var d = AssertSingleError($$"""
            func Main() {
                {{statement}}
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 5);
        Assert.Equal("A labeled return ('return@label') is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void LocalFunction_IsNotYetSupported()
    {
        var d = AssertSingleError("""
            func Main() {
                func Inner() { }
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 5);
        Assert.Equal("A local function declaration is not yet supported by the compiler", d.Message);
    }

    // ---- Flow analysis ----

    [Fact]
    public void CodeAfterBreak_IsUnreachable()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                while true {
                    break
                    Print(1)
                }
            }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((4, 9), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void WhileTrueWithBreak_CanComplete()
    {
        AssertSingleError("""
            func F(): Int {
                while true {
                    break
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void BreakOfAnOuterLoop_LetsTheOuterWhileTrueComplete()
    {
        AssertSingleError("""
            func F(): Int {
                outer@ while true {
                    while true { break@outer }
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void BreakOfAnInnerLoop_DoesNotLetTheOuterWhileTrueComplete()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                while true {
                    while true { break }
                }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void CodeAfterWhileTrueWithBreak_IsReachable()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                while true { break }
                return 1
            }
            func Main() { }
            """);
    }

    [Fact]
    public void AssignmentBeforeEveryExit_IsDefiniteAfterTheLoop()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                while true {
                    if c {
                        x = 1
                        break
                    }
                    x = 2
                    break
                }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void AssignmentBeforeOnlySomeExits_IsNotDefiniteAfterTheLoop()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                while true {
                    if c { break }
                    x = 2
                    break
                }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 8, 11);
    }

    [Fact]
    public void ContinueSkipsTheRestOfTheBody_ForTheNextIterationsDefiniteAssignment()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                var i = 0
                while i < 3 {
                    i++
                    if i == 1 {
                        continue
                    }
                    Print(x)
                    x = 1
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 9, 15);
    }

    [Fact]
    public void DeferredLetAssignedThenBreak_IsAssignedOnlyOnce()
    {
        AssertNoDiagnostics("""
            func F() {
                let x: Int
                while true {
                    x = 1
                    break
                }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void JumpAsNothingBranchOfIfExpression_UnifiesWithTheOtherBranch()
    {
        var program = AssertNoDiagnostics("""
            func Main() {
                for i in 1...5 {
                    let half = if i % 2 == 0 { i / 2 } else { continue }
                    let stop = if half < 2 { half } else { break }
                    Print(stop)
                }
            }
            """);
        Assert.NotNull(program);
    }

    [Fact]
    public void CallBindingCalleeOnDemand_KeepsTheCallersLoopsAndScope()
    {
        // B is bound on demand, from inside A's loop, to infer its return type.
        var program = AssertNoDiagnostics("""
            func A() {
                let before = 1
                outer@ while true {
                    let inside = 2
                    let b = B()
                    Print(before + inside + b)
                    if b > 0 { continue }
                    break@outer
                }
            }
            func B() = 3
            func Main() { }
            """);
        var a = program.Functions.Single(f => f.Symbol.Name == "A");
        var loop = Assert.IsType<BoundWhileStatement>(a.Statements[1]);
        var statements = loop.Body.Statements;

        var print = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(statements[2]).Expression);
        Assert.Equal(TypeSymbol.Int, print.Arguments[0].Type);

        var @if = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(statements[3]).Expression);
        var then = Assert.IsType<BoundBlockExpression>(@if.Then);
        var @continue = Assert.IsType<BoundContinueExpression>(Assert.IsType<BoundExpressionStatement>(then.Statements[0]).Expression);
        Assert.Same(loop.Target, @continue.Target);

        var @break = Assert.IsType<BoundBreakExpression>(Assert.IsType<BoundExpressionStatement>(statements[4]).Expression);
        Assert.Same(loop.Target, @break.Target);
    }

    [Fact]
    public void JumpInCalleeBoundOnDemand_DoesNotTargetTheCallersLoop()
    {
        var d = AssertSingleError("""
            func A() {
                while true {
                    Print(B())
                }
            }
            func B() = when { true -> 1; else -> break }
            func Main() { }
            """, DiagnosticDescriptors.Binder.JumpOutsideLoop, 6, 38);
        Assert.Equal("'break' can only be used inside a loop", d.Message);
    }
}
