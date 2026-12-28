using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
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
    [InlineData("return c ? throw : 1")]
    [InlineData("let text = \"${throw}\"; return 1")]
    public void ThrowWithoutOperand_CausesNoOtherError(string statements)
        => AssertSyntaxErrors(1, $"func F(c: Bool): Int {{\n{statements}\n}}\nfunc Main() {{ }}");

    /// <summary>
    /// What later parts of the vertical add is reported in one place, without other errors.
    /// </summary>
    [Theory]
    [InlineData("try { return 1 } catch e: Exception { throw (e) }", "SILK2015 2:45: Throwing the variable of a 'catch' again is not yet supported by the compiler")]
    [InlineData("try { return 1 } catch e: Exception { if e is FormatException { throw e }; return 1 }",
        "SILK2015 2:71: Throwing the variable of a 'catch' again is not yet supported by the compiler")]
    [InlineData("try { return 1 } catch e: Exception { return s?.Length ?? throw e }",
        "SILK2015 2:65: Throwing the variable of a 'catch' again is not yet supported by the compiler")]
    public void WhatIsNotSupportedYet_IsReportedOnce(string statements, string expected) => AssertErrorsIn(statements, expected);

    [Theory]
    [InlineData("let e = 1; try { return e } catch e: Exception { let e = 2; return e }")]
    [InlineData("try { return 1 } catch E: Exception { return E.Message.Length }")]
    [InlineData("try { return 1 } catch e: FormatException { return 2 } catch e: Exception { return e.HResult }")]
    public void CatchVariable_IsVisibleInItsBlockOnly(string statements) => AssertErrorsIn(statements);

    [Theory]
    [InlineData("if s == null { throw FormatException() }; return s.Length")]
    [InlineData("if s == null { return 1 }; try { return s.Length } catch { return s.Length }")]
    [InlineData("if s == null { return 1 }; try { Print(s) } catch { }; return s.Length")]
    [InlineData("try { if s == null { throw FormatException() } } catch { return 1 }; return s.Length")]
    [InlineData("while true { try { if s == null { break } } catch { continue }; return s.Length }; return 1")]
    [InlineData("if s == null { return 1 }; try { Print(1) } finally { Print(s.Length) }; return s.Length")]
    [InlineData("if s == null { try { return 1 } finally { } }; return s.Length")]
    [InlineData("try { if s == null { return 1 } } catch { return 1 } finally { }; return s.Length")]
    [InlineData("try { Print(1) } finally { if s == null { throw FormatException() } }; return s.Length")]
    [InlineData("while true { try { if s != null { break } } finally { Print(1) } }; return s.Length")]
    [InlineData("while true { try { if c { break } } finally { Print(s!!) } }; return s.Length")]
    [InlineData("let t = s ?? throw FormatException(); return t.Length + s.Length")]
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
    [InlineData("let n = s == null ? throw FormatException() : 1; return s.Length + n")]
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
    [InlineData("try { 1 } catch { b }", "UInt8")]
    [InlineData("try { c ? 1 : 2 } catch { b }", "UInt8")]
    [InlineData("if c { try { 1 } catch { 2 } } else { b }", "UInt8")]
    [InlineData("when { c -> b; else -> try { 1 } catch { try { 2 } finally { } } }", "UInt8")]
    [InlineData("try { 1 } catch { null }", "Int?")]
    [InlineData("try { \"a\" } catch { null }", "String?")]
    [InlineData("try { b } catch { throw FormatException() }", "UInt8")]
    [InlineData("try { return } catch { b }", "UInt8")]
    [InlineData("try { FormatException() } catch e: Exception { e }", "Exception")]
    [InlineData("try { d } catch { DayOfWeek.Friday }", "DayOfWeek")]
    public void Try_HasTheCommonTypeOfItsBlocks(string value, string type)
    {
        var program = AssertNoDiagnostics($"func F(b: UInt8, c: Bool, d: DayOfWeek, i: Int) {{ let x = {value} }}\nfunc Main() {{ }}");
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
    [InlineData("try { 1 } catch { \"a\" }; return 1")]
    public void Try_TakesTheExpectedType(string statements)
        => AssertNoDiagnostics($$"""
            func F(i: Int16, u: UInt16, c: Bool): Int { {{statements}} }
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
    [InlineData("let x = try { 1 }; return x", "SILK2368 2:9: 'try' must be followed by a 'catch' or 'finally' block")]
    [InlineData("try { null } catch { 1 }; return 1", "SILK2355 2:7: 'null' has no type; write a value here instead")]
    public void BlocksOfATry_AreCheckedAsBranches(string statements, params string[] expected) => AssertErrorsBesideWarnings($"func F(): Int {{\n{statements}\n}}\nfunc Two(d: Int): Int = 1\nfunc Two(d: String): Int = 1\nfunc Main() {{ }}", expected);

    /// <summary>
    /// A function without a return type takes that of the <c>try</c> which is its body.
    /// </summary>
    [Theory]
    [InlineData("try { Int.Parse(\"1\") } catch { 0 }", "Int")]
    [InlineData("try { Print(1) } catch { }", "Unit")]
    public void TryAsABody_GivesTheReturnType(string body, string type)
        => Assert.Equal(type, AssertNoDiagnostics($"func F() = {body}\nfunc Main() {{ }}").Functions.Single(static function => function.Symbol.Name == "F").Symbol.ReturnType.Name);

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
    [InlineData("throw throw FormatException()")]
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

    /// <summary>
    /// A function whose type is inferred from a body that never gives a value returns <c>Nothing</c> (rule 3.4.2).
    /// </summary>
    [Theory]
    [InlineData("func F() = throw FormatException()\nfunc Main() { F() }", "1:6")]
    [InlineData("func F(c: Bool) = c ? throw FormatException() : throw TimeoutException()\nfunc Main() { let x = F(true) }", "1:6")]
    [InlineData("class A { func F() = throw FormatException() }\nfunc Main() { }", "1:16")]
    // Not the entry point, so this 'Main' is as any function.
    [InlineData("func Main(n: Int) = throw FormatException()\nfunc Main() { Main(1) }", "1:6")]
    public void FunctionInferredToReturnNothing_IsNotSupportedYet(string source, string position)
        => AssertErrors(source, $"SILK2015 {position}: A function that returns 'Nothing' is not yet supported by the compiler");

    [Theory]
    [InlineData("func F(): Int = throw FormatException()\nfunc Main() { }")]
    [InlineData("func F(s: String?) = s ?? throw FormatException()\nfunc Main() { Print(F(null).Length) }")]
    [InlineData("open class A { open func F(): Int = 1 }\nclass B : A() { override func F() = throw FormatException() }\nfunc Main() { }",
        "SILK2126 2:31: 'F' returns 'Nothing', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n1:26: 'A.F' is declared here")]
    [InlineData("func Main() = throw FormatException()", "SILK2019 1:6: The entry point 'Main' must return 'Unit' or 'Int', not 'Nothing'")]
    public void ExpressionBody_CanThrow(string source, params string[] expected) => AssertErrors(source, expected);
}
