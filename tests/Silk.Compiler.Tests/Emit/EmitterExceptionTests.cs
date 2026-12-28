using System.Reflection.Metadata;
using Silk.Testing;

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

    [Fact]
    public void Catch_StartsWithTheExceptionOnTheStack()
    {
        // The two blocks push nothing themselves.
        Assert.Equal(1, ILReader.MaxStack("func Main() { try { } catch { } }"));
        ILReader.AssertContainsRun(ILReader.MainBody("try { } catch e: Exception { }"), "leave label", "stloc.0", "leave label");
        ILReader.AssertContainsRun(ILReader.MainBody("try { } catch { }"), "leave label", "pop", "leave label");
    }

    /// <summary>
    /// Each block converts its value to the type of the <c>try</c> and stores it in the one local that is read after the regions
    /// (runtime semantics 10.1).
    /// </summary>
    [Fact]
    public void Value_IsStoredInOneLocalByEachBlock()
    {
        var il = ILReader.Instructions("""
            func F(n: Int): Long = try {
                n
            } catch e: FormatException {
                2L
            } catch {
                return 3
            } finally {
                4
            }
            func Main() { }
            """, "F");

        ILReader.AssertContainsRun(il, "ldarg.0", "conv.i8", "stloc.0", "leave label");
        ILReader.AssertContainsRun(il, "stloc.1", "ldc.i8 2", "stloc.0", "leave label");
        ILReader.AssertContainsRun(il, "ldc.i4.4", "pop", "endfinally", "ldloc.0");
    }

    /// <summary>
    /// What a call evaluates before an argument with a <c>try</c> is stored in locals first, and only that (runtime semantics 10.14).
    /// </summary>
    [Fact]
    public void ArgumentsBeforeATry_AreStoredInLocals()
    {
        var il = ILReader.Instructions("""
            func F(a: Int, b: Int, c: Int): Int = a + b + c
            func G(a: Int, b: Int): Int = F(a, try {
                1
            } catch {
                2
            }, b)
            func Main() { }
            """, "G");

        ILReader.AssertContainsRun(il, "ldarg.0", "stloc.0", "ldc.i4.1");
        Assert.Equal(["ldarg.1", "call F", "ret"], il.TakeLast(3));
    }

    /// <summary>
    /// The first <c>try</c> with something on the stack that is not stored yet is reported, whatever kind of expression it is part of.
    /// </summary>
    [Theory]
    [InlineData("Print(1 + try { 2 } catch { 3 })", "2:11")]
    [InlineData("Print(\"${c} ${try { 2 } catch { 3 }}\")", "2:15")]
    [InlineData("var n = 1; n += try { 2 } catch { 3 }", "2:17")]
    [InlineData("Print(1 + if c { try { Print(1) } catch { }; 2 } else { 3 })", "2:18")]
    [InlineData("Print(1 + if c { while c { try { break } finally { } }; 2 } else { 3 })", "2:28")]
    [InlineData("Print(try { 1 + try { 2 } catch { 3 } } catch { 4 })", "2:17")]
    public void TryWithAnOperandOnTheStack_IsNotSupportedYet(string statements, string position)
        => ProgramRunner.AssertDiagnostics($"func F(c: Bool) {{\n{statements}\n}}\nfunc Main() {{ }}", $"SILK2015 {position}: A 'try' in this position is not yet supported by the compiler");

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
    [InlineData("throw throw FormatException()")]
    [InlineData("while c ? true : throw FormatException() { }")]
    [InlineData("try { let x = 1 + Add(2, c ? 3 : throw FormatException()) } finally { let y = 1 + (c ? 1 : throw FormatException()) }")]
    [InlineData("while c { try { let x = 1 + (c ? 2 : throw FormatException()) } catch { continue } finally { Print(1) } }")]
    [InlineData("try { let x: Int = throw FormatException() } catch { let x = 1 + (c ? 1 : throw TimeoutException()) }")]
    [InlineData("let x = try { c ? 1 : throw FormatException() } catch { return } finally { Print(1) }")]
    [InlineData("let x: Int = try { throw FormatException() } catch { throw TimeoutException() }")]
    [InlineData("let x: IComparable = try { 1 } catch { \"a\" }")]
    [InlineData("let x: Exception = try { FormatException() } catch e: TimeoutException { e } catch { TimeoutException() }")]
    [InlineData("let x: Int? = try { 1 } catch { null }")]
    [InlineData("let x: Int = try { while true { }; 1 } catch { 1 }")]
    [InlineData("let x = try { 1 } finally { while true { } }")]
    [InlineData("while true { let x = try { if c { break } else { continue } } catch { 1 } finally { Print(1) } }")]
    [InlineData("while try { c } catch { return } { try { } catch { } }")]
    [InlineData("Print(try { null } catch { null })")]
    [InlineData("return; let x = 1 + try { 1 } catch { 2 }")]
    [InlineData("let x = 1 + Add(throw FormatException(), try { 1 } catch { 2 })")]
    [InlineData("Add(try { 1 } catch { 2 }, try { Add(3, try { 4 } catch { 5 }) } catch { 6 })")]
    [InlineData("let x = c && try { c } catch { false } || try { c } catch { true }")]
    [InlineData("let x = if c { try { Print(1) } catch { }; 1 } else { try { 2 } catch { 3 } }")]
    public void Program_Verifies(string statements) => ILReader.CompileToBytes($"func F(c: Bool) {{ {statements} }}\nfunc Add(a: Int, b: Int): Int = a + b\nfunc Main() {{ }}");
}
