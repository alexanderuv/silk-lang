using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Analysis;

/// <summary>
/// Reachability and definite assignment around <c>try</c>, <c>catch</c>, <c>finally</c> and <c>throw</c> (rules 3.11.1, 6.7.2, 6.22.5 and 6.28).
/// </summary>
public sealed class ExceptionFlowTests
{
    private const string MissingReturn = "SILK2010 1:6: Function 'F' must return a value of type 'Int'";

    private static string Unassigned(int column) => $"SILK2030 2:{column}: Variable 'x' must be assigned before it is used";

    private static string AlreadyAssigned(int column)
        => $"SILK2031 2:{column}: Cannot assign to 'x' because it is declared with 'let' and may already have been assigned";

    private static void AssertIn(string statements, params string[] expected)
        => AssertErrors($"func F(c: Bool): Int {{\n{statements}\n}}\nfunc Maybe(c: Bool): Int? = c ? 1 : null\nfunc G(a: Int, b: Int): Bool = a < b\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("throw FormatException()")]
    [InlineData("if c { return 1 } else { throw FormatException() }")]
    [InlineData("try { return 1 } catch { throw FormatException() }")]
    [InlineData("if c { throw FormatException() }", MissingReturn)]
    [InlineData("return throw FormatException()")]
    [InlineData("let x: Int = throw FormatException()")]
    [InlineData("c ? throw FormatException() : throw TimeoutException()")]
    [InlineData("Math.Sqrt(throw FormatException())")]
    [InlineData("c ? throw FormatException() : Print(1)", MissingReturn)]
    [InlineData("try { throw FormatException() } catch e: FormatException { return 1 } catch { throw TimeoutException() }")]
    [InlineData("while true { try { return 1 } catch { } }")]
    [InlineData("try { return 1 } catch { Print(1) }", MissingReturn)]
    [InlineData("try { Print(1) } catch { return 1 }", MissingReturn)]
    [InlineData("while true { try { throw FormatException() } catch { break } }", MissingReturn)]
    [InlineData("try { return 1 } finally { Print(1) }")]
    [InlineData("try { return 1 } catch { Print(1) } finally { throw FormatException() }")]
    [InlineData("try { return 1 } catch { Print(1) } finally { while true { } }")]
    [InlineData("while true { try { break } finally { throw FormatException() } }")]
    [InlineData("try { return 1 } catch { Print(1) } finally { Print(2) }", MissingReturn)]
    [InlineData("while true { try { break } finally { Print(1) } }", MissingReturn)]
    [InlineData("while true { try { Print(1) } finally { while true { break } } }")]
    public void EndOfAFunction_IsReachedThroughABlockThatCompletes(string statements, params string[] expected) => AssertIn(statements, expected);

    [Theory]
    [InlineData("throw FormatException()\nPrint(1)", "3:1")]
    [InlineData("try { return 1 } catch { return 2 }\nPrint(1)", "3:1")]
    [InlineData("let x: Int = throw FormatException()\nPrint(1)", "3:1")]
    [InlineData("Math.Sqrt(throw FormatException())\nPrint(1)", "3:1")]
    [InlineData("try { throw FormatException(); Print(1) } catch { Print(2) }; return 1", "2:32")]
    [InlineData("try { return 1 } finally { Print(1) }\nPrint(2)", "3:1")]
    [InlineData("try { Print(1) } finally { throw FormatException() }\nPrint(2)", "3:1")]
    [InlineData("while true { try { break } finally { throw FormatException() } }\nPrint(2)", "3:1")]
    public void CodeAfterAJump_IsReportedAsUnreachable(string statements, string position)
    {
        var (_, diagnostics, text) = Analyze($"func F(): Int {{\n{statements}\n}}\nfunc Main() {{ }}");
        var warning = Assert.Single(diagnostics);
        var (line, column) = text.GetLineAndColumn(warning.Span.Start);
        Assert.Equal(("SILK2032", position), (warning.Descriptor.Id, $"{line}:{column}"));
    }

    [Theory]
    [InlineData("let x: Int; if c { x = 1 } else { throw FormatException() }; return x")]
    [InlineData("let x: Int; let y = c ? 1 : throw FormatException(); x = y; return x")]
    [InlineData("let x: Int; let y = if c { x = 1; 2 } else { throw FormatException() }; return x + y")]
    [InlineData("let x: Int; let y = c ? 1 : if !c { x = 1; 2 } else { throw FormatException() }; return x + y", 89)]
    [InlineData("let x: Int; x = c ? 1 : throw FormatException(); try { Print(x) } catch { Print(x) } finally { Print(x) }; return x")]
    [InlineData("let x: Int; try { Print(1) } catch { Print(2) }; x = Maybe(c) ?? throw FormatException(); return x")]
    [InlineData("let x: Int; try { x = c ? 1 : throw FormatException() } catch { return 2 }; return x")]
    [InlineData("let x: Int; try { x = Maybe(c) ?? throw FormatException() } finally { Print(1) }; return x")]
    [InlineData("let x: Int; try { Print(1) } finally { x = Maybe(c) ?? throw FormatException() }; return x")]
    [InlineData("var x: Int; try { x = c ? 1 : throw FormatException() } catch { Print(1) }; return x", 84)]
    [InlineData("var x: Int; try { x = Maybe(c) ?? throw FormatException() } finally { Print(x) }; return x", 77)]
    [InlineData("let x: Int; try { x = 1 } catch { return 2 }; return x")]
    [InlineData("var x: Int; try { x = 1 } catch { x = 2 }; return x")]
    [InlineData("let x: Int; try { Print(1) } catch e: FormatException { x = 1; return x } catch { x = 2; return x }; return 1")]
    [InlineData("var x: Int; try { x = 1 } catch { Print(1) }; return x", 54)]
    [InlineData("var x: Int; try { x = 1; return x } catch { return x }", 52)]
    [InlineData("var x: Int; try { Print(1) } catch { x = 1 }; return x", 54)]
    [InlineData("var x: Int; try { try { x = 1 } catch { return 1 }; Print(x) } catch { return x }; return x", 79)]
    [InlineData("var x: Int; while c { try { x = 1; break } catch { break } }; return x", 70)]
    [InlineData("let x: Int; try { x = 1 } finally { Print(1) }; return x")]
    [InlineData("let x: Int; try { Print(1) } catch { Print(2) } finally { x = 1 }; return x")]
    [InlineData("let x: Int; while true { try { break } finally { x = 1 } }; return x")]
    [InlineData("var x: Int; do { try { if c { continue }; x = 1 } finally { x = 2 } } while x > 1; return x")]
    [InlineData("var x: Int; try { x = 1 } finally { Print(x) }; return x", 43)]
    [InlineData("var x: Int; try { Print(1) } catch { x = 1; throw FormatException() } finally { Print(x) }; return 1", 87)]
    [InlineData("var x: Int; try { x = 1 } catch { Print(1) } finally { if c { x = 2 } }; return x", 81)]
    [InlineData("var x: Int; while true { try { break } finally { if c { x = 1 } } }; return x", 77)]
    public void Variable_IsAssignedIfEveryBlockThatCompletesAssignsIt(string statements, params int[] unassigned)
        => AssertIn(statements, [.. unassigned.Select(Unassigned)]);

    /// <summary>
    /// An exception may come after the assignment, and a jump may leave out code between it and the next one.
    /// </summary>
    [Theory]
    [InlineData("let x: Int; try { x = 1 } catch { x = 2 }; return x", 35)]
    [InlineData("let x: Int; try { x = c ? 1 : throw FormatException() } catch { x = 2 }; return x", 65)]
    [InlineData("let x: Int; try { if c { x = 1; return x } } catch { }; x = 2; return x", 57)]
    [InlineData("let x: Int; try { try { x = 1 } catch { } } catch { x = 2 }; return 1", 53)]
    [InlineData("let x: Int; try { while c { x = 1; break } } catch { x = 2 }; return 1", 54)]
    [InlineData("let x: Int; try { Int.TryParse(\"\", &x) } catch { x = 2 }; return x", 50)]
    [InlineData("let x: Int; while c { try { x = 1 } catch { } }; return 1", 29)]
    [InlineData("let x: Int; try { x = 1 } finally { x = 2 }; return x", 37)]
    [InlineData("let x: Int; try { Print(1) } catch { x = 1; return x } finally { x = 2 }; return x", 66)]
    [InlineData("let x: Int; try { Print(1) } finally { x = 1 }; x = 2; return x", 49)]
    [InlineData("let x: Int; while true { try { break } finally { x = 1 } }; x = 2; return x", 61)]
    [InlineData("let x: Int; try { try { Print(1) } finally { x = 1 } } catch { x = 2 }; return x", 64)]
    [InlineData("let x: Int; while c { try { Print(1) } finally { x = 1 } }; return 1", 50)]
    // Rule 6.7.2 counts this one too, although no path assigns twice.
    [InlineData("let x: Int; try { Print(1) } catch { x = 1; return x }; x = 2; return x", 57)]
    public void Let_IsAssignedOnceInAllBlocks(string statements, int column) => AssertIn(statements, AlreadyAssigned(column));

    /// <summary>
    /// A jump leaves with what its own path has assigned, whatever other paths assign.
    /// </summary>
    [Fact]
    public void Let_MayBeAssignedAfterAJumpThatComesBeforeItsAssignment()
        => AssertIn("let x: Int; while true { try { if c { break }; x = 1; return x } finally { Print(1) } }; x = 2; return x");

    /// <summary>
    /// The properties that <c>finally</c> assigns count at the end of the constructor, but not yet at a <c>return</c> before it (#273).
    /// </summary>
    [Fact]
    public void Property_AssignedInFinally_IsUnassignedAtAReturnInTheTry()
        => AssertErrors(
            """
            class A {
                let P: Int
                init(c: Bool) {
                    try {
                        if c {
                            return
                        }
                    } finally {
                        P = 1
                    }
                }
            }
            func Main() { }
            """,
            "SILK2146 6:17: This constructor must assign property 'P' on every path");

    [Fact]
    public void Properties_AreAssignedAsLocalsAre()
        => AssertErrors(
            """
            class A {
                let P: Int
                let Q: Int
                init {
                    try {
                        P = 1
                        Q = 1
                    } catch {
                        P = 2
                    }
                }
            }
            func Main() { }
            """,
            "SILK2031 9:13: Cannot assign to 'P' because it is declared with 'let' and may already have been assigned",
            "SILK2138 3:9: Property 'Q' must be assigned by an initializer or an 'init' block");

    /// <summary>
    /// A jump in code that did not bind ends the path too.
    /// </summary>
    [Theory]
    [InlineData("G(missing, return 1)", 3)]
    [InlineData("G(missing, throw FormatException())", 3)]
    [InlineData("G(missing, return 1); Print(1)", 3)]
    [InlineData("if G(missing, return 1) { Print(1) }; Print(2)", 6)]
    [InlineData("let x: Int; if c { x = 1 } else { G(missing, return 1) }; return x", 37)]
    [InlineData("let x: Int; while true { x = 1; G(missing, break) }; return x", 35)]
    [InlineData("let x: Int; do { if c { G(missing, continue) }; return 1 } while c; return 2", 27)]
    public void JumpInRejectedCode_EndsThePath(string statements, int missing)
        => AssertIn(statements, $"SILK2001 2:{missing}: The name 'missing' does not exist in the current context");

    [Fact]
    public void RejectedCodeAfterAJump_KeepsTheCodeAfterItUnreachable()
    {
        var (_, diagnostics, _) = Analyze("""
            func F(c: Bool): Int {
                if c {
                    return 1
                    G(missing, return 2)
                } else {
                    return 3
                }
                Print(3)
            }
            func G(a: Int, b: Int): Int = a + b
            func Main() { }
            """);
        Assert.Equal(["SILK2001", "SILK2032", "SILK2032"], diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id).Order());
    }

    [Theory]
    [InlineData("while true { G(missing, break) }", 16)]
    [InlineData("G(missing, c ? 1 : return 1)", 3)]
    public void JumpInRejectedCode_EndsOnlyItsOwnPath(string statements, int missing)
        => AssertIn(statements, $"SILK2001 2:{missing}: The name 'missing' does not exist in the current context", MissingReturn);
}
