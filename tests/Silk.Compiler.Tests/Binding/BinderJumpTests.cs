using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>break</c> and <c>continue</c>, unlabeled and labeled, and <c>return@label</c>.
/// </summary>
public class BinderJumpTests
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

    // ---- Flow analysis ----

    [Fact]
    public void CodeAfterBreak_IsUnreachable()
    {
        var (program, text) = Bind("""
            func Main() {
                while true {
                    break
                    Print(1)
                }
            }
            """);
        var d = Assert.Single(program.Diagnostics);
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
}
