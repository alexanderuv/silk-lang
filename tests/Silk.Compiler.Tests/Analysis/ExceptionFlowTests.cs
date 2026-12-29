using Silk.Compiler.Diagnostics;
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
    [InlineData("try { return 1 } finally { Print(1) }")]
    [InlineData("try { return 1 } catch { Print(1) } finally { throw FormatException() }")]
    [InlineData("try { return 1 } catch { Print(1) } finally { while true { } }")]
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
        var error = Assert.Single(diagnostics);
        var (line, column) = text.GetLineAndColumn(error.Span.Start);
        Assert.Equal(("SILK2032", position), (error.Descriptor.Id, $"{line}:{column}"));
    }

    /// <summary>
    /// The first statement that cannot be reached is reported once per block, in the same way after each expression that never completes
    /// (rule 6.28). A <c>catch</c> can always run, and so can a <c>finally</c> after blocks that jump (rule 6.22.5).
    /// </summary>
    [Theory]
    [InlineData("{leave}\nPrint(1)\nPrint(2)", "3:1")]
    [InlineData("if c {\n{leave}\nPrint(1)\n}\nreturn 1", "4:1")]
    [InlineData("if c { {leave} } else { return 1 }\nPrint(1)", "3:1")]
    [InlineData("try { {leave} } catch { {leave} }\nPrint(1)\nPrint(2)", "3:1")]
    [InlineData("try { Print(1) } catch { Print(2) } finally { {leave} }\nPrint(3)", "3:1")]
    [InlineData("try {\n{leave}\nPrint(1)\n} catch {\n{leave}\nPrint(2)\nPrint(3)\n}", "4:1", "7:1")]
    [InlineData("while c {\ntry { {leave} } catch { continue }\nPrint(1)\n}\nreturn 1", "4:1")]
    [InlineData("while true { try { Print(1) } catch { {leave} } }\nPrint(1)", "3:1")]
    [InlineData("while true {\ntry { {leave} } finally { Print(1) }\nbreak\n}", "4:1")]
    [InlineData("try { } catch { Print(1) }; return 1")]
    [InlineData("try { {leave} } catch { Print(1) }; return 1")]
    [InlineData("try { return 1 } catch { {leave} } finally { Print(1); Print(2) }")]
    [InlineData("if c { try { {leave} } finally { Print(1) } }; return 1")]
    [InlineData("while true { try { break } catch { {leave} } finally { Print(1) } }; return 1")]
    public void CodeAfterAnyWayToLeave_IsReportedOncePerBlock(string statements, params string[] positions)
    {
        foreach (var source in WithEachWayToLeave(statements))
        {
            var (_, diagnostics, text) = Analyze(source);
            Assert.All(diagnostics, static diagnostic => Assert.Equal("SILK2032", diagnostic.Descriptor.Id));
            Assert.Equal(positions, diagnostics.Select(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start)).Select(static start => $"{start.Line}:{start.Column}"));
        }
    }

    /// <summary>
    /// A loop without an end needs no <c>return</c> after it unless a <c>break</c>, also one in a <c>try</c>, leaves it (rule 3.11.1).
    /// </summary>
    [Theory]
    [InlineData("while true { if c { {leave} }; if !c { return 1 } }")]
    [InlineData("while true { try { {leave} } catch { while true { break } } }")]
    [InlineData("while true { try { break } finally { {leave} } }")]
    [InlineData("do { try { return 1 } catch { {leave} } } while true")]
    [InlineData("try { while true { } } catch { {leave} }")]
    [InlineData("while true { try { if c { break } } catch { {leave} } }", MissingReturn)]
    [InlineData("while true { try { {leave} } catch { break } }", MissingReturn)]
    [InlineData("outer@ while true { while c { try { {leave} } catch { break@outer } } }", MissingReturn)]
    [InlineData("while c { {leave} }", MissingReturn)]
    public void LoopWithoutAnEnd_IsLeftOnlyByABreakThatRuns(string statements, params string[] expected)
    {
        foreach (var source in WithEachWayToLeave(statements))
            AssertErrors(source, expected);
    }

    private static IEnumerable<string> WithEachWayToLeave(string statements)
        => WaysToLeave.Select(leave => $"func F(c: Bool): Int {{\n{statements.Replace("{leave}", leave, StringComparison.Ordinal)}\n}}\nfunc Fail(): Nothing {{ throw FormatException() }}\nfunc Main() {{ }}");

    [Theory]
    [InlineData("let x: Int; if c { x = 1 } else { throw FormatException() }; return x")]
    [InlineData("let x: Int; let y = c ? 1 : throw FormatException(); x = y; return x")]
    [InlineData("let x: Int; let y = try { x = 1; 2 } catch { return 3 }; return x + y")]
    [InlineData("var x: Int; let y = try { x = 1; 2 } catch { 3 }; return x + y", 58)]
    [InlineData("var x: Int; let y = try { x = 1; 2 } catch { x }; return y", 46)]
    [InlineData("var x: Int; let y = try { x = 1; 2 } finally { Print(x) }; return x + y", 54)]
    [InlineData("var x: Int; while true { let y = try { x = 1; break } catch { 2 } }; return x")]
    [InlineData("var x: Int; while true { let y = try { if c { break }; x = 1; 1 } catch { 2 } }; return x", 89)]
    [InlineData("let x: Int; if try { x = 1; c } catch { false } { return x }; return 1")]
    [InlineData("let x: Int; if try { x = 1; c } catch { false } finally { Print(1) } { return x }; return 1")]
    [InlineData("var x: Int; if try { x = 1; c } catch { true } { return x }; return 1", 57)]
    [InlineData("var x: Int; if try { c } catch { x = 1; true } { return x }; return 1", 57)]
    [InlineData("let x: Int; if (try { x = 1; Maybe(c) } catch { null }) != null { return x }; return 1")]
    [InlineData("let x: Int; if (try { null } catch { x = 1; Maybe(c) }) != null { return x }; return 1")]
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
    [InlineData("let x: Int; try { if !Int.TryParse(\"\", &x) { return 0 } } catch { return 1 }; return x")]
    [InlineData("let x: Int; try { Int.TryParse(\"\", &x) } finally { Print(x) }; return x", 58)]
    [InlineData("let x: Int; while true { try { x = 1; break } catch { return 2 } }; return x")]
    [InlineData("var x: Int; while true { try { x = 1; break } catch { } }; return x")]
    [InlineData("var x: Int; outer@ while true { try { while true { try { break@outer } finally { x = 1 } } } finally { Print(1) } }; return x")]
    [InlineData("var x: Int; outer@ while true { try { while true { try { break@outer } finally { Print(1) } } } finally { x = 1 } }; return x")]
    [InlineData("var x: Int; outer@ while true { try { while true { try { break@outer } catch { x = 1 } } } finally { Print(1) } }; return x", 123)]
    [InlineData("var x: Int; do { try { if c { continue }; x = 1 } finally { Print(1) } } while x > 1; return x", 80)]
    [InlineData("var x: Int; try { try { x = 1; throw FormatException() } finally { Print(x) } } catch { x = 2 }; return x", 74)]
    public void Variable_IsAssignedIfEveryBlockThatCompletesAssignsIt(string statements, params int[] unassigned)
        => AssertIn(statements, [.. unassigned.Select(Unassigned)]);

    /// <summary>
    /// An exception may come after the assignment, and a jump may leave out code between it and the next one.
    /// </summary>
    [Theory]
    [InlineData("let x: Int; try { x = 1 } catch { x = 2 }; return x", 35)]
    [InlineData("let x: Int; try { x = c ? 1 : throw FormatException() } catch { x = 2 }; return x", 65)]
    [InlineData("let x: Int; let y = try { x = 1; 2 } catch { x = 3; 4 }; return x + y", 46)]
    [InlineData("let x: Int; if try { x = 1; false } catch { false } { return 1 }; x = 2; return x", 67)]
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
    [InlineData("let x: Int; while true { try { x = 1; break } catch { } }; return x", 32)]
    [InlineData("let x: Int; while true { try { x = 1 } catch { break }; return x }; x = 2; return x", 69)]
    [InlineData("let x: Int; try { Print(1) } finally { Int.TryParse(\"\", &x) }; x = 2; return x", 64)]
    [InlineData("let x: Int; try { try { x = 1; throw FormatException() } finally { Print(1) } } catch { x = 2 }; return x", 89)]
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
    /// A <c>return</c> ends a constructor only after every <c>finally</c> block around it, which may assign what is missing.
    /// </summary>
    [Theory]
    [InlineData("try { if c { return } } finally { P = 1; Q = 1 }")]
    [InlineData("try { Q = 1; if c { return } } catch { throw TimeoutException() } finally { P = 1 }")]
    [InlineData("P = 1; try { Print(1) } catch { return } finally { Q = 1 }")]
    [InlineData("try { try { if c { return } } finally { P = 1 } } finally { Q = 1 }")]
    [InlineData("Q = 1; try { while c { try { return } catch { return } } } finally { P = 1 }")]
    [InlineData("try { return } finally { throw FormatException() }")]
    public void Constructor_MayReturnBeforeAFinallyBlockThatAssignsTheRest(string statements)
        => AssertErrors(Constructor(statements));

    [Theory]
    [InlineData("P = 1; try { if c { return } } finally { Print(1) }; Q = 1", 21)]
    [InlineData("P = 1; try { try { if c { return } } catch { return } } finally { Print(1) }; Q = 1", 27, 46)]
    [InlineData("P = 1; try { if c { return } } finally { if c { Q = 1 } else { Print(1) } }; if c { return }", 21, 85, 1)]
    [InlineData("P = 1; try { try { return } finally { Print(1) } } finally { Print(2) }", 20)]
    [InlineData("P = 1; try { while c { if c { return } } } finally { Print(1) }; Q = 1", 31)]
    [InlineData("P = 1; while c { try { return } finally { Print(1) } }; Q = 1", 24)]
    public void Constructor_AssignsEveryPropertyBeforeAReturnThatNoFinallyBlockCompletes(string statements, params int[] columns)
        => AssertErrors(Constructor(statements), [.. columns.Select(static column
            => $"SILK2146 {(column == 1 ? 4 : 5)}:{column}: This constructor must assign property 'Q' on every path")]);

    private static string Constructor(string statements)
        => $"class A {{\nlet P: Int\nlet Q: Int\ninit(c: Bool) {{\n{statements}\n}}\n}}\nfunc Main() {{ }}";

    [Theory]
    [InlineData("try { P = 1 } catch { throw TimeoutException() }; Print(P)")]
    [InlineData("try { Print(1) } finally { P = 1 }; Print(P)")]
    [InlineData("try { throw TimeoutException() } catch e: FormatException { P = 1 } catch { P = 2 }; Print(P)")]
    [InlineData("while true { try { break } finally { P = 1 } }; Print(P)")]
    [InlineData("try { P = 1 } catch { throw TimeoutException() } finally { Print(P) }", "SILK2143 4:66: Property 'P' must be assigned before it is used")]
    [InlineData("try { P = 1 } finally { P = 2 }", "SILK2031 4:25: Cannot assign to 'P' because it is declared with 'let' and may already have been assigned")]
    [InlineData("try { P = 1 } catch { Use(); throw TimeoutException() }; Use()", "SILK2144 4:23: 'Use' cannot be used until property 'P' is assigned")]
    public void Property_IsAssignedInAnInitBlockAsALocalIs(string statements, params string[] expected)
        => AssertErrors($"class A {{\nlet P: Int\ninit {{\n{statements}\n}}\nfunc Use() {{ }}\n}}\nfunc Main() {{ }}", expected);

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
    [InlineData("let x: Int; if missing && try { x = 1; c } catch { false } { return x }; return 1", 16)]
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

    /// <summary>
    /// A call that never returns ends its path as a <c>throw</c> does.
    /// </summary>
    [Theory]
    [InlineData("Fail(1)")]
    [InlineData("if c { return 1 }; Fail(1)")]
    [InlineData("return Fail(1)")]
    [InlineData("let x: Int = Fail(1)")]
    [InlineData("Math.Sqrt(Fail(1))")]
    [InlineData("try { return 1 } catch { Fail(1) }")]
    [InlineData("try { return 1 } catch { } finally { Fail(1) }")]
    [InlineData("let x: Int; if c { x = 1 } else { Fail(1) }; return x")]
    [InlineData("while true { try { Fail(1) } catch { break } }", MissingReturn)]
    [InlineData("c || Fail(1) == 1; return 1", "SILK2016 2:6: An expression of type 'Nothing' does not produce a value")]
    [InlineData("G(missing, Fail(1))", "SILK2001 2:3: The name 'missing' does not exist in the current context")]
    public void CallThatNeverReturns_EndsThePath(string statements, params string[] expected) => AssertWithFail(statements, expected);

    /// <summary>
    /// Nothing is reported for the path after a call that was only rejected for its arguments.
    /// </summary>
    [Theory]
    [InlineData("Fail(c)", 6)]
    [InlineData("if c { return 1 } else { Fail(c) }", 31)]
    [InlineData("let x: Int; if c { x = 1 } else { Fail(c) }; return x", 40)]
    [InlineData("while true { Fail(c) }; return 1", 19)]
    public void RejectedCallOfAFunctionThatNeverReturns_MayEndThePath(string statements, int argument)
        => AssertWithFail(statements, $"SILK2007 2:{argument}: Argument for parameter 'n' of 'Fail': cannot convert type 'Bool' to 'Int'");

    [Theory]
    [InlineData("l.Fail()", "SILK2351 7:3: Cannot use 'Fail' on a value of type 'L?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("L.Fail()", "SILK2067 7:3: 'L.Fail' is not static; use it through a value of type 'L'")]
    [InlineData("L().Hide()", "SILK2066 7:5: 'Hide' is private and cannot be used here")]
    [InlineData("}\nclass M : L() {\nfunc G(): Int { Hide() }", "SILK2010 6:6: Function 'F' must return a value of type 'Int'", "SILK2066 9:17: 'Hide' is private and cannot be used here")]
    [InlineData("s.Up()", "SILK2105 7:3: Cannot call 'mutating' method 'S.Up' because 's' is a parameter; copy it into a 'var' first")]
    [InlineData("let x: Int; if s.N == 1 { x = 1 } else { l.Fail() }; return x", "SILK2351 7:44: Cannot use 'Fail' on a value of type 'L?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("L()?.Fail()", "SILK2010 6:6: Function 'F' must return a value of type 'Int'")]
    public void RejectedCallOfAMethodThatNeverReturns_MayEndThePath(string statements, params string[] expected)
        => AssertErrorsBesideWarnings($$"""
            open class L { func Fail(): Nothing { throw FormatException() }
                private func Hide(): Nothing { Fail() } }
            struct S(var N: Int) {
                mutating func Up(): Nothing { throw FormatException() }
            }
            func F(l: L?, s: S): Int {
            {{statements}}
            }
            func Main() { }
            """, expected);

    /// <summary>
    /// A call of a function or member that does not exist may be meant to never return. So nothing is reported only because the path goes on
    /// after it.
    /// </summary>
    [Theory]
    [InlineData("if c { return 1 }; Fial(1)", "2:20")]
    [InlineData("return if c { 1 } else { Fial(1) }", "2:26")]
    [InlineData("Math.Sqrt(Fial(1))", "2:11")]
    [InlineData("G(missing, Fial(1))", "2:12", "SILK2001 2:3: The name 'missing' does not exist in the current context")]
    [InlineData("if Fial(1) == 1 && c { return 1 }", "2:4")]
    [InlineData("let y = Maybe(c) ?? Fial(1); if c { return y }; Fial2(1)", "2:21", "SILK2002 2:49: The function 'Fial2' does not exist")]
    [InlineData("try { return 1 } catch { Fial(1) }", "2:26")]
    [InlineData("try { return 1 } catch { } finally { Fial(1) }", "2:38")]
    [InlineData("when c { true -> return 1; else -> Fial(1) }", "2:36")]
    [InlineData("let x: Int; if c { x = 1 } else { Fial(1) }; return x", "2:35")]
    [InlineData("let x: Int; try { x = 1 } catch { Fial(1) }; return x", "2:35")]
    [InlineData("let x: Int; when c { true -> x = 1; else -> Fial(1) }; return x", "2:45")]
    [InlineData("let x: Int; while true { if c { x = 1; break }; Fial(1) }; return x", "2:49")]
    [InlineData("let x: Int; if c { x = 1; Fial(1) }; x = 2; return x", "2:27")]
    [InlineData("Fial(1); let x: Int; return x", "2:1")]
    public void CallOfANonexistentFunction_MayEndThePath(string statements, string call, params string[] others)
        => AssertIn(statements, [$"SILK2002 {call}: The function 'Fial' does not exist", .. others]);

    [Theory]
    [InlineData("if c { return 1 }; Environment.Exitt(1)", "SILK2065 2:32: The type 'Environment' has no member named 'Exitt'")]
    [InlineData("if c { return 1 }; e.Dei()", "SILK2065 2:22: The type 'E' has no member named 'Dei'")]
    [InlineData("if c { return 1 }; E().Dei()", "SILK2065 2:24: The type 'E' has no member named 'Dei'")]
    [InlineData("let x: Int; if c { x = 1 } else { e.Dei() }; return x", "SILK2065 2:37: The type 'E' has no member named 'Dei'")]
    [InlineData("return n ?? e.Dei()", "SILK2065 2:15: The type 'E' has no member named 'Dei'")]
    [InlineData("if c { return 1 }; let Environment = 1; Environment.Exit(1)", "SILK2250 2:53: The type 'Int' has no member named 'Exit'; 'Environment' is a value here, not a type")]
    [InlineData("maybe?.Dei()!!", "SILK2065 2:8: The type 'E' has no member named 'Dei'")]
    [InlineData("e.Die(missing())", "SILK2002 2:7: The function 'missing' does not exist")]
    [InlineData("if c { return 1 }; Enviroment.Exit(1)", "SILK2001 2:20: The name 'Enviroment' does not exist in the current context")]
    [InlineData("let x: Int; if c { x = 1 } else { lgger.Fail(\"x\") }; return x", "SILK2001 2:35: The name 'lgger' does not exist in the current context")]
    [InlineData("e.Lgger.Fail(\"x\")", "SILK2065 2:3: The type 'E' has no member named 'Lgger'")]
    [InlineData("lgger.Inner.Fail(\"x\")", "SILK2001 2:1: The name 'lgger' does not exist in the current context")]
    [InlineData("(lggers[0]!!).Fail(\"x\")", "SILK2001 2:2: The name 'lggers' does not exist in the current context")]
    [InlineData("(maybe ?? lgger).Fail(\"x\")", "SILK2001 2:11: The name 'lgger' does not exist in the current context")]
    [InlineData("(c ? e : lgger).Die(1)", "SILK2001 2:10: The name 'lgger' does not exist in the current context")]
    [InlineData("(maybe ?? Lgger()).Fail(\"x\")", "SILK2002 2:11: The function 'Lgger' does not exist")]
    [InlineData("(c ? e : GetLgger().Next).Die(1)", "SILK2002 2:10: The function 'GetLgger' does not exist")]
    [InlineData("(lgger as E).Die(1)", "SILK2001 2:2: The name 'lgger' does not exist in the current context")]
    [InlineData("(e as Lgger).Fail(\"x\")", "SILK2014 2:7: The type 'Lgger' could not be found")]
    [InlineData("System.Enviroment.Exit(1)", "SILK2073 2:8: The namespace 'System' has no type named 'Enviroment'")]
    [InlineData("return n ?? Enviroment.Exit(1)", "SILK2001 2:13: The name 'Enviroment' does not exist in the current context")]
    public void CallOfAMemberOfSomethingNonexistent_MayEndThePath(string statements, params string[] expected) => AssertWithMembers(statements, expected);

    /// <summary>
    /// What a path without the call causes stays, and so does what follows a safe call, which may not run, and a name that is not in what
    /// is called, such as one in an argument.
    /// </summary>
    [Theory]
    [InlineData("if c { e.Dei() }", MissingReturn, "SILK2065 2:10: The type 'E' has no member named 'Dei'")]
    [InlineData("let x: Int; if c { e.Dei() }; return x", "SILK2030 2:38: Variable 'x' must be assigned before it is used", "SILK2065 2:22: The type 'E' has no member named 'Dei'")]
    [InlineData("let x: Int; x; e.Dei(); return 1", "SILK2030 2:13: Variable 'x' must be assigned before it is used", "SILK2065 2:18: The type 'E' has no member named 'Dei'")]
    [InlineData("let x: Int; if c { x = 1 }; x = 2; e.Dei(); return 1",
        "SILK2031 2:29: Cannot assign to 'x' because it is declared with 'let' and may already have been assigned", "SILK2065 2:38: The type 'E' has no member named 'Dei'")]
    [InlineData("if maybe?.Dei() == 1 { return 1 }", MissingReturn, "SILK2065 2:11: The type 'E' has no member named 'Dei'")]
    [InlineData("if maybe?.Dei() { return 1 }", MissingReturn, "SILK2065 2:11: The type 'E' has no member named 'Dei'")]
    [InlineData("let x: Int; if maybe?.Dei() == 1 { x = 1 }; return x", "SILK2030 2:52: Variable 'x' must be assigned before it is used", "SILK2065 2:23: The type 'E' has no member named 'Dei'")]
    [InlineData("let y = 1 + maybe?.Dei()", MissingReturn, "SILK2065 2:20: The type 'E' has no member named 'Dei'")]
    [InlineData("Math.Sqrt(maybe?.Dei())", MissingReturn, "SILK2065 2:18: The type 'E' has no member named 'Dei'")]
    [InlineData("let y: E = .init(5)", MissingReturn, "SILK2065 2:13: The type 'E' has no member named 'init'")]
    [InlineData("while c { e.Dei() }", MissingReturn, "SILK2065 2:13: The type 'E' has no member named 'Dei'")]
    [InlineData("try { e.Dei() } catch { }", MissingReturn, "SILK2065 2:9: The type 'E' has no member named 'Dei'")]
    [InlineData("maybe?.Dei()", MissingReturn, "SILK2065 2:8: The type 'E' has no member named 'Dei'")]
    [InlineData("n ?? e.Dei()", MissingReturn, "SILK2065 2:8: The type 'E' has no member named 'Dei'")]
    [InlineData("e.Dei", MissingReturn, "SILK2065 2:3: The type 'E' has no member named 'Dei'")]
    [InlineData("missing", MissingReturn, "SILK2001 2:1: The name 'missing' does not exist in the current context")]
    [InlineData("lgger", MissingReturn, "SILK2001 2:1: The name 'lgger' does not exist in the current context")]
    [InlineData("Again(nme)", MissingReturn, "SILK2001 2:7: The name 'nme' does not exist in the current context")]
    [InlineData("Print(nme)", MissingReturn, "SILK2001 2:7: The name 'nme' does not exist in the current context")]
    [InlineData("Again(nme.Length)", MissingReturn, "SILK2001 2:7: The name 'nme' does not exist in the current context")]
    [InlineData("let x: Int; if c { x = 1 } else { Again(nme) }; return x", "SILK2030 2:56: Variable 'x' must be assigned before it is used", "SILK2001 2:41: The name 'nme' does not exist in the current context")]
    [InlineData("lgger?.Fail(1)", MissingReturn, "SILK2001 2:1: The name 'lgger' does not exist in the current context")]
    [InlineData("if lgger?.Fail(1) == 1 { return 1 }", MissingReturn, "SILK2001 2:4: The name 'lgger' does not exist in the current context")]
    [InlineData("(maybe ?? E(nme)).ToString()", MissingReturn, "SILK2001 2:13: The name 'nme' does not exist in the current context", "SILK2006 2:13: Too many arguments for 'E': it takes 0")]
    [InlineData("\"${nme}\".Trim()", MissingReturn, "SILK2001 2:4: The name 'nme' does not exist in the current context")]
    [InlineData("(nme ? \"a\" : \"b\").Trim()", MissingReturn, "SILK2001 2:2: The name 'nme' does not exist in the current context")]
    [InlineData("Again(e.Dei)", MissingReturn, "SILK2065 2:9: The type 'E' has no member named 'Dei'")]
    public void ErrorOnAPathWithoutTheNonexistentCall_IsReported(string statements, params string[] expected) => AssertWithMembers(statements, expected);

    [Fact]
    public void CallOnANonexistentEnclosingType_MayEndThePath()
        => AssertErrors("""
            class C {
                func Get(): Int {
                    self@Missing.Fail()
                }
            }
            func Main() { }
            """,
            "SILK2235 3:14: There is no enclosing type named 'Missing'");

    private static void AssertWithMembers(string statements, string[] expected)
        => AssertErrorsBesideWarnings($$"""
            func F(c: Bool, e: E, maybe: E?, n: Int?): Int {
            {{statements}}
            }

            class E {
                func Die(n: Int): Nothing {
                    throw FormatException()
                }
            }

            func Again(n: Int) { }
            func Main() { }
            """, expected);

    /// <summary>
    /// The code after the call counts as reachable. Code after a jump is reported all the same.
    /// </summary>
    [Theory]
    [InlineData("Fial(1); Print(1); return 1", 1)]
    [InlineData("Fial(1); return 1; Print(1)", 1, "SILK2032 2:20: Unreachable code")]
    [InlineData("while true { Fial(1) }; return 1", 14, "SILK2032 2:25: Unreachable code")]
    [InlineData("return 1; Fial(1)", 11, "SILK2032 2:11: Unreachable code")]
    public void CallOfANonexistentFunction_DoesNotChangeWhatIsUnreachable(string statements, int call, params string[] unreachable)
    {
        var (_, diagnostics, text) = Analyze($"func F(): Int {{\n{statements}\n}}\nfunc Main() {{ }}");
        Assert.Equal([$"SILK2002 2:{call}: The function 'Fial' does not exist", .. unreachable], diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}";
        }));
    }

    /// <summary>
    /// A loop whose way out has a mistake may end, so the code after it is not reported (rule 6.28).
    /// </summary>
    [Theory]
    [InlineData("while true {\nbrek\n}\nPrint(1)", "SILK2001 3:1: The name 'brek' does not exist in the current context")]
    [InlineData("while true {\nif c {\nBreak\n}\n}\nPrint(1)", "SILK2001 4:1: The name 'Break' does not exist in the current context")]
    [InlineData("while true {\nlet x = if c {\nbrek\n} else {\n1\n}\n}\nPrint(1)", "SILK2001 4:1: The name 'brek' does not exist in the current context")]
    [InlineData("while true {\nc ? brek : Print(2)\n}\nPrint(1)", "SILK2001 3:5: The name 'brek' does not exist in the current context")]
    [InlineData("while true {\nwhen {\nc -> brek\nelse -> Print(2)\n}\n}\nPrint(1)", "SILK2001 4:6: The name 'brek' does not exist in the current context")]
    [InlineData("while true {\nlet x = n ?? brek\n}\nPrint(1)", "SILK2001 3:14: The name 'brek' does not exist in the current context")]
    [InlineData("while true {\nlet x = n ?? (brek)\n}\nPrint(1)", "SILK2001 3:15: The name 'brek' does not exist in the current context")]
    [InlineData("while true {\nif (b ?? brek) {\n}\n}\nPrint(1)", "SILK2001 3:10: The name 'brek' does not exist in the current context")]
    [InlineData("while true {\nbreak@a\n}\nPrint(1)", "SILK2040 3:7: There is no enclosing loop labeled 'a'")]
    [InlineData("while true {\nwhile true {\nbreak@a\n}\n}\nPrint(1)", "SILK2040 4:7: There is no enclosing loop labeled 'a'")]
    [InlineData("a@ while true {\na@ while true {\nbreak@a\n}\n}\nPrint(1)", "SILK2041 3:1: The label 'a' is already used by an enclosing loop")]
    [InlineData("while true {\nFial(c ? break : 1)\n}\nPrint(1)", "SILK2002 3:1: The function 'Fial' does not exist")]
    [InlineData("while true {\nif Fial(break) {\n}\n}\nPrint(1)", "SILK2002 3:4: The function 'Fial' does not exist")]
    [InlineData("while true {\nlet x = Fial(break) ?? 1\n}\nPrint(1)", "SILK2002 3:9: The function 'Fial' does not exist")]
    [InlineData("a@ while true {\nfor i in \"ab\" {\nbreak@a\n}\n}\nPrint(1)", "SILK2015 3:10: A 'for' loop over anything but a range is not yet supported by the compiler")]
    public void LoopWhoseWayOutHasAMistake_MayEnd(string statements, string error)
        => AssertErrors($"func F(c: Bool, n: Int?, b: Bool?) {{\n{statements}\n}}\nfunc Main() {{\n}}", error);

    /// <summary>
    /// A mistake that can't be meant to leave the loop does not hide the code after it.
    /// </summary>
    [Theory]
    [InlineData("while true {\nlet x = missing\n}\n^Print(1)")]
    [InlineData("while true {\nPrint(missing)\n}\n^Print(1)")]
    [InlineData("while true {\nreturn\n^missing\n}\n^Print(1)")]
    [InlineData("while true {\nwhile true {\nmissing\n}\n}\n^Print(1)")]
    [InlineData("while true {\nfor i in missing {\nbreak\n}\n}\n^Print(1)")]
    [InlineData("while true {\nlet x = missing ?? n\n}\n^Print(1)")]
    [InlineData("while true {\nwhile true {\ncontinue@a\n}\n}\n^Print(1)")]
    [InlineData("while true {\nbrek\n}\nreturn\n^Print(1)")]
    [InlineData("while true {\nbreak@a\n}\nreturn\n^Print(1)")]
    public void LoopWithAnotherMistake_DoesNotEnd(string statements)
    {
        const string Start = "func F(n: Int) {\n";
        List<int> expected = [];
        while (statements.IndexOf('^', StringComparison.Ordinal) is var mark and >= 0)
        {
            statements = statements.Remove(mark, 1);
            expected.Add(Start.Length + mark);
        }

        var (_, diagnostics, _) = Analyze($"{Start}{statements}\n}}\nfunc Main() {{\n}}");
        Assert.Equal(expected, diagnostics.Where(static diagnostic => diagnostic.Descriptor == DiagnosticDescriptors.Binder.UnreachableCode).Select(static diagnostic => diagnostic.Span.Start).Order());
    }

    /// <summary>
    /// The statement after a <c>return</c> without the value that it needs may be meant as that value.
    /// </summary>
    [Theory]
    [InlineData("func F(n: Int): Int {\nreturn\nn + 1\n}", "SILK2010 2:1: Function 'F' must return a value of type 'Int'")]
    [InlineData("var P: Int\nget() {\nreturn\n1\n}", "SILK2142 3:1: The getter of 'P' must return a value of type 'Int'")]
    [InlineData("func F(): Itn {\nreturn\n5\n}", "SILK2014 1:11: The type 'Itn' could not be found")]
    [InlineData("func F(c: Bool): Int {\nlet x: Int\nif c {\nx = 1\nreturn\n}\nx = 2\nreturn x\n}", "SILK2010 5:1: Function 'F' must return a value of type 'Int'")]
    [InlineData("func F(): Nothing {\nreturn\nthrow FormatException()\n}", "SILK2373 2:1: Function 'F' returns 'Nothing', so it must never complete")]
    public void CodeAfterAReturnThatLacksItsValue_IsNotReported(string declaration, string error)
        => AssertErrors($"{declaration}\nfunc Main() {{\n}}", error);

    /// <summary>
    /// A function that returns <c>Nothing</c> but completes may be meant to return <c>Unit</c>, so nothing is reported after its calls.
    /// </summary>
    [Fact]
    public void FunctionThatWronglyReturnsNothing_IsTheOnlyError()
        => AssertErrors("""
            func Log(text: String): Nothing {
                Print(text)
            }

            class C {
                func Log(): Nothing {
                }

                init {
                    Log()
                    Print("after the call")
                }
            }

            func Main() {
                Log("a")
                Log("b")
                Print("after the calls")
            }
            """,
            "SILK2373 1:6: Function 'Log' returns 'Nothing', so it must never complete",
            "SILK2373 6:10: Function 'C.Log' returns 'Nothing', so it must never complete");

    /// <summary>
    /// The same goes for one that completes in another way, or only through a call of another one.
    /// </summary>
    [Theory]
    [InlineData("Print(1)\nreturn", "SILK2373 3:1: Function 'Log' returns 'Nothing', so it must never complete")]
    [InlineData("if c {\nreturn\n}\nthrow FormatException()", "SILK2373 3:1: Function 'Log' returns 'Nothing', so it must never complete")]
    [InlineData("return 1", "SILK2009 2:8: Cannot convert type 'Int' to 'Nothing'")]
    [InlineData("return Print(1)", "SILK2016 2:8: An expression of type 'Unit' does not produce a value")]
    public void CodeAfterAFunctionThatWronglyCompletes_IsNotReported(string body, string error)
        => AssertErrors($"func Log(c: Bool): Nothing {{\n{body}\n}}\nfunc Both(): Nothing {{\nLog(true)\n}}\nfunc Main() {{\nLog(true)\nBoth()\nPrint(1)\n}}", error);

    /// <summary>
    /// A function that only returns through calls that never complete is right, and so is the error after its call.
    /// </summary>
    [Fact]
    public void CodeAfterAFunctionThatReturnsAnotherThatNeverCompletes_IsReported()
        => AssertErrors(
            "func Fail(): Nothing {\nthrow FormatException()\n}\nfunc Both(): Nothing {\nreturn Fail()\n}\nfunc Log(): Nothing {\n}\nfunc Main() {\nLog()\nBoth()\nPrint(1)\n}",
            "SILK2373 7:6: Function 'Log' returns 'Nothing', so it must never complete",
            "SILK2032 12:1: Unreachable code");

    /// <summary>
    /// A <c>throw</c> ends the path wherever it stands alone. Outside a <c>catch</c> it lacks its exception, which is the only error.
    /// </summary>
    [Theory]
    [InlineData("try {\nPrint(1)\n} catch {\nthrow\nPrint(2)\n}", "SILK2032 6:1: Unreachable code")]
    [InlineData("try {\nPrint(1)\n} catch {\nthrow\nFormatException()\n}", "SILK2032 6:1: Unreachable code")]
    [InlineData("throw\nPrint(1)", "SILK2375 2:1: 'throw' needs an exception")]
    public void CodeAfterAThrowWithoutAnOperand_IsReportedOnlyInACatch(string statements, string error)
        => AssertErrors($"func F() {{\n{statements}\n}}\nfunc Main() {{\n}}", error);

    /// <summary>
    /// The errors that a getter, a function that returns <c>Nothing</c> and a constructor have at their end depend on the path too.
    /// </summary>
    [Fact]
    public void CallOfANonexistentFunction_MayEndEveryKindOfBody()
        => AssertErrors("""
            func Stop(n: Int?): Nothing {
                n ?? Fial(1)
            }
            func StopHalf(n: Int?): Nothing {
                let m = n ?? Fial(2)
            }
            class A {
                let P: Int
                let Q: Int
                var G: Int
                    get() {
                        Fial(3)
                    }
                init(c: Bool) {
                    if c {
                        P = 1
                    } else {
                        Fial(4)
                    }
                }
                init(n: Int) {
                    P = n
                    Fial(5)
                }
            }
            func Main() { }
            """,
            "SILK2373 1:6: Function 'Stop' returns 'Nothing', so it must never complete",
            "SILK2002 2:10: The function 'Fial' does not exist",
            "SILK2373 4:6: Function 'StopHalf' returns 'Nothing', so it must never complete",
            "SILK2002 5:18: The function 'Fial' does not exist",
            "SILK2002 12:13: The function 'Fial' does not exist",
            "SILK2146 14:5: This constructor must assign property 'Q' on every path",
            "SILK2002 18:13: The function 'Fial' does not exist",
            "SILK2002 23:9: The function 'Fial' does not exist");

    /// <summary>
    /// An error that stays keeps its text, also where it names the property that only the path after the call leaves unassigned.
    /// </summary>
    [Fact]
    public void ErrorBesideANonexistentCall_KeepsItsText()
        => AssertErrors("""
            class A {
                let P: Int
                let Q: Int
                init(c: Bool) {
                    if c {
                        P = 1
                    } else {
                        Fial(1)
                    }
                    Use()
                    Q = 2
                }
                func Use() { }
            }
            func Main() { }
            """,
            "SILK2002 8:13: The function 'Fial' does not exist",
            "SILK2144 10:9: 'Use' cannot be used until property 'P' is assigned");

    private static void AssertWithFail(string statements, params string[] expected)
        => AssertErrors($"func F(c: Bool): Int {{\n{statements}\n}}\nfunc Fail(n: Int): Nothing {{ throw FormatException() }}\nfunc G(a: Int, b: Int): Bool = a < b\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("while true { G(missing, break) }", 16)]
    [InlineData("G(missing, c ? 1 : return 1)", 3)]
    public void JumpInRejectedCode_EndsOnlyItsOwnPath(string statements, int missing)
        => AssertIn(statements, $"SILK2001 2:{missing}: The name 'missing' does not exist in the current context", MissingReturn);
}
