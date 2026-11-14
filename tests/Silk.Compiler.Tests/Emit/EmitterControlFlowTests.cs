namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Conditionals and loops lower to IL branches.
/// </summary>
public sealed class EmitterControlFlowTests
{
    [Fact]
    public void IfWithoutElse_BranchesOverTheThenBlock()
    {
        Assert.Equal(
            ["ldloc.0", "brfalse label", "ldc.i4.1", "print"],
            Strip(ILReader.MainBody("let c = true\nif c { Print(1) }").Skip(2)));
    }

    [Fact]
    public void IfElse_JumpsOverTheElseBlockAfterTheThenBlock()
    {
        Assert.Equal(
            ["ldloc.0", "brfalse label", "ldc.i4.1", "print", "br label", "ldc.i4.2", "print"],
            Strip(ILReader.MainBody("let c = true\nif c { Print(1) } else { Print(2) }").Skip(2)));
    }

    [Fact]
    public void While_TestsTheConditionBeforeEachIteration()
    {
        Assert.Equal(
            ["ldloc.0", "brfalse label", "ldc.i4.1", "print", "br label"],
            Strip(ILReader.MainBody("let c = false\nwhile c { Print(1) }").Skip(2)));
    }

    [Fact]
    public void DoWhile_RunsTheBodyBeforeTheFirstTest()
    {
        Assert.Equal(
            ["ldc.i4.1", "print", "ldloc.0", "brtrue label"],
            Strip(ILReader.MainBody("let c = false\ndo { Print(1) } while c").Skip(2)));
    }

    [Fact]
    public void LocalsInSiblingBlocks_GetTheirOwnSlots()
    {
        var il = ILReader.MainBody("""
            if true { let a = 1 } else { let b = "s" }
            """);
        Assert.Contains("stloc.0", il);
        Assert.Contains("stloc.1", il);
    }

    [Fact]
    public void IfExpression_LeavesEitherBranchValueOnTheStack()
    {
        Assert.Equal(
            ["ldloc.0", "brfalse label", "ldc.i4.1", "br label", "ldc.i4.2", "stloc.1"],
            ILReader.MainBody("let c = true\nlet v = if c { 1 } else { 2 }").Skip(2));
    }

    [Fact]
    public void Ternary_BranchesSoOnlyTheSelectedValueIsComputed()
    {
        Assert.Equal(
            ["ldloc.0", "brfalse label", "ldc.i4.1", "br label", "ldc.i4.2", "stloc.1"],
            ILReader.MainBody("let c = true\nlet v = c ? 1 : 2").Skip(2));
    }

    [Fact]
    public void Ternary_InStatementPosition_LeavesNothingOnTheStack()
    {
        Assert.Equal(
            ["ldloc.0", "brfalse label", "ldc.i4.1", "print", "br label", "ldc.i4.2", "print"],
            Strip(ILReader.MainBody("let c = true\nc ? Print(1) : Print(2)").Skip(2)));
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
        Assert.Equal(
            ["ldc.i4.s 100", "ldarg.0", "brfalse label", "pop", "ldc.i4.m1", "ret", "ldc.i4.1", "add", "ret"],
            il);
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
        Assert.Equal(["ldc.i4.1", "pop", "ldc.i4.2", "ret", "call Sum", "ret"], il);
    }

    [Fact]
    public void NonUnitFunctionEndingInALoop_EndsWithAnInstructionThatNeverRuns()
    {
        var il = ILReader.Instructions("""
            func F(): Int {
                do { return 1 } while true
            }
            func Main() { }
            """, "F");
        Assert.Equal(["ldc.i4.1", "ret", "br label", "ldnull", "throw"], il);
    }

    [Fact]
    public void InclusiveFor_TestsTheEndBeforeStepping()
    {
        // Locals: 0 = i, 1 = the end. Body: Print(i).
        Assert.Equal(
        [
            "ldc.i4.1", "stloc.0", "ldc.i4.3", "stloc.1",
            "ldloc.0", "ldloc.1", "bgt label",
            "ldloc.0", "print",
            "ldloc.0", "ldloc.1", "beq label",
            "ldloc.0", "ldc.i4.1", "add", "stloc.0", "br label",
        ], Strip(ILReader.MainBody("for i in 1...3 { Print(i) }")));
    }

    [Fact]
    public void ExclusiveFor_StepsBeforeTestingTheEnd()
    {
        Assert.Equal(
        [
            "ldc.i4.1", "stloc.0", "ldc.i4.3", "stloc.1",
            "ldloc.0", "ldloc.1", "bge label",
            "ldloc.0", "print",
            "ldloc.0", "ldc.i4.1", "add", "stloc.0",
            "ldloc.0", "ldloc.1", "blt label",
        ], Strip(ILReader.MainBody("for i in 1..<3 { Print(i) }")));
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
        var pop = il.ToList().IndexOf("pop");
        Assert.True(pop > 0, "expected a pop before the break");
        Assert.Equal("br label", il[pop + 1]);
        Assert.Single(il, i => i == "pop");
    }

    [Theory]
    // `in` leaves the entry below the range and past its end; `!in` enters it below
    // the range and leaves it when not past the end.
    [InlineData("in 1...5", "bgt label")]
    [InlineData("in 1..<5", "bge label")]
    [InlineData("!in 1...5", "ble label")]
    public void RangeTest_ComparesWithBothBoundsOnce(string condition, string endTest)
    {
        // Locals: 0 = n, 1 = b, 2 = the subject, 3..5 = value, lower and upper.
        var il = ILReader.MainBody($"let n = 3\nlet b = when n {{ {condition} -> true; else -> false }}");
        var start = il.ToList().IndexOf("stloc.s 5") + 1;
        Assert.Equal(
        [
            "ldloc.3", "ldloc.s 4", "blt label",
            "ldloc.3", "ldloc.s 5", endTest,
            "ldc.i4.1", "br label", "ldc.i4.0",
        ], il.Skip(start).Take(9));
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
        // Locals: 0 = a, 1 = b. The branch skips the then block when the condition is false.
        Assert.Equal(
            ["ldloc.0", "ldloc.1", branch, "ldc.i4.1", "print"],
            Strip(ILReader.MainBody($"let a = 1\nlet b = 2\nif {condition} {{ Print(1) }}").Skip(4)));
    }

    [Fact]
    public void UnsignedComparisonCondition_BranchesUnsigned()
    {
        var il = ILReader.MainBody("let a: UInt32 = 1\nlet b: UInt32 = 2\nif a < b { Print(1) }");
        Assert.Contains("bge.un label", il);
    }

    [Fact]
    public void FloatingPointComparisonCondition_TestsTheComparisonsValue()
    {
        // `!(x < y)` is not `x >= y` when either is NaN, so the comparison is not flipped.
        var il = ILReader.MainBody("let a = 1.0\nlet b = 2.0\nif a < b { Print(1) }");
        Assert.Equal(["ldloc.0", "ldloc.1", "clt", "brfalse label"], il.Skip(4).Take(4));
    }

    [Fact]
    public void AndCondition_LeavesAsSoonAsAnOperandIsFalse()
    {
        Assert.Equal(
            ["ldloc.0", "brfalse label", "ldloc.1", "brfalse label", "ldc.i4.1", "print"],
            Strip(ILReader.MainBody("let c = true\nlet d = false\nif c && d { Print(1) }").Skip(4)));
    }

    [Fact]
    public void OrCondition_EntersAsSoonAsAnOperandIsTrue()
    {
        Assert.Equal(
            ["ldloc.0", "brtrue label", "ldloc.1", "brfalse label", "ldc.i4.1", "print"],
            Strip(ILReader.MainBody("let c = true\nlet d = false\nif c || d { Print(1) }").Skip(4)));
    }

    [Fact]
    public void ConstantCondition_BranchesWithoutATest()
    {
        Assert.Equal(
            ["br label", "ldc.i4.1", "print"],
            Strip(ILReader.MainBody("if false { Print(1) }")));
    }

    /// <summary>
    /// Collapses the instructions of <c>Print(Int)</c> (to-string conversion and
    /// <c>Console.WriteLine</c>) into a single <c>print</c>.
    /// </summary>
    private static List<string> Strip(IEnumerable<string> instructions)
    {
        List<string> result = [];
        foreach (var instruction in instructions)
        {
            if (instruction == "call CultureInfo::get_InvariantCulture" || instruction == "call Convert::ToString")
                continue;
            result.Add(instruction == "call Console::WriteLine" ? "print" : instruction);
        }

        return result;
    }
}
