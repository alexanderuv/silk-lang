using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding of <c>try</c>, <c>catch</c>, <c>finally</c> and <c>throw</c> (rules 6.21 to 6.23), and smart casts around them (rule 7.15.1).
/// </summary>
public sealed class BinderExceptionTests
{
    private static void AssertErrorsIn(string statements, params string[] expected)
        => AssertErrors($"func F(s: String?, c: Bool): Int {{\n{statements}\n}}\nfunc Main() {{ }}", expected);

    private static string MayBeNull(string position)
        => $"SILK2351 {position}: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first";

    [Fact]
    public void Try_HasItsCatchesInSourceOrder()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(MainOf(AssertNoDiagnostics("""
            func Main() {
                try {
                    throw FormatException("a")
                } catch first: FormatException {
                    Print(first.Message)
                } catch {
                    Print("b")
                }
            }
            """)).Block.Statements[0]);

        var attempt = Assert.IsType<BoundTryExpression>(statement.Expression);
        Assert.Equal(TypeSymbol.Unit, attempt.Type);
        Assert.Equal(["FormatException", "Exception"], attempt.Catches.Select(static clause => clause.ExceptionType.Name));
        Assert.Equal(["first", null], attempt.Catches.Select(static clause => clause.Variable?.Name));
        Assert.Null(attempt.Finally);

        var thrown = Assert.IsType<BoundThrowExpression>(Assert.IsType<BoundExpressionStatement>(Assert.IsType<BoundBlockExpression>(attempt.Body).Statements[0]).Expression);
        Assert.Equal(TypeSymbol.Nothing, thrown.Type);
        Assert.Equal("Exception", thrown.Exception.Type.Name);
    }

    [Fact]
    public void Finally_IsABlockWithoutACatch()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(MainOf(AssertNoDiagnostics("""
            func Main() {
                try {
                } finally {
                    Print("last")
                }
            }
            """)).Block.Statements[0]);

        var attempt = Assert.IsType<BoundTryExpression>(statement.Expression);
        Assert.Empty(attempt.Catches);
        Assert.Single(Assert.IsType<BoundBlockExpression>(attempt.Finally).Statements);
    }

    /// <summary>
    /// Rule 6.22.3. The jump may be meant to end the path, so nothing else is reported about the code after it.
    /// </summary>
    [Theory]
    [InlineData("return", "return")]
    [InlineData("return 1", "return")]
    [InlineData("if c { return 1 }", "return")]
    [InlineData("when { c -> return 1; else -> Print(2) }", "return")]
    [InlineData("try { return 1 } catch { }", "return")]
    [InlineData("try { } finally { return 1 }", "return")]
    [InlineData("while true { return 1 }", "return")]
    [InlineData("break", "break")]
    [InlineData("continue", "continue")]
    [InlineData("break@outer", "break")]
    [InlineData("continue@outer", "continue")]
    [InlineData("if c { break }", "break")]
    [InlineData("while c { continue@outer }", "continue")]
    [InlineData("for i in 1...2 { try { break@outer } catch { } }", "break")]
    [InlineData("while c { try { } finally { break@outer } }", "break")]
    public void JumpOutOfFinally_IsAnError(string jump, string keyword)
    {
        var statement = $"try {{ Print(1) }} finally {{ {jump} }}";
        if (keyword != "return")
            statement = $"outer@ while true {{ {statement}; Print(2) }}";
        var error = $"SILK2372 2:{statement.LastIndexOf(keyword, StringComparison.Ordinal) + 1}: '{keyword}' cannot leave a 'finally' block";
        AssertErrorsIn($"{statement}\nPrint(3)\nreturn 1", error);
    }

    /// <summary>
    /// Nor is the end of the function, where the jump would end every path to it.
    /// </summary>
    [Theory]
    [InlineData("try { Print(1) } finally { return 1 }", "SILK2372 2:28: 'return' cannot leave a 'finally' block")]
    [InlineData("while true { try { Print(1) } finally { break } }", "SILK2372 2:41: 'break' cannot leave a 'finally' block")]
    public void JumpOutOfFinally_MayBeMeantToEndTheFunction(string statements, string error) => AssertErrorsIn(statements, error);

    /// <summary>
    /// While an overload is chosen, the jump is bound too. What was known there does not replace what is known afterwards.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("func Two(x: Int, y: String?): String = \"\"")]
    public void JumpOutOfFinally_IsTheSameInAnOverloadedCall(string overload)
        => AssertErrors(
            $$"""
            {{overload}}
            func Two(x: Int, y: Int = 1): Int = x
            func Main() { }
            func F(s: String?) {
                var n = 0
                var t = s
                do {
                    Two(1, try {
                        n
                    } finally {
                        break
                    })
                    t = "x"
                } while t == null
                Print(t.Length)
            }
            """,
            "SILK2372 11:13: 'break' cannot leave a 'finally' block",
            "SILK2351 15:13: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'\n14:13: 't' is not smart-cast because 't' is declared with 'var'; copy it into a 'let' local and check the copy");

    [Theory]
    [InlineData("while c { break }")]
    [InlineData("inner@ while c { for i in 1...2 { try { continue@inner } catch { break } finally { } } }")]
    [InlineData("throw FormatException()")]
    public void JumpInsideFinally_IsAllowed(string statement)
        => AssertErrorsIn($"while c {{ try {{ Print(1) }} finally {{ {statement} }} }}; return 1");

    [Theory]
    [InlineData("throw 5", "SILK2367 2:7: Only an exception can be thrown; type 'Int' does not convert to 'Exception'")]
    [InlineData("throw null", "SILK2367 2:7: Only an exception can be thrown; type 'Nothing?' does not convert to 'Exception'\n2:7: 'null' makes the type 'Nothing?'; write a value here instead")]
    [InlineData("throw \"text\"", "SILK2367 2:7: Only an exception can be thrown; type 'String' does not convert to 'Exception'")]
    [InlineData("let e: Exception? = null; throw e",
        "SILK2367 2:33: Only an exception can be thrown; type 'Exception?' does not convert to 'Exception'\n2:33: 'Exception?' may be null; use '??', '!!' or check for null first")]
    [InlineData("throw Print(1)", "SILK2016 2:7: An expression of type 'Unit' does not produce a value")]
    [InlineData("throw FormatException", "SILK2064 2:7: 'FormatException' is a type and cannot be used as a value")]
    [InlineData("throw c ? 5 : FormatException()", "SILK2009 2:11: Cannot convert type 'Int' to 'Exception'")]
    [InlineData("try { return 1 }", "SILK2368 2:1: 'try' must be followed by a 'catch' or 'finally' block")]
    [InlineData("try { return 1 } catch e: Any { return e.Wrong }",
        "SILK2369 2:27: The type of a 'catch' must be 'Exception' or a class derived from it, not 'Any'")]
    [InlineData("try { return 1 } catch e: Int { throw e }", "SILK2369 2:27: The type of a 'catch' must be 'Exception' or a class derived from it, not 'Int'")]
    [InlineData("try { return 1 } catch e: String { return e.Wrong }",
        "SILK2369 2:27: The type of a 'catch' must be 'Exception' or a class derived from it, not 'String'")]
    [InlineData("try { return 1 } catch e: IDisposable { return e.Wrong }",
        "SILK2369 2:27: The type of a 'catch' must be 'Exception' or a class derived from it, not 'IDisposable'")]
    [InlineData("try { return 1 } catch e: System.Text.StringBuilder { return e.Wrong }",
        "SILK2369 2:27: The type of a 'catch' must be 'Exception' or a class derived from it, not 'StringBuilder'")]
    [InlineData("try { return 1 } catch e: Exception? { return e.Wrong }",
        "SILK2369 2:27: The type of a 'catch' must be 'Exception' or a class derived from it, not 'Exception?'")]
    [InlineData("try { return 1 } catch e: Exception? { let n: Int = \"\"; return n }",
        "SILK2369 2:27: The type of a 'catch' must be 'Exception' or a class derived from it, not 'Exception?'",
        "SILK2009 2:53: Cannot convert type 'String' to 'Int'")]
    [InlineData("try { return 1 } catch e: Missing? { return e.Wrong }", "SILK2014 2:27: The type 'Missing' could not be found")]
    [InlineData("try { return 1 } catch e: Missing { throw e }", "SILK2014 2:27: The type 'Missing' could not be found")]
    [InlineData("try { return 1 } catch e: Missing { return e.Wrong }", "SILK2014 2:27: The type 'Missing' could not be found")]
    [InlineData("try { return 1 } catch e: Exception { e = Exception(); return 2 }", "SILK2370 2:39: Cannot assign to catch variable 'e'; catch variables are immutable")]
    [InlineData("try { return 1 } finally { return wrong }", "SILK2372 2:28: 'return' cannot leave a 'finally' block",
        "SILK2001 2:35: The name 'wrong' does not exist in the current context")]
    [InlineData("try { Print(1) } finally { break }; return 1", "SILK2039 2:28: 'break' can only be used inside a loop")]
    [InlineData("try { return 1 } catch e: Exception { } finally { Print(e.HResult) }; return 1", "SILK2001 2:57: The name 'e' does not exist in the current context")]
    [InlineData("try { return 1 } catch e: Exception { }; return e.HResult", "SILK2001 2:49: The name 'e' does not exist in the current context")]
    [InlineData("try { return e.HResult } catch e: Exception { return 2 }", "SILK2001 2:14: The name 'e' does not exist in the current context")]
    [InlineData("try { return 1 } catch e: FormatException { return 2 } catch { return e.HResult }", "SILK2001 2:71: The name 'e' does not exist in the current context")]
    [InlineData("try { let n = 1; return n } catch { return n }", "SILK2001 2:44: The name 'n' does not exist in the current context")]
    [InlineData("try { let n = 1; Print(n) } catch { }; return n", "SILK2001 2:47: The name 'n' does not exist in the current context")]
    public void Error_IsReportedOnce(string statements, params string[] expected) => AssertErrorsIn(statements, expected);

    /// <summary>
    /// An operand of type <c>Nothing</c> would run and lose the exception (rule 6.23). The jump still counts, so nothing else is
    /// reported about the code around it, nor about the value of the <c>throw</c>.
    /// </summary>
    [Theory]
    [InlineData("throw\nreturn 5", "2:1")]
    [InlineData("throw (return 5)", "2:1")]
    [InlineData("throw if c { return 1 } else { return 2 }", "2:1")]
    [InlineData("throw c ? return 1 : return 2", "2:1")]
    [InlineData("while true { throw break }; return 1", "2:14")]
    [InlineData("while c { throw\ncontinue }; return 1", "2:11")]
    [InlineData("try { return 1 } catch { throw\nreturn 5 }", "2:26")]
    [InlineData("throw throw FormatException()", "2:1")]
    [InlineData("throw throw return 5", "2:7")]
    [InlineData("throw throw throw return 5", "2:13")]
    [InlineData("let x = throw throw throw FormatException()", "2:15")]
    [InlineData("throw c ? throw FormatException() : return 1", "2:1")]
    [InlineData("return throw return 5", "2:8")]
    [InlineData("return s?.Length ?? throw return 5", "2:21")]
    [InlineData("return c ? 1 : throw throw FormatException()", "2:16")]
    [InlineData("return c ? throw return 5 : return 1", "2:12")]
    [InlineData("return when { c -> 1; else -> throw return 5 }", "2:31")]
    [InlineData("return 1 + throw return 5", "2:12")]
    [InlineData("return \"${throw return 5}\".Length", "2:11")]
    [InlineData("return Math.Max(1, throw return 5)", "2:20")]
    [InlineData("return (throw return 5).Length", "2:9")]
    [InlineData("Print(throw return 5)", "2:7")]
    [InlineData("let x = throw return 5", "2:9")]
    [InlineData("throw Environment.Exit(1)", "2:1")]
    [InlineData("let x: Int = throw throw FormatException()", "2:14")]
    [InlineData("let t = s ?? throw return 5; return t.Length + s.Length", "2:14")]
    [InlineData("s ?? throw throw FormatException(); return s.Length", "2:6")]
    [InlineData("let x: Int; if c { x = 1 } else { Print(throw return 5) }; return x", "2:41")]
    [InlineData("let x: Int; if c { x = 1 } else { Int.Parse(throw throw FormatException()) }; return x", "2:45")]
    [InlineData("while true { Print(throw break) }; return 1", "2:20")]
    [InlineData("try { return 1 } catch e: Exception { return c ? 1 : throw throw e }", "2:54")]
    public void OperandOfThrowOfTypeNothing_IsAnError(string statements, string position)
        => AssertErrorsIn(statements, $"SILK1027 {position}: 'throw' needs an exception");

    /// <summary>
    /// An operand on a later line that is a statement, or a value that is no exception, was meant to be the next statement.
    /// </summary>
    [Theory]
    [InlineData("throw\nPrint(1)", "2:1")]
    [InlineData("throw\nPrint(1)\nPrint(2)", "2:1")]
    [InlineData("throw\n5", "2:1")]
    [InlineData("throw\n\"a\"", "2:1")]
    [InlineData("throw\nnull", "2:1")]
    [InlineData("throw\ns", "2:1")]
    [InlineData("var n = 1\nthrow\nn++", "3:1")]
    [InlineData("throw\nif c {\nPrint(1)\n}", "2:1")]
    [InlineData("throw\nif c {\n1\n} else {\n2\n}", "2:1")]
    [InlineData("throw\nwhen {\nc -> Print(1)\nelse -> Print(2)\n}", "2:1")]
    [InlineData("throw\ntry {\nPrint(1)\n} finally {\nPrint(2)\n}", "2:1")]
    [InlineData("let x = s ?? throw\nPrint(1)\nreturn x.Length + s.Length", "2:14")]
    [InlineData("if c {\nthrow\nPrint(1)\n}\nreturn 1", "3:1")]
    [InlineData("throw\nthrow\n5", "3:1")]
    [InlineData("Print(s ?? throw\n5)\nreturn 1", "2:12")]
    public void StatementAfterAThrow_IsNoOperand(string statements, string position)
        => AssertErrorsIn(statements, $"SILK1027 {position}: 'throw' needs an exception");

    /// <summary>
    /// An operand that is meant to be thrown, or that has a mistake as a statement too, keeps its message on any line.
    /// </summary>
    [Theory]
    [InlineData("throw\nExcepton(\"a\")", "SILK2002 3:1: The function 'Excepton' does not exist")]
    [InlineData("throw\nFormatException", "SILK2064 3:1: 'FormatException' is a type and cannot be used as a value")]
    [InlineData("throw\nException(missing)", "SILK2001 3:11: The name 'missing' does not exist in the current context")]
    [InlineData("throw\nc ? 5 : FormatException()", "SILK2009 3:5: Cannot convert type 'Int' to 'Exception'")]
    [InlineData("let e = Exception().InnerException\nthrow\ne",
        "SILK2367 4:1: Only an exception can be thrown; type 'Exception?' does not convert to 'Exception'\n4:1: 'Exception?' may be null; use '??', '!!' or check for null first")]
    [InlineData("let e = Exception().InnerException\nthrow\ne ?? 5", "SILK2009 4:6: Cannot convert type 'Int' to 'Exception'")]
    [InlineData("throw\nif c {\n5\n} else {\nFormatException()\n}", "SILK2009 4:1: Cannot convert type 'Int' to 'Exception'")]
    [InlineData("let a: Any = 1\nthrow\na",
        "SILK2367 4:1: Only an exception can be thrown; type 'Any' does not convert to 'Exception'\n4:1: use 'as Exception' to convert it")]
    public void MistakeInAnOperandOnALaterLine_KeepsItsMessage(string statements, params string[] expected) => AssertErrorsIn(statements, expected);

    /// <summary>
    /// Mistakes beside the missing exception are reported too, also one in a function whose type is first inferred there. The statement
    /// after the <c>throw</c> can't be reached, so a variable in it need not be assigned.
    /// </summary>
    [Fact]
    public void MistakeBesideAThrowWithoutAnException_IsReported()
    {
        AssertErrors("func F() {\nthrow\nG()\n}\nfunc G() = if true {\nPrint(missing)\n}\nfunc Main() { }",
            "SILK1027 2:1: 'throw' needs an exception", "SILK2001 6:7: The name 'missing' does not exist in the current context");
        AssertErrorsIn("throw\nPrint(missing)", "SILK1027 2:1: 'throw' needs an exception", "SILK2001 3:7: The name 'missing' does not exist in the current context");
        AssertErrorsIn("let n: Int\nthrow\nPrint(n)", "SILK1027 3:1: 'throw' needs an exception");
        AssertErrorsIn("let n: Int\nif c {\nthrow\nPrint(1)\n}\nreturn n", "SILK1027 4:1: 'throw' needs an exception", "SILK2030 7:8: Variable 'n' must be assigned before it is used");
    }

    /// <summary>
    /// No code is reported as unreachable after a <c>throw</c> without an exception, nor is a body behind a condition that has one or that
    /// comes after it.
    /// </summary>
    [Theory]
    [InlineData("throw\nif Fail() {\nPrint(1)\n}\nPrint(2)", "2:1")]
    [InlineData("throw\nPrint(1)\nif Fail() {\nPrint(2)\n}\nPrint(3)", "2:1")]
    [InlineData("throw\nwhen {\nFail() -> Print(1)\nelse -> Print(2)\n}", "2:1")]
    [InlineData("throw\nif Fail() {\nreturn 1\n} else {\nreturn 2\n}", "2:1")]
    [InlineData("if Same(throw throw Exception()) {\nPrint(1)\n}\nPrint(2)", "2:9")]
    [InlineData("while Same(throw return 1) {\nPrint(1)\n}\nPrint(2)", "2:12")]
    [InlineData("when Same(throw return 1) {\ntrue -> Print(1)\nfalse -> Print(2)\n}\nPrint(3)", "2:11")]
    [InlineData("if Both(throw return 1, Fail()) {\nPrint(1)\n}\nPrint(2)", "2:9")]
    public void ThrowWithoutAnException_CausesNoWarningAboutABody(string statements, string position) => AssertErrors($$"""
        func F(c: Bool): Int {
        {{statements}}
        }
        func Fail(): Nothing {
            throw Exception()
        }
        func Same(b: Bool): Bool = b
        func Both(a: Bool, b: Bool): Bool = a && b
        func Main() { }
        """, $"SILK1027 {position}: 'throw' needs an exception");

    /// <summary>
    /// A misspelled call in the operand, or in the statement after the <c>throw</c>, is a mistake of its own and the only other error.
    /// </summary>
    [Theory]
    [InlineData("throw Fial(1)", "SILK2002 5:7: The function 'Fial' does not exist")]
    [InlineData("throw\nFial(1)", "SILK2002 6:1: The function 'Fial' does not exist")]
    [InlineData("throw FormatException(Fial(1))", "SILK2002 5:23: The function 'Fial' does not exist")]
    [InlineData("throw\nPrint(Fial(1))", "SILK1027 5:1: 'throw' needs an exception", "SILK2002 6:7: The function 'Fial' does not exist")]
    [InlineData("Fial(1)\nthrow\nPrint(1)", "SILK2002 5:1: The function 'Fial' does not exist", "SILK1027 6:1: 'throw' needs an exception")]
    public void MisspelledCallAtAThrow_IsOneError(string statements, params string[] expected)
        => AssertErrorsIn($"let x: Int\nif c {{\nx = 1 }} else {{\n{statements}\n}}\nreturn x", expected);

    /// <summary>
    /// A <c>throw</c> in the statement after another one has a mistake of its own. Where it is a branch of that statement, only it is
    /// reported, as in <c>throw throw 5</c>.
    /// </summary>
    [Theory]
    [InlineData("throw\nif c {\nthrow\nPrint(1)\n}", "2:1", "4:1")]
    [InlineData("throw\nif c {\nthrow\n5\n}", "2:1", "4:1")]
    [InlineData("throw\ntry {\nPrint(1)\n} catch {\nthrow\nif c {\nthrow\n5\n}\n}", "6:1", "8:1")]
    public void ThrowInTheStatementAfterAThrow_IsReportedAtItself(string statements, params string[] positions)
        => AssertErrorsIn(statements, [.. positions.Select(static position => $"SILK1027 {position}: 'throw' needs an exception")]);

    [Theory]
    [InlineData("throw\nException(\"a\")")]
    [InlineData("let x = s ?? throw\nException(\"a\")\nreturn x.Length")]
    [InlineData("throw\nif c {\nFormatException()\n} else {\nException()\n}")]
    public void ExceptionOnALaterLine_IsTheOperand(string statements) => AssertErrorsIn(statements);

    /// <summary>
    /// The statement after a <c>throw</c> that a local's value ends in may use the local, also one that shadows a property.
    /// </summary>
    [Theory]
    [InlineData("let x = s ?? throw\nreturn x.Length", "2:14")]
    [InlineData("var x = s ?? throw\nreturn x.Length", "2:14")]
    [InlineData("let x: String = s ?? throw\nreturn x.Length", "2:22")]
    [InlineData("let n = c ? 1 : throw\nreturn n", "2:17")]
    [InlineData("let e = throw\nreturn e", "2:9")]
    [InlineData("let x = s ?? throw\nPrint(x)\nreturn x.Length", "2:14")]
    [InlineData("let x = s ?? throw\nPrint(\"${x}\")\nreturn x.Length", "2:14")]
    [InlineData("let x = s ?? throw\nx.Trim()\nreturn x.Length", "2:14")]
    [InlineData("var n = c ? 1 : throw\nn++\nreturn n", "2:17")]
    [InlineData("let x = s ?? throw\nthrow Exception(x)", "2:14")]
    [InlineData("let x = s ?? throw\nFail(x)", "2:14")]
    [InlineData("let x = s ?? throw\nif c {\nPrint(x)\n}\nreturn x.Length", "2:14")]
    [InlineData("let x = s ?? throw\nif c {\nlet y = s ?? throw\nPrint(x + y)\n}\nreturn 1", "2:14", "4:14")]
    [InlineData("let x = s ?? throw\nthrow\nPrint(x)\nreturn 1", "3:1")]
    [InlineData("let x = s ?? throw\nif x.Length > 1 {\nreturn 1\n} else {\nreturn x.Length\n}", "2:14")]
    [InlineData("let x: String = s ?? throw\nif c {\nreturn x.Length\n} else {\nreturn 2\n}", "2:22")]
    [InlineData("let x = s ?? throw\nwhen x {\n\"a\" -> return 1\nelse -> return 2\n}", "2:14")]
    [InlineData("let x = s ?? throw\nwhen {\nx == \"a\" -> return 1\nelse -> return 2\n}", "2:14")]
    [InlineData("let x = s ?? throw\ntry {\nreturn x.Length\n} catch e: Exception {\nreturn 2\n}", "2:14")]
    [InlineData("if s == null {\nlet x = s ?? throw\nif c {\nreturn x.Length\n} else {\nreturn 2\n}\n}\nreturn s.Length", "3:14")]
    [InlineData("let x: String? = throw\nif x == null {\nreturn 1\n}\nreturn x.Length", "2:18")]
    [InlineData("let x: Any = throw\nif !(x is String) {\nreturn 1\n}\nreturn x.Length", "2:14")]
    [InlineData("let name = name ?? throw\nreturn name.Length", "2:20")]
    [InlineData("let name = name ?? throw\nPrint(name.Length)\nreturn 1", "2:20")]
    [InlineData("let name = name ?? throw\nname.Trim()\nreturn 1", "2:20")]
    public void StatementAfterAThrowInTheValueOfALocal_MayUseTheLocal(string statements, params string[] positions)
        => AssertErrorsInMethod(statements, [.. positions.Select(static position => $"SILK1027 {position}: 'throw' needs an exception")]);

    /// <summary>
    /// It is not known whether the next statement completes, because it calls a function that may never return, tests a value of an unknown
    /// type or has another such <c>throw</c>. So nothing is reported about what a path after it needs.
    /// </summary>
    [Theory]
    [InlineData("let x = s ?? throw\nif c {\nFail(x)\n} else {\nreturn 1\n}", "2:14")]
    [InlineData("let x = s ?? throw\nif c {\nself.Fail(x)\n} else {\nreturn 1\n}", "2:14")]
    [InlineData("let x = s ?? throw\nif x.Length == 1 {\nFail(x)\n} else {\nFail(\"a\")\n}", "2:14")]
    [InlineData("let x = s ?? throw\nwhen x {\n\"a\" -> return 1\nelse -> Fail(x)\n}", "2:14")]
    [InlineData("let x = c ? true : throw\nwhen x {\ntrue -> return 1\nfalse -> return 2\n}", "2:20")]
    [InlineData("let x = s ?? throw\ntry {\nreturn x.Length\n} catch e: Exception {\nFail(x)\n}", "2:14")]
    [InlineData("let x = s ?? throw\nif c {\nlet y = s ?? throw\nreturn y.Length\n} else {\nreturn x.Length\n}", "2:14", "4:14")]
    [InlineData("if s == null {\nlet x = s ?? throw\nif c {\nFail(x)\n} else {\nreturn 1\n}\n}\nreturn s.Length", "3:14")]
    public void StatementAfterAThrow_ThatMayComplete_NeedsNothingElse(string statements, params string[] positions)
        => AssertErrorsInMethod(statements, [.. positions.Select(static position => $"SILK1027 {position}: 'throw' needs an exception")]);

    /// <summary>
    /// A complete <c>throw</c> would never get to a <c>break</c> or <c>continue</c> in the next statement, so nothing is reported about the
    /// code after the loop.
    /// </summary>
    [Theory]
    [InlineData("while true {\nthrow\nbreak\n}", "3:1")]
    [InlineData("while true {\nif c {\nthrow\nbreak\n}\n}", "4:1")]
    [InlineData("while true {\nthrow\nif c {\nbreak\n}\n}", "3:1")]
    [InlineData("do {\nthrow\nif c {\nbreak\n}\n} while true", "3:1")]
    [InlineData("while true {\nthrow\nwhen {\nc -> break\nelse -> Print(1)\n}\n}", "3:1")]
    [InlineData("while true {\nthrow\ntry {\nbreak\n} finally {\nPrint(1)\n}\n}", "3:1")]
    [InlineData("while true {\nlet x: String = throw\nif x == \"a\" {\nbreak\n}\n}", "3:17")]
    [InlineData("while true {\nthrow\nif c {\ncontinue\n}\n}", "3:1")]
    [InlineData("while true {\nthrow\nif c {\nthrow\nbreak\n}\n}", "3:1", "5:1")]
    [InlineData("while true {\nthrow\nif c {\nwhile true {\nthrow\nbreak\n}\n}\n}", "3:1", "6:1")]
    public void JumpInTheStatementAfterAThrow_DoesNotLeaveTheLoopAroundIt(string statements, params string[] positions)
        => AssertErrorsInMethod(statements, [.. positions.Select(static position => $"SILK1027 {position}: 'throw' needs an exception")]);

    /// <summary>
    /// A mistake about a local that the next statement declares or assigns is there whatever comes before the statement.
    /// </summary>
    [Theory]
    [InlineData("throw\nif c {\nlet z: Int\nPrint(z)\n}", "2:1", "SILK2030 5:7: Variable 'z' must be assigned before it is used")]
    [InlineData("let y: Int\ns ?? throw\nif c {\ny = 1\ny = 2\n}\nreturn 1", "3:6", "SILK2031 6:1: Cannot assign to 'y' because it is declared with 'let' and may already have been assigned")]
    public void MistakeAboutALocalInTheStatementAfterAThrow_IsReported(string statements, string position, string expected)
        => AssertErrorsInMethod(statements, $"SILK1027 {position}: 'throw' needs an exception", expected);

    /// <summary>
    /// The next statement completes on some path, so a missing <c>return</c> or value after it is a mistake of its own.
    /// </summary>
    [Theory]
    [InlineData("let x = s ?? throw\nPrint(1)", "2:14")]
    [InlineData("let x = s ?? throw\nPrint(x)", "2:14")]
    [InlineData("s ?? throw\nPrint(1)", "2:6")]
    [InlineData("c || throw\nPrint(1)", "2:6")]
    [InlineData("let x = s ?? throw\nif c {\nreturn x.Length\n}", "2:14")]
    [InlineData("s ?? throw\nif c {\nreturn 1\n}", "2:6")]
    [InlineData("let x = s ?? throw\nself.Same(x)", "2:14")]
    [InlineData("s ?? throw\nif c {\nwhile true {\nbreak\n}\n} else {\nreturn 1\n}", "2:6")]
    [InlineData("let x = s ?? throw\nif c {\nFail(x)\n}", "2:14")]
    public void StatementAfterAThrow_ThatCompletes_NeedsAReturn(string statements, string position)
        => AssertErrorsInMethod(statements, $"SILK1027 {position}: 'throw' needs an exception", "SILK2010 1:42: Function 'C.F' must return a value of type 'Int'");

    /// <inheritdoc cref="StatementAfterAThrow_ThatCompletes_NeedsAReturn"/>
    [Theory]
    [InlineData("s ?? throw\nPrint(1)\nreturn y", "3:6", "5:8")]
    [InlineData("let x = s ?? throw\nPrint(x)\nreturn y", "3:14", "5:8")]
    [InlineData("let x = s ?? throw\nif c {\ny = x.Length\n}\nreturn y", "3:14", "7:8")]
    public void StatementAfterAThrow_ThatCompletes_AssignsNothingElse(string statements, string position, string read)
        => AssertErrorsInMethod($"let y: Int\n{statements}",
            $"SILK1027 {position}: 'throw' needs an exception", $"SILK2030 {read}: Variable 'y' must be assigned before it is used");

    /// <summary>
    /// Another mistake in that statement is reported too, and the local is still unknown in its own value.
    /// </summary>
    [Theory]
    [InlineData("let x = s ?? throw\nreturn x.Length + missing",
        "SILK1027 2:14: 'throw' needs an exception", "SILK2001 3:19: The name 'missing' does not exist in the current context")]
    [InlineData("let x: String = s ?? throw\nreturn x.Lenght",
        "SILK1027 2:22: 'throw' needs an exception", "SILK2065 3:10: The type 'String' has no member named 'Lenght'")]
    [InlineData("let x = s ?? throw\nPritn(x)\nreturn 1", "SILK2002 3:1: The function 'Pritn' does not exist")]
    [InlineData("let x = s ?? throw\nException(x)\nreturn 1", "SILK2001 3:11: The name 'x' does not exist in the current context")]
    [InlineData("let x: String = s ?? throw\nException(x)\nreturn 1", "SILK2001 3:11: The name 'x' does not exist in the current context")]
    [InlineData("let x = s ?? throw\nMake(x)\nreturn 1", "SILK2001 3:6: The name 'x' does not exist in the current context")]
    [InlineData("let x = s ?? throw\nself.Make(x)\nreturn 1", "SILK2001 3:11: The name 'x' does not exist in the current context")]
    [InlineData("let x = s ?? throw\nSystem.FormatException(x)\nreturn 1", "SILK2001 3:24: The name 'x' does not exist in the current context")]
    [InlineData("let x = s ?? throw\nMake(x)!!\nreturn 1", "SILK2001 3:6: The name 'x' does not exist in the current context")]
    [InlineData("let x = s ?? throw\nFind(x) ?? Exception()\nreturn 1", "SILK2001 3:6: The name 'x' does not exist in the current context")]
    [InlineData("let x = s ?? throw\nx ?? Exception()\nreturn 1", "SILK2001 3:1: The name 'x' does not exist in the current context")]
    [InlineData("let e = Exception()\nlet x = s ?? throw\nx ?? e\nreturn 1", "SILK2001 4:1: The name 'x' does not exist in the current context")]
    [InlineData("let x = s ?? throw\nMake(x) as Exception\nreturn 1", "SILK2001 3:6: The name 'x' does not exist in the current context")]
    [InlineData("let x = s ?? throw\nx as Exception\nreturn 1", "SILK2001 3:1: The name 'x' does not exist in the current context")]
    [InlineData("let x = s ?? throw\nx as String\nreturn 1", "SILK1027 2:14: 'throw' needs an exception")]
    [InlineData("let x = s ?? throw\nx ?? \"a\"\nreturn 1", "SILK1027 2:14: 'throw' needs an exception")]
    [InlineData("let x = s ?? throw\nself.Same(x)\nreturn 1", "SILK1027 2:14: 'throw' needs an exception")]
    [InlineData("s ?? throw\nFail(1)", "SILK2007 3:6: Argument for parameter 'text' of 'C.Fail': cannot convert type 'Int' to 'String'\n3:6: use a template to convert it, as in '\"${1}\"'")]
    [InlineData("s ?? throw Fail(1)", "SILK2007 2:17: Argument for parameter 'text' of 'C.Fail': cannot convert type 'Int' to 'String'\n2:17: use a template to convert it, as in '\"${1}\"'")]
    [InlineData("let x = s ?? throw Exception(x)\nreturn 1", "SILK2001 2:30: The name 'x' does not exist in the current context")]
    [InlineData("let x = if c {\n1\n} else {\nthrow\nPrint(x)\n}\nreturn 1",
        "SILK1027 5:1: 'throw' needs an exception", "SILK2001 6:7: The name 'x' does not exist in the current context")]
    [InlineData("let x = Same(c ? 1 : throw\nx)\nreturn 1", "SILK2001 3:1: The name 'x' does not exist in the current context")]
    public void MistakeBesideAThrowInTheValueOfALocal_IsReported(string statements, params string[] expected) => AssertErrorsInMethod(statements, expected);

    /// <summary>
    /// A local that shadows a property has the property in its own value, so an exception made from that stays the operand.
    /// </summary>
    [Fact]
    public void ExceptionMadeFromAShadowedProperty_IsTheOperand()
        => AssertErrorsInMethod("let name = s ?? throw\nException(name ?? \"\")\nreturn name.Length");

    private static void AssertErrorsInMethod(string statements, params string[] expected) => AssertErrors($$"""
        class C { let name: String? = null; func F(s: String?, c: Bool): Int {
        {{statements}}
        }
        func Fail(text: String): Nothing {
            throw Exception(text)
        }
        func Make(text: String): Exception = Exception(text)
        func Find(text: String): Exception? = null
        func Same(n: Int): Int = n
        }
        func Main() { }
        """, expected);

    /// <summary>
    /// The operand was meant to be the next statement, which would have ended the path, so nothing is reported about the code after it.
    /// </summary>
    [Theory]
    [InlineData("let x = s ?? throw\nreturn 5", "2:14")]
    [InlineData("let x = s?.Length ?? throw\nreturn 5", "2:22")]
    [InlineData("let x = s != null ? s.Length : throw\nreturn 5", "2:32")]
    [InlineData("s ?? throw\nreturn 5", "2:6")]
    [InlineData("s ?? throw return 5", "2:6")]
    [InlineData("Print(Math.Max(1, s?.Length ?? throw\nreturn 5))", "2:32")]
    [InlineData("let x = s ?? throw\nif c { return 1 } else { return 2 }", "2:14")]
    [InlineData("let x = s ?? throw\nthrow FormatException()", "2:14")]
    [InlineData("while true { let x = s ?? throw\nbreak }; return 1", "2:27")]
    [InlineData("let x: Int; if c { x = 1 } else { let y = s ?? throw\nreturn 5 }; return x", "2:48")]
    [InlineData("if s == null { let y = c ? 1 : throw\nreturn 5 }; return s.Length", "2:32")]
    [InlineData("try { return 1 } catch { let x = s ?? throw\nreturn 5 }", "2:39")]
    public void StatementLostToAThrow_CausesNoOtherError(string statements, string position)
        => AssertErrorsIn(statements, $"SILK1027 {position}: 'throw' needs an exception");

    /// <summary>
    /// What is known on other paths, and in other functions, is as it would be without the <c>throw</c>.
    /// </summary>
    [Fact]
    public void SmartCastOnAnotherPath_IsCheckedBesideALostStatement()
    {
        AssertErrorsIn("if c { let x = s ?? throw\nreturn 5 }\nreturn s.Length", "SILK1027 2:21: 'throw' needs an exception", MayBeNull("4:10"));
        AssertErrors("""
            func Main() { }
            func Shown(s: String?): Int = s?.Length ?? throw return 5
            func F(s: String?): Int {
                if s == null {
                    Print(1)
                }
                return s.Length
            }
            """, "SILK1027 2:44: 'throw' needs an exception", MayBeNull("7:14"));
    }

    /// <summary>
    /// The type of a function can be inferred while a statement of another one is bound, whose path goes on as usual.
    /// </summary>
    [Theory]
    [InlineData("func J(c: Bool) = (throw throw Exception()) ? 1 : 2", 20)]
    [InlineData("func J(c: Bool, n: Int = throw throw Exception()) = 1", 26)]
    public void LostStatementInAnInferredFunction_ChangesNothingInItsCaller(string callee, int column)
    {
        const string Caller = """
            func K(s: String?, c: Bool) = if c {
                if s == null {
                    Print(J(true))
                }
                s.Length
            } else {
                0
            }
            """;

        AssertErrors($"{Caller}\n{callee}\nfunc Main() {{ }}", MayBeNull("5:7"), $"SILK1027 9:{column}: 'throw' needs an exception");
        AssertErrors($"{callee}\n{Caller}\nfunc Main() {{ }}", $"SILK1027 1:{column}: 'throw' needs an exception", MayBeNull("6:7"));
    }

    /// <summary>
    /// Only the path of the lost statement is unknown.
    /// </summary>
    [Theory]
    [InlineData("if c { throw\nreturn 5 }", "2:8")]
    [InlineData("if c { let x = s ?? throw\nreturn 5 }", "2:21")]
    [InlineData("while c { let x = s ?? throw\nreturn 5 }", "2:24")]
    public void MissingReturnOnAnotherPath_IsReportedBesideALostStatement(string statements, string position)
        => AssertErrorsIn(statements, "SILK2010 1:6: Function 'F' must return a value of type 'Int'", $"SILK1027 {position}: 'throw' needs an exception");

    [Theory]
    [InlineData("throw throw 5", "SILK1027 2:1: 'throw' needs an exception",
        "SILK2367 2:13: Only an exception can be thrown; type 'Int' does not convert to 'Exception'")]
    [InlineData("throw throw missing", "SILK1027 2:1: 'throw' needs an exception", "SILK2001 2:13: The name 'missing' does not exist in the current context")]
    public void OperandOfAnInnerThrow_IsAnErrorOfItsOwn(string statements, params string[] expected) => AssertErrorsIn(statements, expected);

    [Theory]
    [InlineData("func F() = throw throw FormatException()\nfunc Main() { let x = F() }", "1:12")]
    [InlineData("class A { let P = throw throw FormatException() }\nfunc Main() { Print(A().P) }", "1:19")]
    [InlineData("func Main() = throw throw FormatException()", "1:15")]
    [InlineData("class A { init(n: Int) { }\ninit(s: String) { } }\nfunc Main() { A(throw throw FormatException()) }", "3:17")]
    public void OperandOfThrowOfTypeNothing_GivesNoType(string source, string position)
        => AssertErrors(source, $"SILK1027 {position}: 'throw' needs an exception");

    [Theory]
    [InlineData("throw e", true)]
    [InlineData("throw (e)", true)]
    [InlineData("if e is FormatException { throw e }", true)]
    [InlineData("try { Print(1) } catch f: Exception { throw e }", true)]
    [InlineData("let n = c ? 1 : throw e", true)]
    [InlineData("Print(e.InnerException?.Message ?? throw e)", true)]
    [InlineData("throw e.InnerException!!", false)]
    [InlineData("throw c ? e : FormatException()", false)]
    [InlineData("let e = FormatException(); throw e", false)]
    public void Throw_KnowsTheCatchVariable(string statements, bool isCaught)
    {
        var program = AssertNoDiagnostics($"func Main() {{ let c = 1 > 2; try {{ Print(c) }} catch e: Exception {{ {statements} }} }}");
        var finder = new ThrowFinder();
        finder.Visit(MainOf(program).Block);

        Assert.NotNull(finder.Found);
        Assert.Equal(isCaught ? "e" : null, finder.Found.CaughtVariable?.Name);
    }

    private sealed class ThrowFinder : BoundTreeWalker
    {
        public BoundThrowExpression? Found { get; private set; }

        protected internal override object? VisitThrowExpression(BoundThrowExpression node)
        {
            Found = node;
            return base.VisitThrowExpression(node);
        }
    }

    /// <summary>
    /// A <c>catch</c> can never run after one of the same type or a base class of it (rule 6.21.6). The warning names the first
    /// of those.
    /// </summary>
    [Theory]
    [InlineData("catch a: Exception { } catch b: FormatException { }", "2:41 Exception")]
    [InlineData("catch a: FormatException { } catch b: System.FormatException { } catch c: Exception { }", "2:47 FormatException")]
    [InlineData("catch a: ArgumentException { } catch b: ArgumentNullException { } catch c: ArgumentNullException { }",
        "2:49 ArgumentException", "2:84 ArgumentException")]
    [InlineData("catch { } catch { }", "2:19 Exception")]
    [InlineData("catch { } catch e: Exception { } catch { }", "2:28 Exception", "2:42 Exception")]
    [InlineData("catch a: Outer { } catch b: Inner { } catch c: Exception { }", "2:37 Outer")]
    [InlineData("catch a: Inner { } catch b: Outer { } catch c: ArgumentException { } catch d: FormatException { } catch { }")]
    public void CatchThatCanNeverRun_IsAWarning(string catches, params string[] expected)
    {
        var (_, diagnostics, text) = Analyze($$"""
            func F() {
            try { } {{catches}}
            }
            open class Outer : Exception()
            class Inner : Outer()
            func Main() { }
            """);

        Assert.All(diagnostics, static diagnostic => Assert.Equal(("SILK2371", DiagnosticSeverity.Warning), (diagnostic.Descriptor.Id, diagnostic.Severity)));
        Assert.Equal(
            expected.Select(static warning => warning.Split(' ')).Select(static warning => $"{warning[0]} This 'catch' can never run because an earlier 'catch' handles '{warning[1]}'"),
            diagnostics.Select(diagnostic =>
            {
                var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
                return $"{line}:{column} {diagnostic.Message}";
            }));
    }

    /// <summary>
    /// The parser reports a <c>catch</c> or <c>finally</c> that is misspelled or not right after its <c>try</c>, so nothing is reported at the
    /// <c>try</c>, and the code after it may run.
    /// </summary>
    [Theory]
    [InlineData("try { Print(1) } cacth e: Exception { Print(2) }")]
    [InlineData("try { Print(1) } cacth Exception { Print(2) }")]
    [InlineData("try { Print(1) } cacth { Print(2) }")]
    [InlineData("try { Print(1) } finaly { Print(2) }")]
    [InlineData("try { Print(1) }\ncacth e: Exception { Print(2) }")]
    [InlineData("try { Print(1) }\ncacth { Print(2) }\nfinally { Print(3) }")]
    [InlineData("try { return } cacth { Print(2) }\nPrint(3)")]
    [InlineData("try { Print(1) }; catch { Print(2) }")]
    [InlineData("try { Print(1) }\n;\ncatch e: FormatException { Print(2) }\ncatch { Print(3) }\nfinally { Print(4) }")]
    [InlineData("try { Print(1) }\nPrint(2)\ncatch { Print(3) }")]
    [InlineData("try { Print(1) } Print(2) catch { Print(3) }")]
    [InlineData("try { return }\nPrint(2)\nfinally { Print(3) }")]
    [InlineData("var x = 1\nx = try { 1 } cacth { 2 }")]
    [InlineData("var x = 1\nx = try { 1 }; catch { 2 }")]
    [InlineData("let x = try { 1 }\ncacth { 2 }")]
    [InlineData("try { return } cacth { Print(1) }\nif Fail() { Print(2) }\nPrint(3)")]
    [InlineData("try { return }; catch { Print(1) }\nwhile Fail() { Print(2) }")]
    public void MisplacedHandler_IsReportedOnlyByTheParser(string statements)
        => AssertSyntaxErrors(1, $"func Main() {{\n{statements}\n}}\nfunc Fail(): Nothing {{\nthrow Exception()\n}}");

    /// <summary>
    /// A misspelled call before a broken <c>catch</c> is the only other error.
    /// </summary>
    [Theory]
    [InlineData("try {\nFial(1)\n} cacth e: Exception {\nPrint(1)\n}", 3)]
    [InlineData("try {\nreturn 1\n}\nFial(1)\ncatch {\nPrint(1)\n}", 5)]
    [InlineData("let x: Int\ntry {\nx = 1\n} cacth {\nPrint(1)\n}\nFial(1)\nreturn x", 8)]
    [InlineData("Fial(1)\ntry {\nPrint(1)\n}\ncacth {\nPrint(2)\n}", 2)]
    public void MisspelledCallBesideAMisplacedHandler_IsOneError(string statements, int line)
    {
        var source = $"func F(): Int {{\n{statements}\n}}\nfunc Main() {{ }}";
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics);

        Assert.Equal("The function 'Fial' does not exist", diagnostic.Message);
        Assert.Equal((line, 1), SourceText.From(source).GetLineAndColumn(diagnostic.Span.Start));
    }

    /// <summary>
    /// The missing <c>catch</c> of a <c>try</c> in a condition may complete, so the body behind it is not reported as unreachable.
    /// </summary>
    [Theory]
    [InlineData("if (try { return }) { Print(1) }\nPrint(2)", 5)]
    [InlineData("while (try { return }) { Print(1) }\nPrint(2)", 8)]
    public void TryWithoutHandlerInACondition_CausesNoWarning(string statements, int column)
        => AssertErrors($"func Main() {{\n{statements}\n}}", $"SILK2368 2:{column}: 'try' must be followed by a 'catch' or 'finally' block");

    /// <summary>
    /// A <c>try</c> without anything that may be meant as its <c>catch</c> or <c>finally</c> is reported beside a mistake in another place.
    /// </summary>
    [Theory]
    [InlineData("try { try { Print(1) } } cacth { Print(2) }", 7)]
    [InlineData("try { Print(1) }\nPrint(2)\ncacth { Print(3) }", 1)]
    [InlineData("try { Print(1) } Print(2)", 1)]
    [InlineData("try { Print(1) }\ntry { Print(2) } cacth { Print(3) }", 1)]
    [InlineData("try { Print(1) }\nlet x = ;", 1)]
    [InlineData("try { Print(1) } Print(2) try { Print(3) } catch { }", 1)]
    [InlineData("try { Print(1) }\nval x: Int = 5", 1)]
    [InlineData("try { Print(1) }\nval x: Int = if true { 1 } else { 2 }", 1)]
    [InlineData("try { Print(1) }\ntry { Print(2) } catch { }; finally { Print(3) }", 1)]
    public void TryWithoutHandler_IsReportedBesideASyntaxError(string statements, int column)
    {
        var source = $"func Main() {{\n{statements}\n}}";
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics);

        Assert.Equal("'try' must be followed by a 'catch' or 'finally' block", diagnostic.Message);
        Assert.Equal((2, column), SourceText.From(source).GetLineAndColumn(diagnostic.Span.Start));
    }

    /// <summary>
    /// No warning is given for a <c>catch</c> of an unknown type, or where only an unknown base class decides whether an earlier one
    /// handles its exceptions.
    /// </summary>
    [Theory]
    [InlineData("catch a: Missing { } catch b: Missing { }", "SILK2014 2:18: The type 'Missing' could not be found", "SILK2014 2:39: The type 'Missing' could not be found")]
    [InlineData("catch a: Int { } catch b: Exception { }",
        "SILK2369 2:18: The type of a 'catch' must be 'Exception' or a class derived from it, not 'Int'")]
    [InlineData("catch a: Exception { } catch b: Broken { }")]
    public void CatchOfAnUnknownType_IsNoWarning(string catches, params string[] expected)
        => AssertErrors($"func Main() {{\ntry {{ }} {catches}\n}}\nclass Broken : Unknown()", [.. expected, "SILK2014 4:16: The type 'Unknown' could not be found"]);

    [Fact]
    public void SameTypeTwice_IsAWarningAlsoWithAnUnknownBaseClass()
    {
        var (_, diagnostics, _) = Analyze("""
            func Main() {
                try { } catch a: Broken { } catch b: Broken { }
            }
            class Broken : Unknown()
            """);

        Assert.Equal(["SILK2014", "SILK2371"], diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The parser reports a <c>throw</c> without an operand. It still ends its path, so no <c>return</c> is missing.
    /// </summary>
    [Theory]
    [InlineData("throw")]
    [InlineData("try { return 1 } catch { throw }")]
    [InlineData("try { Print(1) } finally { throw }")]
    [InlineData("return throw")]
    [InlineData("throw\nwhile (return 1) { Print(1) }")]
    [InlineData("return c ? throw : 1")]
    [InlineData("let text = \"${throw}\"; return 1")]
    public void ThrowWithoutOperand_CausesNoOtherError(string statements)
        => AssertSyntaxErrors(1, $"func F(c: Bool): Int {{\n{statements}\n}}\nfunc Main() {{ }}");

    [Theory]
    [InlineData("let e = 1; try { return e } catch e: Exception { let e = 2; return e }")]
    [InlineData("try { return 1 } catch E: Exception { return E.Message.Length }")]
    [InlineData("try { return 1 } catch e: FormatException { return 2 } catch e: Exception { return e.HResult }")]
    public void CatchVariable_IsVisibleInItsBlockOnly(string statements) => AssertErrorsIn(statements);

    [Theory]
    [InlineData("if s == null { return 1 }; try { return s.Length } catch { return s.Length }")]
    [InlineData("if s == null { return 1 }; try { Print(s) } catch { }; return s.Length")]
    [InlineData("while true { try { if s == null { break } } catch { continue }; return s.Length }; return 1")]
    [InlineData("if s == null { return 1 }; try { Print(1) } finally { Print(s.Length) }; return s.Length")]
    [InlineData("if s == null { try { return 1 } finally { } }; return s.Length")]
    [InlineData("try { if s == null { return 1 } } catch { return 1 } finally { }; return s.Length")]
    [InlineData("while true { try { if s != null { break } } finally { Print(1) } }; return s.Length")]
    [InlineData("while true { try { if c { break } } finally { Print(s!!) } }; return s.Length")]
    [InlineData("let t = s ?? throw FormatException(); try { Print(t) } finally { Print(s.Length) }; return s.Length")]
    [InlineData("try { s ?? throw FormatException() } finally { Print(1) }; return s.Length")]
    [InlineData("let t = try { s!! } finally { }; return t.Length + s.Length")]
    [InlineData("let n = try { if s == null { return 0 }; 1 } catch { throw FormatException() }; return s.Length + n")]
    [InlineData("let n = try { s!!.Length } catch { if s == null { return 0 }; 2 }; return s.Length + n")]
    [InlineData("let n = try { 1 } catch { 2 } finally { if s == null { throw FormatException() } }; return s.Length + n")]
    [InlineData("while true { let n = try { if s != null { break }; 1 } catch { 2 } }; return s.Length")]
    [InlineData("try { s ?? throw FormatException() } catch { return 1 }; return s.Length")]
    [InlineData("try { Print(1) } finally { s ?? throw FormatException() }; return s.Length")]
    [InlineData("s ?? throw FormatException(); return s.Length")]
    [InlineData("let n = s != null ? 1 : throw FormatException(); return s.Length")]
    [InlineData("if c && (s ?? throw FormatException()) == \"\" { return s.Length }; return 1")]
    [InlineData("try { Print(1) } catch e: Exception { if e is ArgumentException { return (e.ParamName ?? \"\").Length } }; return 1")]
    public void SmartCast_HoldsWhereItIsCertain(string statements) => AssertErrorsIn(statements);

    [Theory]
    [InlineData("try { if s == null { return 1 }; Print(s) } catch { return s.Length }; return 1", "2:62")]
    [InlineData("try { Print(s!!) } catch { }; return s.Length", "2:40")]
    [InlineData("try { Print(1) } catch { if s == null { return 1 } }; return s.Length", "2:64")]
    [InlineData("try { if s == null { return 1 } } finally { Print(s.Length) }; return 1", "2:53")]
    [InlineData("try { Print(1) } catch { if s == null { return 1 } } finally { Print(s.Length) }; return 1", "2:72")]
    [InlineData("try { Print(s!!) } catch { Print(1) } finally { Print(2) }; return s.Length", "2:70")]
    [InlineData("while true { try { break } finally { if s != null { Print(1) } } }; return s.Length", "2:78")]
    [InlineData("while true { try { if s == null { throw FormatException() } } catch { break }; return s.Length }; return s.Length", "2:108")]
    [InlineData("try { s ?? throw FormatException() } catch { Print(1) }; return s.Length", "2:67")]
    [InlineData("try { s ?? throw FormatException() } finally { Print(s.Length) }; return 1", "2:56")]
    [InlineData("let t = c ? \"\" : s ?? throw FormatException(); return s.Length", "2:57")]
    [InlineData("let n = try { s!!.Length } catch { 2 }; return s.Length", "2:50")]
    [InlineData("let n = try { if s == null { return 0 }; 1 } catch { s.Length }; return n", "2:56")]
    [InlineData("let n = try { s!!.Length } finally { Print(s.Length) }; return n", "2:46")]
    [InlineData("let t = try { s } catch { null }; return t.Length", "2:44")]
    [InlineData("let t = try { s!! } catch { s }; return t.Length", "2:43")]
    [InlineData("while true { let n = try { if c { break }; s!!.Length } catch { continue } }; return s.Length", "2:88")]
    [InlineData("let n = c || (s ?? throw FormatException()) == \"\"; return s.Length", "2:61")]
    public void SmartCastMadeInOneBlock_DoesNotHoldInAnother(string statements, string position) => AssertErrorsIn(statements, MayBeNull(position));

    /// <summary>
    /// The <c>try</c> and <c>catch</c> blocks unify as the branches of an <c>if</c> do (rules 5.20 and 5.9.2), and a <c>finally</c> block
    /// makes no difference.
    /// </summary>
    [Theory]
    [InlineData("try { 1 } catch { 2 }", "Int")]
    [InlineData("try { 1 } finally { \"a\" }", "Int")]
    [InlineData("try { 1 } catch { 2L }", "Long")]
    [InlineData("try { 2L } catch e: FormatException { 1 } catch { i }", "Long")]
    [InlineData("try { 1 } catch { b }", "Int16")]
    [InlineData("try { c ? 1 : 2 } catch { b }", "Int16")]
    [InlineData("if c { try { 1 } catch { 2 } } else { b }", "Int16")]
    [InlineData("when { c -> b; else -> try { 1 } catch { try { 2 } finally { } } }", "Int16")]
    [InlineData("try { 1 } catch { null }", "Int?")]
    [InlineData("try { \"a\" } catch { null }", "String?")]
    [InlineData("try { b } catch { throw FormatException() }", "Int16")]
    [InlineData("try { return } catch { b }", "Int16")]
    [InlineData("try { FormatException() } catch e: Exception { e }", "Exception")]
    [InlineData("try { d } catch { DayOfWeek.Friday }", "DayOfWeek")]
    public void Try_HasTheCommonTypeOfItsBlocks(string value, string type)
    {
        var program = AssertNoDiagnostics($"func F(b: Int16, c: Bool, d: DayOfWeek, i: Int) {{ let x = {value} }}\nfunc Main() {{ }}");
        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(program.Functions.Single(static function => function.Symbol.Name == "F").Body!.Statements));
        Assert.Equal(type, declaration.Variable.Type.Name);
        Assert.Equal(type, declaration.Initializer!.Type.Name);
    }

    /// <summary>
    /// The expected type reaches every block, and so does the choice of an overload (rules 5.9.2 and 4.17.2).
    /// </summary>
    [Theory]
    [InlineData("let x: UInt8 = try { 1 } catch { 2 }; return 1")]
    [InlineData("let x: Double = try { i } catch { u }; return 1")]
    [InlineData("let x: Exception = try { FormatException() } catch { TimeoutException() }; return 1")]
    [InlineData("let x: DayOfWeek = try { .Monday } catch { .Friday }; return 1")]
    [InlineData("return Wide(try { i } catch { u })")]
    [InlineData("return Wide(try { return 1 } catch { 1 })")]
    [InlineData("return Put(try { 1 } catch { 2 }) + Put(try { \"a\" } catch { \"b\" }).Length")]
    [InlineData("return Put(c ? 1 : try { 1 } catch { 2 })")]
    [InlineData("return Any(try { i } catch { u })")]
    [InlineData("return Any(try { .Monday } catch { .Friday })")]
    [InlineData("throw try { FormatException() } catch { TimeoutException() }")]
    [InlineData("return (try { .Monday } catch { .Friday }) == DayOfWeek.Monday ? 1 : 2")]
    [InlineData("if up is Step { return (try { up } catch { up }).Up() }; return 1")]
    [InlineData("return up is Step && (try { up } catch { up }) === other ? 1 : 2")]
    [InlineData("try { 1 } catch { \"a\" }; return 1")]
    public void Try_TakesTheExpectedType(string statements)
        => AssertNoDiagnostics($$"""
            interface IUp { func Up(): Int }
            struct Step(var N: Int) : IUp { override mutating func Up(): Int { N += 1; return N } }
            func F(i: Int16, u: UInt16, c: Bool, up: IUp, other: IUp): Int { {{statements}} }
            func Wide(d: Double): Int = 1
            func Any(d: Double): Int = 1
            func Any(d: DayOfWeek): Int = 1
            func Put(x: UInt8): Int = 1
            func Put(x: String): String = x
            func Main() { }
            """);

    /// <summary>
    /// The errors are those of an <c>if</c> with these branches, where the <c>try</c> names itself.
    /// </summary>
    [Theory]
    [InlineData("let x = try { 1 } catch { \"a\" }; return 1", "SILK2034 2:9: The branches of 'try' have incompatible types 'Int' and 'String'")]
    [InlineData("let x = try { 1 } catch { 2 } catch e: FormatException { true }; return 1", "SILK2034 2:9: The branches of 'try' have incompatible types 'Int' and 'Bool'")]
    [InlineData("let x: Int = try { 1 } catch { \"a\" }; return 1", "SILK2009 2:32: Cannot convert type 'String' to 'Int'")]
    [InlineData("return try { \"a\" } finally { 1 }", "SILK2009 2:14: Cannot convert type 'String' to 'Int'")]
    [InlineData("let x = try { 1 } catch { Print(2) }; return 1", "SILK2016 2:27: An expression of type 'Unit' does not produce a value")]
    [InlineData("let x = try { 1 } catch { }; return 1", "SILK2016 2:25: An expression of type 'Unit' does not produce a value")]
    [InlineData("let x = try { throw FormatException() } catch { throw TimeoutException() }", "SILK2016 2:9: An expression of type 'Nothing' does not produce a value")]
    [InlineData("return Two(try { 1 } catch { \"a\" })", "SILK2034 2:12: The branches of 'try' have incompatible types 'Int' and 'String'")]
    [InlineData("throw try { 1 } catch { FormatException() }", "SILK2009 2:13: Cannot convert type 'Int' to 'Exception'")]
    [InlineData("return try { missing } catch { wrong } finally { other }",
        "SILK2001 2:14: The name 'missing' does not exist in the current context",
        "SILK2001 2:32: The name 'wrong' does not exist in the current context",
        "SILK2001 2:50: The name 'other' does not exist in the current context")]
    [InlineData("let x = try { null } catch { null }; return 1", "SILK2354 2:9: The type of 'x' cannot be inferred from 'null'; add a type annotation")]
    [InlineData("try { 1 } catch { 2 }", "SILK2010 1:6: Function 'F' must return a value of type 'Int'\n2:1: write 'return' here to return this value")]
    [InlineData("return (try { s } catch { null }) ? 1 : 2", "SILK2029 2:8: A condition must be of type 'Bool', not 'String?'\n2:9: compare it with 'null', as in '(try { s } catch { null }) != null'")]
    [InlineData("return (try { n } catch { null }) + 1", "SILK2020 2:35: Operator '+' cannot be applied to operands of type 'Int?' and 'Int'\n2:15: 'Int?' may be null; use '??', '!!' or check for null first\n2:27: 'null' makes the type 'Int?'; write a value here instead")]
    [InlineData("return k.S == null ? 1 : (try { k.S } catch { \"a\" }).Length", "SILK2351 2:54: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy\n2:8: 'k.S' is not smart-cast because 'S' is declared with 'var'; copy it into a 'let' local and check the copy")]
    [InlineData("return k.A is String ? (try { k.A } catch { \"a\" })!!.Length : 1", "SILK2065 2:54: The type 'Any' has no member named 'Length'\n2:8: 'k.A' is not smart-cast because 'A' is declared with 'var'; copy it into a 'let' local and check the copy")]
    [InlineData("let x = try { 1 }; return x", "SILK2368 2:9: 'try' must be followed by a 'catch' or 'finally' block")]
    [InlineData("try { null } catch { 1 }; return 1", "SILK2355 2:7: 'null' has no type; write a value here instead")]
    public void BlocksOfATry_AreCheckedAsBranches(string statements, params string[] expected) => AssertErrorsBesideWarnings($"func F(s: String?, n: Int?, k: K): Int {{\n{statements}\n}}\nclass K(var S: String?, var A: Any?)\nfunc Two(d: Int): Int = 1\nfunc Two(d: String): Int = 1\nfunc Main() {{ }}", expected);

    /// <summary>
    /// A function without a return type takes that of the <c>try</c> which is its body.
    /// </summary>
    [Theory]
    [InlineData("try { Int.Parse(\"1\") } catch { 0 }", "Int")]
    [InlineData("try { Print(1) } catch { }", "Unit")]
    public void TryAsABody_GivesTheReturnType(string body, string type)
        => Assert.Equal(type, AssertNoDiagnostics($"func F() = {body}\nfunc Main() {{ }}").Functions.Single(static function => function.Symbol.Name == "F").Symbol.ReturnType.Name);

    /// <summary>
    /// A test proves the same whether the other path ends in a <c>throw</c> or in a call that never returns.
    /// </summary>
    [Theory]
    [InlineData("if s == null { {leave} }; return s.Length")]
    [InlineData("let t = s ?? {leave}; return t.Length + s.Length")]
    [InlineData("let n = s == null ? {leave} : 1; return s.Length + n")]
    [InlineData("when s { null -> {leave}; else -> Print(1) }; return s.Length")]
    [InlineData("try { if s == null { {leave} } } catch { return 1 }; return s.Length")]
    [InlineData("try { if s == null { return 1 } } catch { {leave} }; return s.Length")]
    [InlineData("try { if s == null { {leave} } } catch e: FormatException { {leave} } catch { s!! }; return s.Length")]
    [InlineData("try { Print(1) } finally { if s == null { {leave} } }; return s.Length")]
    [InlineData("if s == null { try { Print(1) } finally { {leave} } }; return s.Length")]
    [InlineData("if s == null { try { {leave} } catch { {leave} } finally { Print(1) } }; return s.Length")]
    [InlineData("do { try { if s == null { continue } } finally { s ?? {leave} } } while s.Length > 3; return 1")]
    [InlineData("while true { try { s!!; break } catch { {leave} } }; return s.Length")]
    [InlineData("outer@ while true { while true { try { if s == null { {leave} }; break@outer } catch { break } } }; return s.Length")]
    public void SmartCast_HoldsAfterEveryWayToLeave(string statements) => AssertWithEachWayToLeave(statements, isCertain: true);

    [Theory]
    [InlineData("try { if s == null { {leave} }; Print(s) } catch { return s.Length }; return 1")]
    [InlineData("try { if s == null { {leave} } } finally { Print(s.Length) }; return 1")]
    [InlineData("try { Print(1) } catch { if s == null { {leave} } }; return s.Length")]
    [InlineData("try { try { s!! } finally { Print(1) } } catch { if c { {leave} } }; return s.Length")]
    [InlineData("if s == null { try { {leave} } catch { Print(1) } }; return s.Length")]
    [InlineData("if s == null { while true { try { {leave} } catch { break } } }; return s.Length")]
    [InlineData("do { try { if s == null { {leave} } } catch { continue } } while s.Length > 3; return 1")]
    [InlineData("while true { try { if s == null { {leave} }; return 1 } catch { break } }; return s.Length")]
    [InlineData("for i in 1...3 { try { if s == null { {leave} }; Print(s) } catch { }; Print(s.Length) }; return 1")]
    [InlineData("outer@ while true { while true { try { if s == null { {leave} }; break } catch { break@outer } }; return 1 }; return s.Length")]
    public void SmartCast_DoesNotHoldWhereAWayToLeaveIsCaught(string statements) => AssertWithEachWayToLeave(statements, isCertain: false);

    // The only 's.Length' in the statements is an error unless it 'isCertain' that 's' is not null there.
    private static void AssertWithEachWayToLeave(string statements, bool isCertain)
    {
        foreach (var leave in WaysToLeave)
        {
            var code = statements.Replace("{leave}", leave, StringComparison.Ordinal);
            AssertErrors(
                $"func F(s: String?, c: Bool): Int {{\n{code}\n}}\nfunc Fail(): Nothing {{ throw FormatException() }}\nfunc Main() {{ }}",
                isCertain ? [] : [MayBeNull($"2:{code.IndexOf("s.Length", StringComparison.Ordinal) + 3}")]);
        }
    }

    /// <summary>
    /// No warning says that a check is not needed where an exception may have come before the one in the <c>try</c>, and each check narrows again.
    /// </summary>
    [Theory]
    [InlineData("try { s!! } catch { }; if s != null { return s.Length }; return s?.Length ?? 0")]
    [InlineData("try { s!! } catch { if s == null { return 1 }; return s.Length } finally { Print(s ?? \"\") }; return s.Length")]
    [InlineData("try { if s == null { return 1 } } finally { if s != null { Print(s.Length) } }; return s.Length")]
    [InlineData("while c { try { if s == null { break }; Print(s.Length) } catch { Print(s ?? \"\") } }; return s?.Length ?? 0")]
    public void CheckAfterAnException_IsNeeded(string statements) => AssertErrorsIn(statements);

    /// <summary>
    /// A local that a block assigns, a property and the variable of a <c>catch</c> are narrowed as a parameter is.
    /// </summary>
    [Theory]
    [InlineData("let x: String?; try { x = M(); if x == null { return 1 } } catch { return 2 }; return x.Length")]
    [InlineData("let x: String?; try { Print(1) } finally { x = M(); if x == null { throw FormatException() } }; return x.Length")]
    [InlineData("let x: String?; try { x = M(); if x == null { return 1 } } finally { Print(1) }; return x.Length")]
    [InlineData("try { if Name == null { return 1 } } catch { return 2 }; return Name.Length")]
    [InlineData("if Next == null { return 1 }; try { Next.Name!! } catch { Print(Next.Name?.Length) }; return 1")]
    [InlineData("try { Print(1) } catch e: Exception { if e !is ArgumentException { throw e }; try { Print(e.ParamName) } finally { Print(e.ParamName) } }; return 1")]
    [InlineData("try { Print(1) } catch e: Exception { let inner = e.InnerException; try { inner ?? throw e } finally { Print(1) }; return inner.HResult }; return 1")]
    [InlineData("let x: String?; try { Print(1) } finally { x = M() }; return x.Length", "2:64")]
    [InlineData("try { if Name == null { return 1 } } catch { return Name.Length }; return 1", "2:58")]
    [InlineData("try { Name!! } catch { }; return Name.Length", "2:39")]
    public void ValueOfAnyKind_IsSmartCastAroundATry(string statements, params string[] errors)
        => AssertErrors($"class A(let Name: String?, let Next: A?) {{ func F(): Int {{\n{statements}\n}} }}\nfunc M(): String? = null\nfunc Main() {{ }}", [.. errors.Select(MayBeNull)]);

    /// <summary>
    /// <c>throw</c> fits where a value of any type does (rule 5.14).
    /// </summary>
    [Theory]
    [InlineData("return s?.Length ?? throw FormatException()")]
    [InlineData("return c ? 1 : throw FormatException()")]
    [InlineData("return c ? throw FormatException() : 1")]
    [InlineData("return if c { 1 } else { throw FormatException() }")]
    [InlineData("return when s { null -> throw FormatException(); else -> s.Length }")]
    [InlineData("let x: Int = throw FormatException()")]
    [InlineData("return throw FormatException()")]
    [InlineData("return G(1, throw FormatException())")]
    [InlineData("let x = s ?? throw c ? FormatException() : TimeoutException(); return x.Length")]
    public void Throw_FitsAnyType(string statements)
    {
        var (_, diagnostics, _) = Analyze($"func F(s: String?, c: Bool): Int {{\n{statements}\n}}\nfunc G(a: Int, b: Int): Int = a + b\nfunc Main() {{ }}");
        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// Where only the value gives the type, a <c>throw</c> gives none (rule 3.4.1).
    /// </summary>
    [Theory]
    [InlineData("return 1 + throw FormatException()", "2:12")]
    [InlineData("return -throw FormatException()", "2:9")]
    [InlineData("let b = c || throw FormatException(); return 1", "2:14")]
    [InlineData("return \"${throw FormatException()}\".Length", "2:11")]
    [InlineData("Print(throw FormatException()); return 1", "2:7")]
    [InlineData("let x = throw FormatException()", "2:9")]
    [InlineData("let x = c ? throw FormatException() : throw TimeoutException()", "2:9")]
    [InlineData("return (throw FormatException()).Length", "2:9")]
    public void Throw_IsNoValueOfItsOwn(string statements, string position)
        => AssertErrorsIn(statements, $"SILK2016 {position}: An expression of type 'Nothing' does not produce a value");

    /// <summary>
    /// A property without a type is as a local without one, wherever it is, and its uses report nothing more.
    /// </summary>
    [Theory]
    [InlineData("class A { let P = throw FormatException() }\nfunc Main() { Print(A().P) }", "1:19")]
    [InlineData("struct A { let P = throw FormatException() }\nfunc Main() { Print(\"${A().P}\") }", "1:20")]
    [InlineData("class A { private var P = true ? throw FormatException() : throw TimeoutException() }\nfunc Main() { }", "1:27")]
    [InlineData("let P = throw FormatException()\nfunc Main() { }", "1:9")]
    public void Throw_GivesNoTypeToAProperty(string source, string position)
        => AssertErrors(source, $"SILK2016 {position}: An expression of type 'Nothing' does not produce a value");

    /// <summary>
    /// The operand is checked as that of a statement is, and the value beside it keeps its type.
    /// </summary>
    [Theory]
    [InlineData("let x = s ?? throw 5; return x.Wrong", "SILK2367 2:20: Only an exception can be thrown; type 'Int' does not convert to 'Exception'", "SILK2065 2:32: The type 'String' has no member named 'Wrong'")]
    [InlineData("return c ? 1 : throw s", "SILK2367 2:22: Only an exception can be thrown; type 'String?' does not convert to 'Exception'")]
    [InlineData("return s?.Length ?? throw FormatException", "SILK2064 2:27: 'FormatException' is a type and cannot be used as a value")]
    public void OperandOfAThrowThatIsAValue_IsChecked(string statements, params string[] expected) => AssertErrorsIn(statements, expected);

    /// <summary>
    /// Only the missing operand is reported, and the jump still counts.
    /// </summary>
    [Theory]
    [InlineData("func F(s: String?): Int { let t = s ?? throw; return t.Length + s.Length }")]
    [InlineData("func F(c: Bool): Int = c ? throw : 1")]
    [InlineData("func F(c: Bool?) { if c ?? throw { Print(1) } }")]
    [InlineData("func F() { let x = throw }")]
    [InlineData("func F() { let x: Int = throw }")]
    [InlineData("func F() { let x = 1 + throw }")]
    [InlineData("func F() { Print(\"${throw}\") }")]
    [InlineData("func F(c: Bool) { let x = c ? throw : throw }", 2)]
    [InlineData("func F() = throw")]
    [InlineData("class A { let P = throw }")]
    [InlineData("class A { let P = true ? throw : throw }", 2)]
    [InlineData("func F() { Math.Abs(throw); Math.Max(1, throw) }", 2)]
    [InlineData("class A { init(n: Int) { }\ninit(s: String) { } }\nfunc F() { A(throw) }")]
    [InlineData("func F(s: String?): Int { s ?? throw; return s.Length }")]
    [InlineData("func F(s: String?): Int { let n = s == null ? throw : 1; return s.Length }")]
    [InlineData("func F(s: String?): Int { if s == null { throw }; return s.Length }")]
    [InlineData("func F(c: Bool): Int { let x: Int; if c { x = 1 } else { Print(throw) }; return x }")]
    [InlineData("func F(c: Bool): Int { let n = c ? throw : throw }", 2)]
    [InlineData("func F(): Int { Int.Parse(throw) }")]
    [InlineData("func F(c: Bool): Int { let x: Int; if c { x = 1 } else { Int.Parse(throw) }; return x }")]
    [InlineData("func F(c: Bool) { let x: Int; if c { x = 1; Int.Parse(throw) }; x = 2 }")]
    [InlineData("func F(): Int { try { Int.Parse(throw) } finally { Print(1) } }")]
    public void ThrowWithoutAnOperand_IsReportedOnce(string declaration, int count = 1)
        => AssertSyntaxErrors(count, $"{declaration}\nfunc Main() {{ }}");

    /// <summary>
    /// An error that no operand would change is still reported.
    /// </summary>
    [Theory]
    [InlineData("let x = Print(s ?? throw)", "Unit")]
    [InlineData("let x = throw FormatException(s ?? throw)", "Nothing")]
    public void ErrorBesideAThrowWithoutAnOperand_IsReported(string statement, string type)
    {
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors($"func F(s: String?) {{ {statement} }}\nfunc Main() {{ }}").Diagnostics);
        Assert.Equal($"An expression of type '{type}' does not produce a value", diagnostic.Message);
    }

    [Fact]
    public void EntryPointThatThrowsWithoutAnOperand_IsReportedOnce() => AssertSyntaxErrors(1, "func Main() = throw");

    [Theory]
    [InlineData("func F(): Int = throw FormatException()\nfunc Main() { }")]
    [InlineData("func F(s: String?) = s ?? throw FormatException()\nfunc Main() { Print(F(null).Length) }")]
    [InlineData("open class A { open func F(): Int = 1 }\nclass B : A() { override func F() = throw FormatException() }\nfunc Main() { }",
        "SILK2126 2:31: 'F' returns 'Nothing', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n1:26: 'A.F' is declared here")]
    [InlineData("func Main() = throw FormatException()", "SILK2019 1:6: The entry point 'Main' must return 'Unit' or 'Int', not 'Nothing'")]
    public void ExpressionBody_CanThrow(string source, params string[] expected) => AssertErrors(source, expected);
}
