using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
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
        => ILReader.AssertContainsRun(ILReader.MainBody("while true { try { continue } finally { GC.Collect() } }"), "nop", "leave label", "call GC::Collect", "endfinally");

    /// <summary>
    /// The end of each of these bodies counts as reached, so they keep the code that never runs (runtime semantics 10.1).
    /// </summary>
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
        Assert.Equal(2, Leaves("while true { try { } catch { continue } }"));
        Assert.Equal(2, Leaves("try { while true { break } } catch { }"));
        Assert.Equal(2, Leaves("try { } catch { for i in 1...3 { continue } }"));

        static int Leaves(string statements) => ILReader.MainBody(statements).Count(static instruction => instruction == "leave label");
    }

    [Fact]
    public void Throw_IsOneInstruction()
        => ILReader.AssertContainsRun(ILReader.MainBody("throw FormatException()"), "newobj FormatException::.ctor", "throw");

    /// <summary>
    /// The JIT inlines a method that always throws, which hides it from stack traces, unless it sees that the method never returns
    /// (runtime semantics 10.8). So the body of every kind of member ends with the <c>throw</c>.
    /// </summary>
    [Theory]
    [InlineData("func F() { throw FormatException() }", "F")]
    [InlineData("func F(): Int { throw FormatException() }", "F")]
    [InlineData("func F(): Nothing { throw FormatException() }", "F")]
    [InlineData("func F() = throw FormatException()", "F")]
    [InlineData("func F() { if true { throw FormatException() }; Print(1) }", "F")]
    [InlineData("func F() { let n: Int = throw FormatException() }", "F")]
    [InlineData("class C { func F() { throw FormatException() } }", "F")]
    [InlineData("struct S(var N: Int) { mutating func F() { throw FormatException() } }", "F")]
    [InlineData("class C { var P: Int get() { throw FormatException() } set(value) { } }", "get_P")]
    [InlineData("class C { var P: Int get() = throw FormatException() }", "get_P")]
    [InlineData("class C { var P: Int get() = 1 set(value) { throw FormatException() } }", "set_P")]
    [InlineData("class C { var P: Int get() = 1 set(value) = throw FormatException() }", "set_P")]
    [InlineData("class C { init() { throw FormatException() } }", ".ctor", "ldarg.0", "call Object::.ctor")]
    [InlineData("class C { init { throw FormatException() } }", ".ctor", "ldarg.0", "call Object::.ctor")]
    [InlineData("class C { init { if true { throw FormatException() } }; let N: Int = 1 }", ".ctor", "ldarg.0", "call Object::.ctor")]
    [InlineData("struct S { init() { throw FormatException() } }", ".ctor")]
    [InlineData("let N: Int = throw FormatException()", ".cctor")]
    public void BodyThatAlwaysThrows_EndsWithTheThrow(string declaration, string method, params string[] start)
        => Assert.Equal([.. start, "newobj FormatException::.ctor", "throw"], ILReader.Instructions($"{declaration}\nfunc Main() {{ }}", method));

    /// <summary>
    /// In a body whose end can't be reached, a block of a <c>try</c> that never completes has no <c>leave</c> or <c>endfinally</c>,
    /// and an empty <c>finally</c> has no region.
    /// </summary>
    [Theory]
    [InlineData("try { throw FormatException() } catch { throw TimeoutException() }", "newobj FormatException::.ctor", "throw", "pop", "newobj TimeoutException::.ctor", "throw")]
    [InlineData("try { throw FormatException() } catch e: Exception { throw e }", "newobj FormatException::.ctor", "throw", "stloc.0", "rethrow")]
    [InlineData("try { throw FormatException() } finally { GC.Collect() }", "nop", "newobj FormatException::.ctor", "throw", "call GC::Collect", "endfinally")]
    [InlineData("try { throw FormatException() } finally { }", "newobj FormatException::.ctor", "throw")]
    [InlineData("try { return } finally { }", "ret")]
    [InlineData("let n = try { 1 } finally { }; throw FormatException()", "ldc.i4.1", "stloc.0", "newobj FormatException::.ctor", "throw")]
    [InlineData("try { throw FormatException() } catch { throw TimeoutException() } finally { }", "newobj FormatException::.ctor", "throw", "pop", "newobj TimeoutException::.ctor", "throw")]
    [InlineData("try { throw FormatException() } finally { throw TimeoutException() }", "nop", "newobj FormatException::.ctor", "throw", "newobj TimeoutException::.ctor", "throw")]
    [InlineData("if true { throw FormatException() }; try { } catch { }", "newobj FormatException::.ctor", "throw")]
    [InlineData("try { return } catch { throw FormatException() }", "leave label", "pop", "newobj FormatException::.ctor", "throw", "ret")]
    public void TryThatNeverCompletes_HasNoCodeThatNeverRuns(string statements, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions($"func F() {{ {statements} }}\nfunc Main() {{ }}", "F"));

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
    /// So is what an operator, a template or an assignment evaluates before a <c>try</c>. Nothing is on the stack where that starts, and
    /// what comes after it, or needs no order, stays in place.
    /// </summary>
    [Theory]
    // An operand of an operator, and the comparer, which would be on the stack below both
    [InlineData("return n + try { 1 } catch { 2 }", "ldarg.0 stloc.0 ldc.i4.1 stloc.2 leave", "ldloc.2 stloc.1 ldloc.0 ldloc.1 add ret")]
    [InlineData("return (try { 1 } catch { 2 }) + n", "ldc.i4.1 stloc.0 leave", "ldloc.0 ldarg.0 add ret")]
    [InlineData("return 5 - try { 1 } catch { 2 }", "ldc.i4.1 stloc.1 leave", "ldloc.1 stloc.0 ldc.i4.5 ldloc.0 sub ret")]
    [InlineData("return p == (try { p } catch { p }) ? 1 : 2", "ldarg.1 stloc.0 ldarg.1 stloc.2 leave", "ldloc.2 stloc.1 call EqualityComparer<P>::get_Default ldloc.0 ldloc.1 callvirt")]
    [InlineData("return (try { p } catch { p }) == p ? 1 : 2", "ldarg.1 stloc.1 leave", "ldloc.1 stloc.0 call EqualityComparer<P>::get_Default ldloc.0 ldarg.1 callvirt")]
    // A string stays in place if it is a literal. More than four are put in an array, which is made last.
    [InlineData("return (s + \"-\" + try { s } catch { \"\" }).Length", "ldstr \"null\" stloc.0 ldarg.2 stloc.2 leave", "stloc.1 ldloc.0 ldstr \"-\" ldloc.1 call")]
    [InlineData("return ((try { s } catch { \"\" }) + \"b\" + \"c\" + \"d\").Length", "ldarg.2 stloc.0 leave", "ldstr \"null\" ldstr \"b\" ldstr \"c\" ldstr \"d\" call")]
    [InlineData("return ((try { s } catch { \"\" }) + \"b\" + \"c\" + \"d\" + \"e\").Length", "ldarg.2 stloc.1 leave", "stloc.0 ldc.i4.5 newarr String dup ldc.i4.0 ldloc.0 stelem.ref")]
    // The array and the index of an element
    [InlineData("let a = s.Split(s); return a[try { 1 } catch { 2 }].Length", "ldloc.0 stloc.1 ldc.i4.1 stloc.3 leave", "ldloc.3 stloc.2 ldloc.1 ldloc.2 ldelem.ref")]
    [InlineData("let a = s.Split(s); a[n] = try { s } catch { \"\" }; return 1", "ldloc.0 stloc.1 ldarg.0 stloc.2 ldarg.2 stloc.s 4 leave", "ldloc.s 4 stloc.3 ldloc.1 ldloc.2 ldloc.3 stelem.ref")]
    [InlineData("let a = s.Split(s); a[try { 1 } catch { 2 }] = s; return 1", "ldloc.0 stloc.1 ldc.i4.1 stloc.3 leave", "ldloc.3 stloc.2 ldloc.1 ldloc.2 ldarg.2 stelem.ref")]
    // The zero value of a parameter that is left out
    [InlineData("return Add(b: try { 1 } catch { 2 })", "ldc.i4.1 stloc.1 leave", "ldloc.1 stloc.0 ldc.i4.0 ldloc.0 ldc.i4.1 call Add$default")]
    // A 'try' without a value, in a block that has one
    [InlineData("return n + if n == 1 { try { Print(s) } catch { }; 2 } else { 3 }", "ldarg.0 stloc.0 ldarg.0 ldc.i4.1", "stloc.1 ldloc.0 ldloc.1 add ret")]
    // The right side runs only if the left one does not decide, and has nothing below it.
    [InlineData("return n == 1 && try { true } catch { false } ? 1 : 2", "ldarg.0 ldc.i4.1 bne.un label ldc.i4.1 stloc.0 leave", "ldloc.0 brfalse")]
    public void OperandsBeforeATry_AreStoredInLocals(string statements, string start, string end)
    {
        var il = string.Join(' ', ILReader.Instructions($$"""
            struct P(let N: Int)
            func Add(a: Int = 1, b: Int = 2): Int = a + b
            func F(n: Int, p: P, s: String): Int { {{statements}} }
            func Main() { }
            """, "F"));

        Assert.Contains(start, il, StringComparison.Ordinal);
        Assert.Contains(end, il, StringComparison.Ordinal);
    }

    /// <summary>
    /// The address of a variable is taken after the <c>try</c>, because it is always the same. That of an element is stored.
    /// </summary>
    [Theory]
    [InlineData("var s = Spot(1); s.Move(try { 1 } catch { 2 })", "stloc.0 ldc.i4.1 stloc.2 leave", "ldloc.2 stloc.1 ldloca.s 0 ldloc.1 call Spot::Move")]
    [InlineData("var s = Spot(1); s.X = try { 1 } catch { 2 }", "stloc.0 ldc.i4.1 stloc.2 leave", "ldloc.2 stloc.1 ldloca.s 0 ldloc.1 stfld Spot::X")]
    [InlineData("Arrays.Spots()[1].Move(try { 1 } catch { 2 })", "call Arrays::Spots ldc.i4.1 ldelema Spot stloc.0 ldc.i4.1 stloc.2 leave", "ldloc.2 stloc.1 ldloc.0 ldloc.1 call Spot::Move")]
    public void AddressBeforeATry_IsStoredUnlessItNeverChanges(string statements, string start, string end)
    {
        var il = string.Join(' ', ILReader.MainBody(statements, TestReferences.WithLibrary));

        Assert.Contains(start, il, StringComparison.Ordinal);
        Assert.Contains(end, il, StringComparison.Ordinal);
    }

    /// <summary>
    /// Nothing can hold the object under construction, so it is loaded after the arguments with a <c>try</c>.
    /// </summary>
    [Fact]
    public void ThisOfABaseConstructorCall_IsLoadedAfterATry()
    {
        var il = string.Join(' ', ILReader.Instructions(ILReader.CompileToBytes("""
            open class B(a: Int, b: Int, c: Int)
            class D(n: Int) : B(n, try { 1 } catch { 2 }, 3)
            func Main() { }
            """), "D", ".ctor", "n"));

        Assert.StartsWith("ldarg.1 stloc.0 ldc.i4.1 stloc.2 leave", il, StringComparison.Ordinal);
        Assert.EndsWith("ldloc.2 stloc.1 ldarg.0 ldloc.0 ldloc.1 ldc.i4.3 call .ctor ret", il, StringComparison.Ordinal);
    }

    /// <summary>
    /// No path falls through the call of a function that returns <c>Nothing</c>, also as a statement (runtime semantics 10.5).
    /// </summary>
    [Fact]
    public void CallThatNeverReturns_IsFollowedByAThrow()
    {
        const string Fail = "\nfunc Fail(n: Int = 1): Nothing { throw FormatException() }\nfunc Main() { }";
        Assert.Equal(["ldc.i4.2", "call Fail", "ldnull", "throw"], ILReader.Instructions($"func F(): Int {{ Fail(2) }}{Fail}", "F"));
        ILReader.AssertContainsRun(ILReader.Instructions($"func F(s: String?): String = s ?? Fail(){Fail}", "F"), "call Fail$default", "ldnull", "throw");
        ILReader.AssertContainsRun(ILReader.Instructions($"func F() = Fail(){Fail}", "Fail$default"), "call Fail", "ldnull", "throw");
        Assert.Equal(["ldc.i4.1", "call Environment::Exit", "ldnull", "throw"], ILReader.MainBody("Environment.Exit(1)"));
    }

    /// <summary>
    /// The static <c>F$default</c> of a method that can be overridden only computes the defaults, so it returns.
    /// </summary>
    [Fact]
    public void FunctionThatReturnsNothing_IsMarked()
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes("""
            func Fail(n: Int = 1): Nothing { throw FormatException() }
            func Infer() = Fail()
            open class A {
                open func Stop(n: Int = 1): Nothing { Fail(n) }
                func Run() { }
            }
            struct S { func Stop(): Nothing { Fail() } }
            func Main() { }
            """)));
        var reader = pe.GetMetadataReader();

        Assert.Equal(
            ["Fail DoesNotReturnAttribute", "Fail$default CompilerGeneratedAttribute DoesNotReturnAttribute", "Infer DoesNotReturnAttribute",
                "Stop DoesNotReturnAttribute", "Stop$default CompilerGeneratedAttribute", "Run ", "Stop IsReadOnlyAttribute DoesNotReturnAttribute"],
            reader.MethodDefinitions.Select(reader.GetMethodDefinition)
                .Select(method => (Name: reader.GetString(method.Name), Method: method))
                .Where(static method => method.Name.Split('$')[0] is "Fail" or "Infer" or "Stop" or "Run")
                .Select(method => $"{method.Name} {MetadataTestHelper.AttributesOf(reader, method.Method.GetCustomAttributes())}"));
    }

    /// <summary>
    /// Every program here passes ILVerify: no path falls out of a block, and every label is at an instruction inside its block.
    /// </summary>
    [Theory]
    [InlineData("try { while true { } } catch { while true { } }")]
    [InlineData("try { if c { return } } catch { if c { return } }")]
    [InlineData("if true { return }; try { return } catch { throw FormatException() }")]
    [InlineData("while true { try { if c { break } else { continue } } catch { throw FormatException() } }")]
    [InlineData("try { throw c ? FormatException() : TimeoutException() } catch { }")]
    [InlineData("try { while true { } } finally { while true { } }")]
    [InlineData("if true { return }; try { return } catch { } finally { Print(1) }")]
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
    [InlineData("let x = try { c ? 1 : throw FormatException() } catch { return } finally { Print(1) }")]
    [InlineData("let x: Int = try { throw FormatException() } catch { throw TimeoutException() }")]
    [InlineData("let x: IComparable = try { 1 } catch { \"a\" }")]
    [InlineData("let x: Exception = try { FormatException() } catch e: TimeoutException { e } catch { TimeoutException() }")]
    [InlineData("let x: Int? = try { 1 } catch { null }")]
    [InlineData("let x: Int = try { if true { while true { } }; 1 } catch { 1 }")]
    [InlineData("let x = try { 1 } finally { while true { } }")]
    [InlineData("while true { let x = try { if c { break } else { continue } } catch { 1 } finally { Print(1) } }")]
    [InlineData("while try { c } catch { return } { try { } catch { } }")]
    [InlineData("Print(try { null } catch { null })")]
    [InlineData("if true { return }; let x = 1 + try { 1 } catch { 2 }")]
    [InlineData("let x = 1 + if c { while c { try { break } finally { } }; 2 } else { 3 }")]
    [InlineData("let x = try { 1 + try { 2 } catch { 3 } } catch { 4 } + try { 5 } finally { 1 + try { 6 } catch { 7 } }")]
    [InlineData("while c { let x = 1 + try { if c { break }; 2 } catch { return } finally { Print(1) } }")]
    [InlineData("let x = \"${c} ${try { return } catch { 1 }} ${try { 2 } catch { Fail() }}\"")]
    [InlineData("let a = \"\".Split(\"\"); a[1 + try { 1 } catch { 2 }] += c ? a[try { 1 } catch { 2 }] : try { throw FormatException() } catch { \"\" }")]
    [InlineData("let x = 1 == (try { 1 } catch { null }) && (try { \"a\" } catch { null }) != null")]
    [InlineData("let x: IComparable = 1; let y = x == (try { x } catch { return }) || (try { x } catch { Fail() }) === x")]
    [InlineData("let a = \"\".Split(\"\"); a[0] = throw try { FormatException() } catch { TimeoutException() }")]
    [InlineData("let a = \"\".Split(\"\"); a[0] = try { return } catch { throw FormatException() }")]
    [InlineData("let a = \"\".Split(\"\"); a[throw try { FormatException() } catch { TimeoutException() }] = \"\"")]
    [InlineData("let a = \"\".Split(\"\"); Print(a[try { return } catch { Fail() }])")]
    [InlineData("let x = 1 + Add(if true { throw FormatException() } else { 1 }, try { 1 } catch { 2 })")]
    [InlineData("Add(try { 1 } catch { 2 }, try { Add(3, try { 4 } catch { 5 }) } catch { 6 })")]
    [InlineData("let x = c && try { c } catch { false } || try { c } catch { true }")]
    [InlineData("let x = if c { try { Print(1) } catch { }; 1 } else { try { 2 } catch { 3 } }")]
    [InlineData("let x = try { Fail() } catch { 1 }; let y = try { 1 } catch e: Exception { throw e }")]
    [InlineData("let x: Int = try { Add(if true { Fail() } else { 1 }, try { Fail() } catch { 1 }) } catch { Fail() }")]
    [InlineData("let x = c ? 1 : Fail()")]
    [InlineData("let x: IComparable = c ? Fail() : 1")]
    [InlineData("Add(1, Fail())")]
    [InlineData("Add(b: Fail(), a: 1)")]
    [InlineData("return Fail()")]
    [InlineData("while Fail() { }")]
    [InlineData("while c { try { let x = 1 + (c ? 2 : Fail()) } catch { Fail() } finally { Print(1) } }")]
    [InlineData("try { return Fail() } finally { Fail() }")]
    public void Program_Verifies(string statements)
        => ILReader.CompileToBytes($"func F(c: Bool) {{ {statements} }}\nfunc Add(a: Int, b: Int): Int = a + b\nfunc Fail(): Nothing {{ throw FormatException() }}\nfunc Main() {{ }}");
}
