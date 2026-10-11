namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Conditionals and loops lower to IL branches.
/// </summary>
public class EmitterControlFlowTests
{
    [Fact]
    public void IfWithoutElse_BranchesOverTheThenBlock()
    {
        Assert.Equal(
            new[] { "ldloc.0", "brfalse label", "ldc.i4.1", "print" },
            Strip(ILReader.MainBody("let c = true\nif c { Print(1) }").Skip(2)));
    }

    [Fact]
    public void IfElse_JumpsOverTheElseBlockAfterTheThenBlock()
    {
        Assert.Equal(
            new[] { "ldloc.0", "brfalse label", "ldc.i4.1", "print", "br label", "ldc.i4.2", "print" },
            Strip(ILReader.MainBody("let c = true\nif c { Print(1) } else { Print(2) }").Skip(2)));
    }

    [Fact]
    public void While_TestsTheConditionBeforeEachIteration()
    {
        Assert.Equal(
            new[] { "ldloc.0", "brfalse label", "ldc.i4.1", "print", "br label" },
            Strip(ILReader.MainBody("let c = false\nwhile c { Print(1) }").Skip(2)));
    }

    [Fact]
    public void DoWhile_RunsTheBodyBeforeTheFirstTest()
    {
        Assert.Equal(
            new[] { "ldc.i4.1", "print", "ldloc.0", "brtrue label" },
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
            new[] { "ldloc.0", "brfalse label", "ldc.i4.1", "br label", "ldc.i4.2", "stloc.1" },
            ILReader.MainBody("let c = true\nlet v = if c { 1 } else { 2 }").Skip(2));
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
            new[] { "ldc.i4.s 100", "ldarg.0", "brfalse label", "pop", "ldc.i4.m1", "ret", "ldc.i4.1", "add", "ret" },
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
        Assert.Equal(new[] { "ldc.i4.1", "pop", "ldc.i4.2", "ret", "call Sum", "ret" }, il);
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
        Assert.Equal(new[] { "ldc.i4.1", "ret", "ldc.i4.1", "brtrue label", "ldnull", "throw" }, il);
    }

    /// <summary>
    /// Collapses the instructions of <c>Print(Int)</c> (to-string conversion and
    /// <c>Console.WriteLine</c>) into a single <c>print</c>.
    /// </summary>
    private static List<string> Strip(IEnumerable<string> instructions)
    {
        var result = new List<string>();
        foreach (var instruction in instructions)
        {
            if (instruction == "call CultureInfo::get_InvariantCulture" || instruction == "call Convert::ToString")
                continue;
            result.Add(instruction == "call Console::WriteLine" ? "print" : instruction);
        }

        return result;
    }
}
