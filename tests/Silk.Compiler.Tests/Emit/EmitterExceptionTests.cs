using System.Reflection.Metadata;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The exception regions of <c>try</c> and the ways out of them (runtime semantics 10.1).
/// </summary>
public sealed class EmitterExceptionTests
{
    [Fact]
    public void Regions_AreTypedCatchesWithTheInnerOnesFirst()
    {
        var regions = ILReader.ExceptionRegions("""
            func Main() {
                try {
                    try {
                        Print(1)
                    } catch a: FormatException {
                        Print(2)
                    } catch b: ArgumentException {
                        Print(3)
                    }
                } catch {
                    Print(4)
                }
            }
            """);

        Assert.All(regions, static region => Assert.Equal(ExceptionRegionKind.Catch, region.Kind));
        Assert.Equal(["FormatException", "ArgumentException", "Exception"], regions.Select(static region => region.CaughtType));
        Assert.Equal(regions[0].Try, regions[1].Try);
        Assert.Equal(regions[0].Try.End, regions[0].Handler.Start);
        Assert.Equal(regions[0].Handler.End, regions[1].Handler.Start);
        Assert.True(regions[2].Try.Start.Value <= regions[0].Try.Start.Value && regions[1].Handler.End.Value < regions[2].Try.End.Value);
    }

    [Fact]
    public void FinallyRegion_IsAroundThoseOfTheCatches()
    {
        var regions = ILReader.ExceptionRegions("""
            func Main() {
                try {
                    Print(1)
                } catch a: FormatException {
                    Print(2)
                } catch {
                    Print(3)
                } finally {
                    try {
                        Print(4)
                    } finally {
                        Print(5)
                    }
                }
            }
            """);

        Assert.Equal(
            [(ExceptionRegionKind.Catch, "FormatException"), (ExceptionRegionKind.Catch, "Exception"), (ExceptionRegionKind.Finally, ""), (ExceptionRegionKind.Finally, "")],
            regions.Select(static region => (region.Kind, region.CaughtType)));
        var (first, last, inner, outer) = (regions[0], regions[1], regions[2], regions[3]);
        Assert.Equal(first.Try.Start, outer.Try.Start);
        Assert.Equal(last.Handler.End, outer.Try.End);
        Assert.Equal(outer.Try.End, outer.Handler.Start);
        Assert.True(outer.Handler.Start.Value <= inner.Try.Start.Value && inner.Handler.End.Value < outer.Handler.End.Value);
    }

    /// <summary>
    /// A <c>continue</c> has to land outside the region, or the block does not run.
    /// </summary>
    [Fact]
    public void Continue_HasAnInstructionBeforeTheRegionToLandOn()
        => ILReader.AssertContainsRun(ILReader.MainBody("while true { try { continue } finally { } }"), "nop", "leave label", "leave label", "endfinally");

    [Fact]
    public void Finally_EndsInEndfinallyAlsoWhereItsEndIsNotReached()
    {
        ILReader.AssertContainsRun(ILReader.MainBody("try { } finally { }"), "leave label", "endfinally");
        ILReader.AssertContainsRun(ILReader.MainBody("try { } finally { throw FormatException() }"), "throw", "endfinally");
        Assert.Single(ILReader.MainBody("try { } finally { while true { break } }"), "leave label");
    }

    [Fact]
    public void Return_StoresItsValueAndLeavesBeforeItReturns()
    {
        var il = ILReader.Instructions("""
            func F(): Int {
                try {
                    return 1
                } catch {
                    return 2
                }
            }
            func Main() { }
            """, "F");

        ILReader.AssertContainsRun(il, "ldc.i4.1", "stloc.0", "leave label");
        ILReader.AssertContainsRun(il, "pop", "ldc.i4.2", "stloc.0", "leave label");
        Assert.Equal(["ldloc.0", "ret"], il.TakeLast(2));
        Assert.Single(il, "ret");
    }

    [Fact]
    public void Jump_LeavesOnlyIfItsLoopIsOutsideTheBlock()
    {
        Assert.Equal(3, Leaves("while true { try { break } catch { } }"));
        Assert.Equal(3, Leaves("while true { try { } catch { continue } }"));
        Assert.Equal(2, Leaves("try { while true { break } } catch { }"));
        Assert.Equal(2, Leaves("try { } catch { for i in 1...3 { continue } }"));

        static int Leaves(string statements) => ILReader.MainBody(statements).Count(static instruction => instruction == "leave label");
    }

    [Fact]
    public void Throw_IsOneInstruction()
        => ILReader.AssertContainsRun(ILReader.MainBody("throw FormatException()"), "newobj FormatException::.ctor", "throw");

    /// <summary>
    /// <c>rethrow</c> means the innermost handler, so it is right only where that is the one of the variable (rule 6.23.1). A <c>try</c>
    /// block is no handler.
    /// </summary>
    [Theory]
    [InlineData("throw e")]
    [InlineData("throw (e)")]
    [InlineData("if e is FormatException { throw e }")]
    [InlineData("while true { throw e }")]
    [InlineData("let n = 1 == 2 ? 1 : throw e")]
    [InlineData("try { let n = 1 == 2 ? 1 : throw e } catch { }")]
    [InlineData("try { throw e } catch { }")]
    [InlineData("try { throw e } finally { }")]
    [InlineData("try { } catch f: Exception { throw f }")]
    [InlineData("try { } catch f: Exception { }; throw e")]
    [InlineData("try { } finally { }; throw e")]
    [InlineData("try { } finally { try { } catch f: Exception { throw f } }")]
    public void ThrowOfTheInnermostCatchVariable_IsRethrow(string statements)
    {
        var il = ILReader.MainBody($"try {{ }} catch e: Exception {{ {statements} }}");

        Assert.Single(il, "rethrow");
        Assert.DoesNotContain("throw", il);
        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("call", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("try { } catch { throw e }")]
    [InlineData("try { } catch f: Exception { throw e }")]
    [InlineData("try { } catch f: Exception { try { throw e } catch { } }")]
    [InlineData("try { } finally { throw e }")]
    [InlineData("try { } catch { let n = 1 == 2 ? 1 : throw e }")]
    [InlineData("try { } finally { let n = 1 == 2 ? 1 : throw e }")]
    [InlineData("try { } finally { try { throw e } catch { } }")]
    [InlineData("try { } finally { try { } catch { }; throw e }")]
    public void ThrowOfAnOuterCatchVariable_KeepsTheStackTraceWithACall(string statements)
    {
        var il = ILReader.MainBody($"try {{ }} catch e: Exception {{ {statements} }}");

        ILReader.AssertContainsRun(il, "ldloc.0", "call ExceptionDispatchInfo::Throw", "ldnull", "throw");
        Assert.DoesNotContain("rethrow", il);
    }

    [Fact]
    public void ThrowOfAnotherLocal_IsAPlainThrow()
        => ILReader.AssertContainsRun(ILReader.MainBody("try { } catch e: Exception { let e = Exception(); throw e }"), "ldloc.1", "throw");

    [Fact]
    public void MaxStack_CoversEveryBlockOfATry()
    {
        // 'leave' and 'rethrow' leave nothing for the code after them, so the depths of the blocks do not add up.
        Assert.Equal(3, ILReader.MaxStack("""
            func Add(a: Int, b: Int, c: Int): Int = a + b + c
            func Main() {
                try {
                    Print(Add(1, 2, 3))
                } catch e: FormatException {
                    Print(Add(1, 2, 3))
                    throw e
                } catch {
                    Print(4)
                } finally {
                    Print(Add(1, 2, 3))
                }
            }
            """));
        Assert.Equal(1, ILReader.MaxStack("func Main() { try { } catch e: Exception { throw e } finally { } }"));
    }

    /// <summary>
    /// <c>throw</c> needs no stack without other values, so the operands before it stay there.
    /// </summary>
    [Fact]
    public void Throw_LeavesTheOperandsBeforeItOnTheStack()
    {
        var il = ILReader.Instructions("""
            func F(n: Int?): Int = 100 + (n ?? throw FormatException())
            func Main() { }
            """, "F");

        ILReader.AssertContainsRun(il, "newobj FormatException::.ctor", "throw");
        Assert.DoesNotContain("pop", il);
    }

    /// <summary>
    /// Nor does <c>rethrow</c>, or the method that throws the exception of an outer <c>catch</c>.
    /// </summary>
    [Theory]
    [InlineData("return 100 + (n ?? throw e)", "rethrow")]
    [InlineData("try { return 1 } finally { Print(100 + (n ?? throw e)) }", "call ExceptionDispatchInfo::Throw", "ldnull", "throw")]
    public void ThrowOfACatchVariable_LeavesTheOperandsBeforeItOnTheStack(string statements, params string[] expected)
    {
        var il = ILReader.Instructions($"func F(n: Int?): Int {{ try {{ return 1 }} catch e: Exception {{ {statements} }} }}\nfunc Main() {{ }}", "F");

        ILReader.AssertContainsRun(il, expected);
        Assert.DoesNotContain("pop", il);
    }

    [Fact]
    public void Catch_StartsWithTheExceptionOnTheStack()
    {
        // The two blocks push nothing themselves.
        Assert.Equal(1, ILReader.MaxStack("func Main() { try { } catch { } }"));
        ILReader.AssertContainsRun(ILReader.MainBody("try { } catch e: Exception { }"), "leave label", "stloc.0", "leave label");
        ILReader.AssertContainsRun(ILReader.MainBody("try { } catch { }"), "leave label", "pop", "leave label");
    }

    /// <summary>
    /// Every program here passes ILVerify: no path falls out of a block, and every label is at an instruction inside its block.
    /// </summary>
    [Theory]
    [InlineData("try { while true { } } catch { while true { } }")]
    [InlineData("try { if c { return } } catch { if c { return } }")]
    [InlineData("return; try { return } catch { throw FormatException() }")]
    [InlineData("while true { try { if c { break } else { continue } } catch { throw FormatException() } }")]
    [InlineData("try { throw c ? FormatException() : TimeoutException() } catch { }")]
    [InlineData("try { while true { } } finally { while true { } }")]
    [InlineData("return; try { return } catch { } finally { Print(1) }")]
    [InlineData("while true { try { if c { break } else { continue } } finally { throw FormatException() } }")]
    [InlineData("try { return } catch { return } finally { if c { throw FormatException() } }")]
    [InlineData("while c { try { try { break } finally { } } catch { continue } finally { try { } catch { } } }")]
    [InlineData("when { c -> try { return } catch { }; else -> throw FormatException() }")]
    [InlineData("let x = c ? 1 : throw FormatException()")]
    [InlineData("let x = c ? throw FormatException() : 1")]
    [InlineData("let x: Int = throw FormatException()")]
    [InlineData("let x: IComparable = c ? 1 : throw FormatException()")]
    [InlineData("Add(1, throw FormatException())")]
    [InlineData("Add(throw FormatException(), 1)")]
    [InlineData("while c ? true : throw FormatException() { }")]
    [InlineData("try { let x = 1 + Add(2, c ? 3 : throw FormatException()) } finally { let y = 1 + (c ? 1 : throw FormatException()) }")]
    [InlineData("while c { try { let x = 1 + (c ? 2 : throw FormatException()) } catch { continue } finally { Print(1) } }")]
    [InlineData("try { let x: Int = throw FormatException() } catch { let x = 1 + (c ? 1 : throw TimeoutException()) }")]
    public void Program_Verifies(string statements) => ILReader.CompileToBytes($"func F(c: Bool) {{ {statements} }}\nfunc Add(a: Int, b: Int): Int = a + b\nfunc Main() {{ }}");
}
