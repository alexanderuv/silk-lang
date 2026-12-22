using Silk.Compiler.Analysis;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Tests.Lowering;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Analysis;

/// <summary>
/// Flow analysis of the lowered program: reachability (missing returns and
/// unreachable code), definite assignment, and single assignment of <c>let</c>.
/// </summary>
public sealed class FlowAnalysisTests
{
    // ---- Lowered nodes ----

    [Fact]
    public void RightOperandOfACoalesce_MayNotRun()
    {
        var (bound, text) = Bind("""
            func Main() {
                var x: Int
                var y: Int
                let s = if Environment.HasShutdownStarted { "a" } else { x = y; "b" }
                Print(x)
            }
            """);
        Assert.Empty(bound.Diagnostics);
        var program = NodeReplacer.Lower(bound, forIf: static conditional => new BoundCoalesceExpression(
            conditional.Syntax, conditional.Then, conditional.Else ?? throw new InvalidOperationException("The conditional has two branches.")));

        var diagnostics = FlowAnalysis.Analyze(program).ToList();

        // y is read in the operand, and what the operand assigns to x is not certain after it.
        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable.Id, diagnostic.Descriptor.Id));
        Assert.Equal([(4, 66), (5, 11)], diagnostics.Select(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start)));
    }

    // ---- Methods, and functions without a body ----

    [Theory]
    [InlineData("func F(): Int { Print(1) }", "SILK2010", 6)]
    [InlineData("func F() { let a: Int; Print(a) }", "SILK2030", 30)]
    [InlineData("func F() { let a: Int; a = 1; a = 2 }", "SILK2031", 31)]
    [InlineData("func F(n: Int = if true { let a: Int; a } else { 1 }) { }", "SILK2030", 39)]
    [InlineData("func F() { return; Print(1) }", "SILK2032", 20)]
    public void Method_IsAnalyzed(string method, string id, int column)
    {
        var (_, diagnostics, text) = Analyze($"struct S {{\n{method}\n}}\nfunc Main() {{ }}");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal((id, (2, column)), (diagnostic.Descriptor.Id, text.GetLineAndColumn(diagnostic.Span.Start)));
    }

    [Theory]
    [InlineData("self = s", 18)]
    [InlineData("s.X = 1", 11)]
    [InlineData("s.X += 1", 11)]
    [InlineData("s.F()", 11)]
    public void ChangeOfAStruct_ReadsTheLocalsItUses(string statement, int column)
        => AssertSingleError(
            $"struct S(var X: Int) {{ mutating func F() {{\nvar s: S; {statement} }} }}\nfunc Main() {{ }}",
            DiagnosticDescriptors.Binder.UnassignedVariable, 2, column);

    // Changing a struct inside a struct uses the outer one twice, and is still one error.
    [Theory]
    [InlineData("o.In.X = 1", 1)]
    [InlineData("o.In.X = n", 1)]
    [InlineData("o.In.X += 1", 1)]
    [InlineData("let old = o.In.X++", 11)]
    [InlineData("o.In.F()", 1)]
    public void ChangeOfAStructInsideAStruct_ReportsAnUnassignedLocalOnce(string statement, int column)
        => AssertSingleError(
            $"struct S(var X: Int) {{ mutating func F() {{ }} }}\nstruct Outer(var In: S)\nfunc G(n: Int) {{ var o: Outer\n{statement} }}\nfunc Main() {{ }}",
            DiagnosticDescriptors.Binder.UnassignedVariable, 4, column);

    [Fact]
    public void JumpInTheValueOfANestedChange_MakesOnlyTheCodeAfterItUnreachable()
    {
        var (_, diagnostics, text) = Analyze(
            "struct S(var X: Int) { mutating func F(n: Int) { } }\nstruct Outer(var In: S)\nfunc G(o: Outer) { var v = o; v.In.X = return }\nfunc H(o: Outer) { var v = o; v.In.F(return)\nv.In.X = 1 }\nfunc Main() { }");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(("SILK2032", (5, 1)), (diagnostic.Descriptor.Id, text.GetLineAndColumn(diagnostic.Span.Start)));
    }

    [Fact]
    public void FunctionWithoutABody_IsNotReportedForAMissingReturn()
        => AssertSingleError("func F(): Int\nfunc Main() { }", DiagnosticDescriptors.Binder.MissingBody, 1, 6);

    // ---- Variables passed by reference ----

    [Theory]
    [InlineData("var n: Int", "if Int.TryParse(\"1\", &n) && n > 0 { Print(n) }")]
    [InlineData("let n: Int", "Int.TryParse(\"1\", &n); Print(n)")]
    [InlineData("var n: Int", "Int.TryParse(\"1\", &n); n = 2; Int.TryParse(\"1\", &n)")]
    [InlineData("let n: Int", "if Environment.HasShutdownStarted { n = 1 } else { Int.TryParse(\"1\", &n) }; Print(n)")]
    [InlineData("var n: Int", "Math.DivRem(result: &n, a: 7, b: 2); Print(n)")]
    [InlineData("var n = 1", "System.Threading.Interlocked.Increment(&n)")]
    public void OutArgument_AssignsTheLocalAfterTheCall(string declaration, string uses)
        => AssertNoDiagnostics($"func Main() {{\n{declaration}\n{uses}\n}}");

    [Theory]
    [InlineData("var n: Int", "Math.DivRem(n, 2, &n)", 13)]
    [InlineData("var n: Int", "Math.DivRem(result: &n, a: n, b: 2)", 28)]
    [InlineData("var n: Int", "System.Threading.Interlocked.Increment(&n)", 41)]
    [InlineData("var v: System.Numerics.Vector2", "Float.TryParse(\"1\", &v.X)", 22)] // The struct is not assigned by its field
    public void UnassignedLocal_IsReadBeforeTheCall(string declaration, string call, int column)
        => AssertSingleError($"func Main() {{\n{declaration}\n{call}\n}}", DiagnosticDescriptors.Binder.UnassignedVariable, 3, column);

    [Theory]
    [InlineData("let n = 1", "Int.TryParse(\"1\", &n)", 20)]
    [InlineData("let n: Int", "do { Int.TryParse(\"1\", &n) } while Environment.HasShutdownStarted", 25)]
    [InlineData("let n: Int", "Int.TryParse(\"1\", &n); n = 1", 24)]
    public void LetThatMayBeAssigned_IsAssignedAgain(string declaration, string statements, int column)
        => AssertSingleError($"func Main() {{\n{declaration}\n{statements}\n}}", DiagnosticDescriptors.Binder.LetAlreadyAssigned, 3, column);

    // ---- Members ----

    [Theory]
    [InlineData("let sb: System.Text.StringBuilder", "Print(sb.Length)", 7)]
    [InlineData("let sb: System.Text.StringBuilder", "sb.Length = 1", 1)]
    [InlineData("let sb: System.Text.StringBuilder", "sb.Length += 1", 1)]
    [InlineData("let sb: System.Text.StringBuilder", "sb.Length++", 1)]
    [InlineData("var v: System.Numerics.Vector2", "Print(v.X)", 7)]
    [InlineData("var v: System.Numerics.Vector2", "v.X = 1f", 1)]
    [InlineData("var v: System.Numerics.Vector2", "v.X += 1f", 1)]
    [InlineData("var v: System.Numerics.Vector2", "v.X--", 1)]
    public void MemberOfAnUnassignedLocal_IsReportedOnce(string declaration, string use, int column)
        => AssertSingleError($"func Main() {{\n{declaration}\n{use}\n}}", DiagnosticDescriptors.Binder.UnassignedVariable, 3, column);

    [Fact]
    public void AssigningAMember_DoesNotAssignTheLocal()
    {
        // Each variable is reported once per path, and only one of the two paths assigns the member.
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                var v: System.Numerics.Vector2
                if Environment.HasShutdownStarted { v.X = 1f }
                Print(v.X)
            }
            """);

        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable.Id, diagnostic.Descriptor.Id));
        Assert.Equal([(3, 41), (4, 11)], diagnostics.Select(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start)));
    }

    [Fact]
    public void ObjectOfAnAssignment_RunsBeforeTheValue()
        => AssertNoDiagnostics("""
            func Main() {
                let n: Int
                (if (true) { n = 1
                    System.Text.StringBuilder() } else { n = 2
                    System.Text.StringBuilder() }).Capacity = n
            }
            """);

    [Fact]
    public void JumpInAnArgumentOrAnAssignedValue_MakesTheCodeAfterItUnreachable()
    {
        AssertWarnsUnreachable("Math.Sqrt(return)\nPrint(1)", 3);
        AssertWarnsUnreachable("var v = System.Numerics.Vector2(); v.X = return\nPrint(1)", 3);
        AssertWarnsUnreachable("Environment.ExitCode = return\nPrint(1)", 3);

        static void AssertWarnsUnreachable(string body, int line)
        {
            var (_, diagnostics, text) = Analyze($"func Main() {{\n{body}\n}}");
            var diagnostic = Assert.Single(diagnostics);
            Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode.Id, diagnostic.Descriptor.Id);
            Assert.Equal((line, 1), text.GetLineAndColumn(diagnostic.Span.Start));
        }
    }

    [Fact]
    public void EnvironmentExit_IsAnOrdinaryCall()
    {
        AssertNoDiagnostics("func Main() {\nEnvironment.Exit(1)\nPrint(1)\n}");
        AssertSingleError("func F(): Int { Environment.Exit(1) }\nfunc Main() { }", DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    // ---- Receivers ----

    [Fact]
    public void ReceiverOfACall_MustBeAssigned()
        => AssertSingleError("""
            func Main() {
                let text: String
                text.Trim()
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);

    [Fact]
    public void ReceiverOfACall_RunsBeforeTheArguments()
    {
        AssertNoDiagnostics("""
            func Main() {
                let n: Int
                (if (true) { n = 1
                    "a" } else { n = 2
                    "b" }).PadLeft(n)
            }
            """);

        AssertSingleError("""
            func Main() {
                let n: Int
                n.CompareTo(if (true) { n = 1
                    1 } else { 2 })
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);
    }

    [Fact]
    public void ArgumentThatJumps_MakesTheCallUnreachable()
        => AssertNoDiagnostics("""
            func F(): Int {
                "a".PadLeft(return 1)
            }
            func Main() { }
            """);

    // ---- Missing return ----

    [Fact]
    public void BothBranchesReturn_SatisfiesTheReturnType()
    {
        AssertNoDiagnostics("""
            func F(c: Bool): Int {
                if c { return 1 } else { return 2 }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void ElseIfChainWhereEveryBranchReturns_SatisfiesTheReturnType()
    {
        AssertNoDiagnostics("""
            func F(x: Int): Int {
                if x < 0 { return -1 } else if x == 0 { return 0 } else { return 1 }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void OnlyOneBranchReturns_ReportsMissingReturn()
    {
        var d = AssertSingleError("""
            func F(c: Bool): Int {
                if c { return 1 }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
        Assert.Equal("Function 'F' must return a value of type 'Int'", d.Message);
    }

    [Fact]
    public void OnlyElseBranchReturns_ReportsMissingReturn()
    {
        AssertSingleError("""
            func F(c: Bool): Int {
                if c { Print(1) } else { return 2 }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void WhileTrueWithoutTrailingReturn_IsValid()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                var i = 0
                while true {
                    if i > 3 { return i }
                    i++
                }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void DoWhileTrueWithoutTrailingReturn_IsValid()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                var i = 0
                do {
                    i++
                    if i > 3 { return i }
                } while true
            }
            func Main() { }
            """);
    }

    [Fact]
    public void WhileWithConditionWithoutTrailingReturn_ReportsMissingReturn()
    {
        AssertSingleError("""
            func F(c: Bool): Int {
                while c {
                    return 1
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void ParenthesizedTrue_StillCountsAsAnInfiniteLoop()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                while (true) { }
            }
            func Main() { }
            """);
    }

    // ---- Unreachable code ----

    [Fact]
    public void StatementAfterReturn_IsReportedAsUnreachableWarning()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                return
                Print(1)
                Print(2)
            }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
        Assert.Equal("Unreachable code", d.Message);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void StatementAfterIfWhereBothBranchesReturn_IsUnreachable()
    {
        var (_, diagnostics, text) = Analyze("""
            func F(c: Bool): Int {
                if c { return 1 } else { return 2 }
                return 3
            }
            func Main() { }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void StatementAfterWhileTrue_IsUnreachable()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                while true { }
                Print(1)
            }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    // ---- Definite assignment ----

    [Fact]
    public void UseBeforeAssignment_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                var x: Int
                Print(x)
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 11);
        Assert.Equal("Variable 'x' must be assigned before it is used", d.Message);
    }

    [Fact]
    public void UseOfUnassignedLet_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                Print(x + 1)
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 11);
    }

    [Fact]
    public void AssignmentOnOnlyOneBranch_IsNotDefinite()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void AssignmentInThenBranchOnly_IsNotDefinite()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 } else { Print("no") }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void AssignmentOnlyInsideWhileBody_IsNotDefinite()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                while c { x = 1 }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void AssignmentInsideDoWhileBody_IsDefinite()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                do { x = 1 } while c
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void AssignmentOnBothBranches_IsDefinite()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 } else { x = 2 }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void BranchThatReturns_DoesNotNeedToAssign()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 } else { return }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void ReadInsideLoopBeforeAssignmentInIt_IsAnError()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                while c {
                    Print(x)
                    x = 1
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 15);
    }

    [Fact]
    public void IncrementOfUnassignedVar_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                var x: Int
                x++
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);
    }

    [Fact]
    public void CompoundAssignmentOfUnassignedVar_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                var x: Int
                x += 1
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);
    }

    [Fact]
    public void UnassignedVariable_IsReportedOncePerPath()
    {
        var (_, diagnostics, _) = Analyze("""
            func Main() {
                var x: Int
                Print(x)
                Print(x)
            }
            """);
        Assert.Single(diagnostics);
    }

    [Fact]
    public void ShortCircuitRightOperand_DoesNotMakeAssignmentsDefinite()
    {
        // The right operand of && only runs sometimes.
        AssertSingleError("""
            func F(c: Bool, d: Bool) {
                var x: Int
                if c && d { x = 1 }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    // ---- let assigned once ----

    [Fact]
    public void DeferredLet_AssignedOnEachBranch_IsValid()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                let x: Int
                if c { x = 1 } else { x = 2 }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void DeferredLet_AssignedTwice_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let x: Int
                x = 1
                x = 2
            }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 4, 5);
        Assert.Equal("Cannot assign to 'x' because it is declared with 'let' and may already have been assigned", d.Message);
    }

    [Fact]
    public void DeferredLet_AssignedOnOnePathThenAgain_IsAnError()
    {
        AssertSingleError("""
            func F(c: Bool) {
                let x: Int
                if c { x = 1 }
                x = 2
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 4, 5);
    }

    [Fact]
    public void DeferredLet_AssignedInLoop_IsAnError()
    {
        AssertSingleError("""
            func F(c: Bool) {
                let x: Int
                while c { x = 1 }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 3, 15);
    }

    [Fact]
    public void DeferredLet_DeclaredInsideLoop_MayBeAssignedEachIteration()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                while c {
                    let x: Int
                    x = 1
                    Print(x)
                }
            }
            func Main() { }
            """);
    }

    [Theory]
    [InlineData("for i in 0..<1 {\n", "}\n")]
    [InlineData("while c {\n", "}\n")]
    [InlineData("do {\n", "} while c\n")]
    public async Task DeferredLet_AssignedInDeeplyNestedLoops_IsReportedWithoutANoticeableWait(string open, string close)
    {
        const int Depth = 30;
        var source = $"func F(c: Bool) {{\nlet x: Int\n{string.Concat(Enumerable.Repeat(open, Depth))}x = 1\n{string.Concat(Enumerable.Repeat(close, Depth))}}}\nfunc Main() {{ }}";

        // The limit is far above what this takes, and far below the hours that a time doubling with each loop would.
        await Task.Run(() => AssertSingleError(source, DiagnosticDescriptors.Binder.LetAlreadyAssigned, Depth + 3, 1))
            .WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void DeferredLet_AssignedInAnInnerLoopThatThenBreaks_IsAnError()
    {
        // Only the next iteration of the outer loop reaches the inner one with x assigned.
        AssertSingleError("""
            func F(a: Bool, b: Bool) {
                let x: Int
                while a {
                    while b {
                        x = 1
                        break
                    }
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 5, 13);
    }

    [Fact]
    public void DeferredLet_AssignedBeforeAnInnerLoopThatContinuesTheOuterOne_IsAnError()
    {
        // Only `continue@outer` leaves the inner loop, after an iteration of it has assigned x.
        var (_, diagnostics, text) = Analyze("""
            func F(a: Bool, b: Bool) {
                let x: Int
                outer@ while a {
                    if b {
                        x = 1
                        break
                    }
                    while true {
                        if b { continue@outer }
                        x = 2
                    }
                }
            }
            func Main() { }
            """);

        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.LetAlreadyAssigned.Id, diagnostic.Descriptor.Id));
        Assert.Equal([5, 10], diagnostics.Select(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start).Line));
    }

    [Fact]
    public void LetWithInitializer_StillCannotBeAssigned()
    {
        AssertSingleError("""
            func Main() {
                let x = 1
                x = 2
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLet, 3, 5);
    }

    [Fact]
    public void DeferredLet_CompoundAssignment_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                x += 1
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLet, 3, 5);
    }

    // ---- Lowered constructs ----

    [Fact]
    public void NonExhaustiveWhenOnASubjectAsTheOnlyExit_ReportsMissingReturn()
    {
        AssertSingleError("""
            func F(x: Int): Int {
                when x {
                    1 -> return 1
                    2 -> return 2
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void ForWhoseBodyReturns_CanStillComplete()
    {
        AssertSingleError("""
            func F(n: Int): Int {
                for i in 1...n { return i }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void RangeTestOperands_AreReadInOrder()
    {
        AssertSingleError("""
            func Main() {
                var x: Int
                when 3 {
                    in 1...x -> Print(1)
                }
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 16);
    }

    [Fact]
    public void ArgumentsStoredBeforeACall_AreNotReportedAsUnreachable()
    {
        // The lowerer stores c and b in locals before the call, so b follows the return.
        AssertNoDiagnostics("""
            func G(a: Int, b: Int, c: Int) { }
            func One(): Int = 1
            func Main() {
                G(c: return, b: One(), a: One())
            }
            """);
    }

    [Fact]
    public void ReturnAddedAtTheEndOfAUnitFunction_IsNotReportedAsUnreachable()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                if c { return } else { return }
            }
            func Main() {
                while true { }
            }
            """);
    }

    [Fact]
    public void UnreachableCodeAfterAForLoop_IsReportedAtTheSource()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                return
                for i in 1...3 { Print(i) }
            }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void WhenConditionThatNeverCompletesFirst_MakesTheCodeAfterUnreachable()
    {
        var (_, diagnostics, text) = Analyze("""
            func F(x: Bool) {
                when {
                    (return), x -> Print("matched")
                }
                Print("after")
            }
            func Main() { }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((5, 5), text.GetLineAndColumn(d.Span.Start));
    }

    [Theory]
    [InlineData("\"$x\"")]
    [InlineData("\"${x > 0}\"")]
    [InlineData("\"\" + \"q\"")]
    [InlineData("\"\" + x")]
    [InlineData("\"a$x\"")]
    [InlineData("\"\" + t")]
    [InlineData("\"$t\"")]
    [InlineData("\"\" + t + \"\"")]
    [InlineData("\"\" + \"\"")]
    [InlineData("\"${\"\"}\"")]
    public void TextAfterReturn_IsReportedAtItsStart(string text)
    {
        var (_, diagnostics, source) = Analyze($$"""
            func F(x: Int, t: String): String {
                let s = if x > 0 {
                    return "early"
                    {{text}}
                } else {
                    "b"
                }
                return s
            }
            func Main() { }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((4, 9), source.GetLineAndColumn(d.Span.Start));
    }

    [Theory]
    [InlineData("let x: Int", "Print(\"a$x\")", 13)]
    [InlineData("let x: Int", "let s = \"a\" + x", 19)]
    [InlineData("let x: Int", "let s = \"a\" + 1 + x", 23)]
    [InlineData("let b: Bool", "Print(b)", 11)]
    [InlineData("let b: Bool", "let s = \"a$b\"", 15)]
    public void UseOfUnassignedLetInTheTextOfAValue_IsAnError(string declaration, string use, int column)
    {
        var d = AssertSingleError($$"""
            func Main() {
                {{declaration}}
                {{use}}
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, column);
        Assert.Equal($"Variable '{declaration[4]}' must be assigned before it is used", d.Message);
    }

    [Fact]
    public void UseOfUnassignedLetInACompoundStringAssignment_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                var s = ""
                s += x
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 10);
    }

    // ---- Programs with binding errors ----

    [Fact]
    public void EmptyWhenOnASubjectThatNeverCompletes_ReportsOnlyTheSubject()
    {
        // The lowered when is the subject's declaration alone, so no code the source
        // wrote follows it. Such a subject is always an error.
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                when (return) { }
            }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.ExpressionHasNoValue, d.Descriptor);
        Assert.Equal((2, 11), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void ForOverAnInvalidRange_IsStillAnalyzed()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                var x: Int
                for i in "a"..."b" { Print(x) }
            }
            """);
        Assert.Collection(diagnostics,
            d => Assert.Equal(DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, d.Descriptor),
            d =>
            {
                Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable, d.Descriptor);
                Assert.Equal((3, 32), text.GetLineAndColumn(d.Span.Start));
            });
    }

    [Fact]
    public void WhenEntryWithAnInvalidCondition_IsStillAnalyzed()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                var x: Int
                when 1 {
                    "a", 2 -> Print(x)
                }
            }
            """);
        Assert.Collection(diagnostics,
            d => Assert.Equal(DiagnosticDescriptors.Binder.UndefinedBinaryOperator, d.Descriptor),
            d =>
            {
                Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable, d.Descriptor);
                Assert.Equal((4, 25), text.GetLineAndColumn(d.Span.Start));
            });
    }

    // ---- Flow analysis: an abandoned statement ends its path with an unknown outcome ----

    [Fact]
    public void AbandonedReturn_DoesNotReportAMissingReturn()
    {
        AssertOnlySyntaxErrors("""
            func F(): Int {
                return 1 +
            }
            func Main() { }
            """);
    }

    [Fact]
    public void AbandonedAssignment_DoesNotReportAnUnassignedReadAfterIt()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                var x: Int
                x = )
                Print(x)
            }
            """);
    }

    [Fact]
    public void CodeAfterAnAbandonedStatement_IsNotReportedUnreachable()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                Print(1 +)
                Print(2)
            }
            """);
    }

    [Fact]
    public void CodeAfterBranchesThatEndAbandonedOrJump_IsNotReportedUnreachable()
    {
        AssertOnlySyntaxErrors("""
            func F(c: Bool) {
                if c { Print(1 +) } else { return }
                Print(2)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void UnassignedReadBeforeAnAbandonedStatement_IsReported()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            func Main() {
                var x: Int
                Print(x)
                x = )
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.UnassignedVariable, diagnostic.Descriptor);
    }

    [Fact]
    public void UnassignedReadOnAPathWithoutTheAbandonedStatement_IsReported()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            func F(c: Bool) {
                var x: Int
                if c { x = ) }
                Print(x)
            }
            func Main() { }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.UnassignedVariable, diagnostic.Descriptor);
    }

    [Theory]
    [InlineData("while true {\n    let x = )\n    break\n}")]
    [InlineData("while true {\n    let x = )\n}")]
    [InlineData("do {\n    Print(1 +)\n} while true")]
    public void CodeAfterALoopAnAbandonedStatementMayHaveLeft_IsNotReportedUnreachable(string loop)
    {
        AssertOnlySyntaxErrors($$"""
            func Main() {
            {{loop}}
                Print(1)
            }
            """);
    }

    [Fact]
    public void AbandonedStatementGivingABranchValue_DoesNotReportAnUnassignedReadAfterIt()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                var x: Int
                let c = true
                let y = if c {
                    Print(1)
                    x = )
                } else {
                    x = 1
                    2
                }
                Print(x)
            }
            """);
    }

    [Fact]
    public void ConditionalWithIncompatibleBranches_KeepsWhatItsBranchesAssign()
    {
        // The conditional is typed Error but keeps its branches, so x is assigned on both.
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                let y = if c {
                    x = 1
                    1
                } else {
                    x = 2
                    "a"
                }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 3, 13);
    }

    [Fact]
    public void WhenWithIncompatibleBranches_KeepsWhatItsBranchesAssign()
    {
        // The 'when' is typed Error but keeps its branches, so x is assigned on both.
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                let y = when c {
                    true -> {
                        x = 1
                        1
                    }
                    false -> {
                        x = 2
                        "a"
                    }
                }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 3, 13);
    }

    [Fact]
    public void VariableTheBodyDoesNotDeclare_IsNotTrackedForAssignment()
    {
        // An abandoned top-level 'let' declares its name at the top level, outside any body.
        AssertOnlySyntaxErrors("""
            let x = )
            func Main() {
                Print(x)
            }
            """);
    }
}
