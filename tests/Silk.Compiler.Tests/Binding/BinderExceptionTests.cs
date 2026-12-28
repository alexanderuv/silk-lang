using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding of <c>throw</c> (rule 6.23), and smart casts after it (rule 7.15.1).
/// </summary>
public sealed class BinderExceptionTests
{
    private static void AssertErrorsIn(string statements, params string[] expected)
        => AssertErrors($"func F(s: String?, c: Bool): Int {{\n{statements}\n}}\nfunc Main() {{ }}", expected);

    [Fact]
    public void Throw_HasItsOperandAsAnException()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(
            Assert.Single(MainOf(AssertNoDiagnostics("func Main() { throw FormatException(\"a\") }")).Block.Statements));

        var thrown = Assert.IsType<BoundThrowExpression>(statement.Expression);
        Assert.Equal(TypeSymbol.Nothing, thrown.Type);
        Assert.Equal("Exception", thrown.Exception.Type.Name);
    }

    [Theory]
    [InlineData("throw 5", "SILK2367 2:7: Only an exception can be thrown; type 'Int' does not convert to 'Exception'")]
    [InlineData("throw null", "SILK2367 2:7: Only an exception can be thrown; type 'Nothing?' does not convert to 'Exception'\n2:7: 'null' makes the type 'Nothing?'; write a value here instead")]
    [InlineData("throw Print(1)", "SILK2016 2:7: An expression of type 'Unit' does not produce a value")]
    [InlineData("throw FormatException", "SILK2064 2:7: 'FormatException' is a type and cannot be used as a value")]
    [InlineData("throw c ? 5 : FormatException()", "SILK2009 2:11: Cannot convert type 'Int' to 'Exception'")]
    public void Error_IsReportedOnce(string statements, params string[] expected) => AssertErrorsIn(statements, expected);

    /// <summary>
    /// What later parts of the vertical add is reported in one place, without other errors.
    /// </summary>
    [Theory]
    [InlineData("return s?.Length ?? throw FormatException()", "SILK2005 2:21: A 'throw' expression is not yet supported by the compiler")]
    public void WhatIsNotSupportedYet_IsReportedOnce(string statements, string expected) => AssertErrorsIn(statements, expected);

    [Theory]
    [InlineData("if s == null { throw FormatException() }; return s.Length")]
    public void SmartCast_HoldsWhereItIsCertain(string statements) => AssertErrorsIn(statements);
}
