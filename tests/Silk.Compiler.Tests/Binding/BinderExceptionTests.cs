using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding of <c>try</c>, <c>catch</c> and <c>throw</c> (rules 6.21 to 6.23), and smart casts around them (rule 7.15.1).
/// </summary>
public sealed class BinderExceptionTests
{
    private static void AssertErrorsIn(string statements, params string[] expected)
        => AssertErrors($"func F(s: String?, c: Bool): Int {{\n{statements}\n}}\nfunc Main() {{ }}", expected);

    private static string MayBeNull(string position)
        => $"SILK2351 {position}: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first";

    [Fact]
    public void Try_CatchesEveryExceptionWithoutAType()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(MainOf(AssertNoDiagnostics("""
            func Main() {
                try {
                    throw FormatException("a")
                } catch {
                    Print("b")
                }
            }
            """)).Block.Statements[0]);

        var attempt = Assert.IsType<BoundTryExpression>(statement.Expression);
        Assert.Equal(TypeSymbol.Unit, attempt.Type);
        Assert.Equal("Exception", Assert.Single(attempt.Catches).ExceptionType.Name);

        var thrown = Assert.IsType<BoundThrowExpression>(Assert.IsType<BoundExpressionStatement>(Assert.IsType<BoundBlockExpression>(attempt.Body).Statements[0]).Expression);
        Assert.Equal(TypeSymbol.Nothing, thrown.Type);
        Assert.Equal("Exception", thrown.Exception.Type.Name);
    }

    [Theory]
    [InlineData("throw 5", "SILK2367 2:7: Only an exception can be thrown; type 'Int' does not convert to 'Exception'")]
    [InlineData("throw null", "SILK2367 2:7: Only an exception can be thrown; type 'Nothing?' does not convert to 'Exception'\n2:7: 'null' makes the type 'Nothing?'; write a value here instead")]
    [InlineData("throw Print(1)", "SILK2016 2:7: An expression of type 'Unit' does not produce a value")]
    [InlineData("throw FormatException", "SILK2064 2:7: 'FormatException' is a type and cannot be used as a value")]
    [InlineData("throw c ? 5 : FormatException()", "SILK2009 2:11: Cannot convert type 'Int' to 'Exception'")]
    [InlineData("try { return 1 }", "SILK2368 2:1: 'try' must be followed by a 'catch' or 'finally' block")]
    public void Error_IsReportedOnce(string statements, params string[] expected) => AssertErrorsIn(statements, expected);

    /// <summary>
    /// What later parts of the vertical add is reported in one place, without other errors.
    /// </summary>
    [Theory]
    [InlineData("let x: Int; try { x = 1 } catch { return 2 } finally { Print(1) }; return x", "SILK2015 2:46: A 'finally' block is not yet supported by the compiler")]
    [InlineData("let x: Int; try { x = 1 } catch { return 2 } catch e: Exception { return e.Wrong }; return x",
        "SILK2015 2:46: A 'catch' with a type is not yet supported by the compiler")]
    [InlineData("return try { 1 } catch { 2 }", "SILK2005 2:8: A 'try' expression is not yet supported by the compiler")]
    // The 'break' reaches the code after the loop, so there is no warning about it.
    [InlineData("while true { let a = try { if c { break }; 1 } catch { 2 } }; return 1", "SILK2005 2:22: A 'try' expression is not yet supported by the compiler")]
    [InlineData("return s?.Length ?? throw FormatException()", "SILK2005 2:21: A 'throw' expression is not yet supported by the compiler")]
    [InlineData("let x: Int; let y = 1 + if c { try { x = 1 } catch { return 3 }; 1 } else { x = 2; 2 }; return x + y",
        "SILK2015 2:32: A 'try' in a block that gives a value is not yet supported by the compiler")]
    [InlineData("return if c { while c { if c { try { } catch { } } }; 1 } else { 2 }",
        "SILK2015 2:32: A 'try' in a block that gives a value is not yet supported by the compiler")]
    public void WhatIsNotSupportedYet_IsReportedOnce(string statements, string expected) => AssertErrorsIn(statements, expected);

    [Theory]
    [InlineData("if s == null { throw FormatException() }; return s.Length")]
    [InlineData("if s == null { return 1 }; try { return s.Length } catch { return s.Length }")]
    [InlineData("if s == null { return 1 }; try { Print(s) } catch { }; return s.Length")]
    [InlineData("try { if s == null { throw FormatException() } } catch { return 1 }; return s.Length")]
    [InlineData("while true { try { if s == null { break } } catch { continue }; return s.Length }; return 1")]
    public void SmartCast_HoldsWhereItIsCertain(string statements) => AssertErrorsIn(statements);

    [Theory]
    [InlineData("try { if s == null { return 1 }; Print(s) } catch { return s.Length }; return 1", "2:62")]
    [InlineData("try { Print(s!!) } catch { }; return s.Length", "2:40")]
    [InlineData("try { Print(1) } catch { if s == null { return 1 } }; return s.Length", "2:64")]
    [InlineData("while true { try { if s == null { throw FormatException() } } catch { break }; return s.Length }; return s.Length", "2:108")]
    public void SmartCastMadeInOneBlock_DoesNotHoldInAnother(string statements, string position) => AssertErrorsIn(statements, MayBeNull(position));
}
