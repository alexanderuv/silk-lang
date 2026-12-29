namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Conditionals and loops lower to IL branches.
/// </summary>
public sealed class EmitterControlFlowTests
{
    private const string Print = "call Console::WriteLine";

    [Fact]
    public void IfWithoutElse_BranchesOverTheThenBlock()
    {
        var il = Body("c: Bool", "if c { Print(1) }");

        ILReader.AssertInOrder(il, "ldarg.0", "brfalse label", Print);
        Assert.Single(il, ILReader.IsBranch);
    }

    [Fact]
    public void IfElse_JumpsOverTheElseBlockAfterTheThenBlock()
    {
        ILReader.AssertInOrder(
            Body("c: Bool", "if c { Print(1) } else { Print(2) }"),
            "ldarg.0", "brfalse label", Print, "br label", Print);
    }

    [Fact]
    public void While_TestsTheConditionBeforeEachIteration()
    {
        ILReader.AssertInOrder(Body("c: Bool", "while c { Print(1) }"), "ldarg.0", "brfalse label", Print, "br label");
    }

    [Fact]
    public void DoWhile_RunsTheBodyBeforeTheFirstTest()
    {
        var il = Body("c: Bool", "do { Print(1) } while c");

        ILReader.AssertInOrder(il, Print, "ldarg.0", "brtrue label");
        Assert.Single(il, ILReader.IsBranch);
    }

    [Fact]
    public void LocalsInSiblingBlocks_GetTheirOwnSlots()
    {
        var il = ILReader.MainBody("""
            if true { let a = 1 } else { let b = "s" }
            """);

        Assert.Equal(2, il.Where(instruction => instruction.StartsWith("stloc", StringComparison.Ordinal)).Distinct().Count());
    }

    [Fact]
    public void IfExpression_LeavesEitherBranchValueOnTheStack()
    {
        var il = ILReader.Instructions("func F(c: Bool): Int = if c { 1 } else { 2 }\nfunc Main() { }", "F");

        ILReader.AssertInOrder(il, "brfalse label", "ldc.i4.1", "br label", "ldc.i4.2", "ret");
        Assert.DoesNotContain(il, IsStore);
    }

    [Fact]
    public void Ternary_BranchesSoOnlyTheSelectedValueIsComputed()
    {
        var il = ILReader.Instructions("func F(c: Bool): Int = c ? 1 : 2\nfunc Main() { }", "F");

        ILReader.AssertInOrder(il, "brfalse label", "ldc.i4.1", "br label", "ldc.i4.2", "ret");
        Assert.DoesNotContain(il, IsStore);
    }

    [Fact]
    public void Ternary_InStatementPosition_LeavesNothingOnTheStack()
    {
        var il = Body("c: Bool", "c ? Print(1) : Print(2)");

        ILReader.AssertInOrder(il, "brfalse label", Print, "br label", Print);
        Assert.DoesNotContain("pop", il);
    }

    [Fact]
    public void IfExpression_ThenBranchThatReturns_HasNoJumpOverTheElseBranch()
    {
        var il = ILReader.Instructions("""
            func F(c: Bool): Int {
                return 100 + if c { return -1 } else { 1 }
            }
            func Main() { }
            """, "F");

        ILReader.AssertContainsRun(il, "pop", "ldc.i4.m1", "ret");
        Assert.DoesNotContain("br label", il);
    }

    [Fact]
    public void ReturnNestedInAnArgument_PopsTheValuesBelowIt()
    {
        var il = ILReader.Instructions("""
            func Sum(a: Int, b: Int): Int = a + b
            func F(): Int {
                return Sum(1, return 2)
            }
            func Main() { }
            """, "F");

        ILReader.AssertContainsRun(il, "ldc.i4.1", "pop", "ldc.i4.2", "ret");
    }

    /// <summary>
    /// A body whose end can't be reached has no code that never runs (runtime semantics 10.1).
    /// </summary>
    [Theory]
    [InlineData("func F(): Int { do { return 1 } while true }", "ldc.i4.1", "ret")]
    [InlineData("func F(c: Bool): Int { if c { return 1 } else { return 2 } }", "ldarg.0", "brfalse label", "ldc.i4.1", "ret", "ldc.i4.2", "ret")]
    [InlineData("func F() { while true { } }", "br label")]
    [InlineData("func F(c: Bool): Int { while true { if c { return 1 } } }", "ldarg.0", "brfalse label", "ldc.i4.1", "ret", "br label")]
    [InlineData("func F() { if true { return }; Print(1) }", "ret")]
    public void BodyWhoseEndIsNotReached_HasNoCodeThatNeverRuns(string function, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions($"{function}\nfunc Main() {{ }}", "F"));

    [Fact]
    public void InclusiveFor_TestsTheEndBeforeStepping()
    {
        // The last element is printed, then compared with the end before the variable steps.
        ILReader.AssertInOrder(
            ILReader.MainBody("for i in 1...3 { Print(i) }"),
            "bgt label", Print, "beq label", "add", "br label");
    }

    [Fact]
    public void ExclusiveFor_StepsBeforeTestingTheEnd()
    {
        ILReader.AssertInOrder(
            ILReader.MainBody("for i in 1..<3 { Print(i) }"),
            "bge label", Print, "add", "blt label");
    }

    [Fact]
    public void UnsignedFor_UsesUnsignedComparisons()
    {
        var il = ILReader.MainBody("let lo: UInt32 = 1\nlet hi: UInt32 = 3\nfor i in lo..<hi { }");
        Assert.Contains("bge.un label", il);
        Assert.Contains("blt.un label", il);
        Assert.DoesNotContain("blt label", il);
    }

    [Fact]
    public void NarrowFor_WrapsTheStepToTheVariablesType()
    {
        var il = ILReader.MainBody("let lo: Int8 = 1\nlet hi: Int8 = 3\nfor i in lo...hi { }");
        Assert.Contains("conv.i1", il);
    }

    [Fact]
    public void BreakAndContinue_BranchWithoutPoppingAtStatementLevel()
    {
        var il = ILReader.MainBody("""
            while true {
            if false { continue }
            break
            }
            """);
        Assert.DoesNotContain("pop", il);
        Assert.Contains("br label", il);
    }

    [Fact]
    public void BreakInsideAnOperand_PopsOnlyWhatTheLoopBodyPushed()
    {
        // total + (if c { 1 } else { break }): the left operand is popped before leaving.
        var il = ILReader.MainBody("var total = 0\nlet c = false\nwhile true { total = total + (if c { 1 } else { break }) }");

        ILReader.AssertContainsRun(il, "pop", "br label");
        Assert.Single(il, "pop");
    }

    [Theory]
    // `in` leaves the entry below the range and past its end; `!in` enters it below
    // the range and leaves it when not past the end.
    [InlineData("in 1...5", "bgt label")]
    [InlineData("in 1..<5", "bge label")]
    [InlineData("!in 1...5", "ble label")]
    public void RangeTest_ComparesWithBothBoundsOnce(string condition, string endTest)
    {
        var il = ILReader.Instructions($"func F(n: Int) = when n {{ {condition} -> true; else -> false }}\nfunc Main() {{ }}", "F");

        ILReader.AssertInOrder(il, "blt label", endTest, "ldc.i4.1", "br label", "ldc.i4.0");
        Assert.Single(il, "blt label");
        Assert.Single(il, endTest);
    }

    // ---- Conditions branch on what they test ----

    [Theory]
    [InlineData("a < b", "bge label")]
    [InlineData("a <= b", "bgt label")]
    [InlineData("a > b", "ble label")]
    [InlineData("a >= b", "blt label")]
    [InlineData("a == b", "bne.un label")]
    [InlineData("a != b", "beq label")]
    [InlineData("!(a < b)", "blt label")]
    public void IntegerComparisonCondition_BranchesOnTheComparison(string condition, string branch)
    {
        // The branch skips the then block when the condition is false.
        var il = Body("a: Int, b: Int", $"if {condition} {{ Print(1) }}");

        ILReader.AssertContainsRun(il, "ldarg.0", "ldarg.1", branch);
        Assert.DoesNotContain(il, instruction => instruction is "clt" or "cgt" or "ceq");
    }

    [Fact]
    public void UnsignedComparisonCondition_BranchesUnsigned()
    {
        Assert.Contains("bge.un label", Body("a: UInt32, b: UInt32", "if a < b { Print(1) }"));
    }

    [Fact]
    public void FloatingPointComparisonCondition_TestsTheComparisonsValue()
    {
        // `!(x < y)` is not `x >= y` when either is NaN, so the comparison is not flipped.
        ILReader.AssertContainsRun(Body("a: Double, b: Double", "if a < b { Print(1) }"), "ldarg.0", "ldarg.1", "clt", "brfalse label");
    }

    [Fact]
    public void AndCondition_LeavesAsSoonAsAnOperandIsFalse()
    {
        ILReader.AssertInOrder(Body("c: Bool, d: Bool", "if c && d { Print(1) }"), "ldarg.0", "brfalse label", "ldarg.1", "brfalse label", Print);
    }

    [Fact]
    public void OrCondition_EntersAsSoonAsAnOperandIsTrue()
    {
        ILReader.AssertInOrder(Body("c: Bool, d: Bool", "if c || d { Print(1) }"), "ldarg.0", "brtrue label", "ldarg.1", "brfalse label", Print);
    }

    [Fact]
    public void ConstantCondition_BranchesWithoutATest()
    {
        var il = ILReader.MainBody("if false { Print(1) }");

        Assert.Equal(["br label"], il.Where(ILReader.IsBranch));
    }

    /// <summary>
    /// The instructions of a unit function <c>F</c> with parameters <paramref name="parameters"/>
    /// whose body is <paramref name="body"/>.
    /// </summary>
    private static IReadOnlyList<string> Body(string parameters, string body)
        => ILReader.Instructions($$"""
            func F({{parameters}}) {
                {{body}}
            }
            func Main() { }
            """, "F");

    private static bool IsStore(string instruction) => instruction.StartsWith("stloc", StringComparison.Ordinal);
}
