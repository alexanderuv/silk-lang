using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>when</c> with a subject: value and range conditions, and <c>Bool</c> exhaustiveness.
/// </summary>
public sealed class BinderWhenSubjectTests
{
    [Fact]
    public void Subject_IsStoredOnceAndComparedForEquality()
    {
        var when = Assert.IsType<BoundWhenExpression>(BindLastInitializer("""
            let n = 2
            let v = when n {
                1 -> "one"
                else -> "other"
            }
            """));
        Assert.IsType<BoundVariableExpression>(when.Subject);
        var test = Assert.IsType<BoundBinaryExpression>(Assert.Single(Assert.Single(when.Entries).Conditions));

        Assert.Equal(BoundBinaryOperatorKind.Equal, test.Operator.Kind);
        Assert.Same(when.SubjectVariable, Assert.IsType<BoundVariableExpression>(test.Left).Variable);
        Assert.Equal(TypeSymbol.String, when.Type);
    }

    [Fact]
    public void SeveralValues_AreEachComparedWithTheSubject()
    {
        var when = Assert.IsType<BoundWhenExpression>(BindLastInitializer("""
            let n = 2
            let v = when n {
                1, 2, 3 -> "few"
                else -> "other"
            }
            """));
        var conditions = Assert.Single(when.Entries).Conditions;
        Assert.Equal(3, conditions.Count);
        Assert.All(conditions, c => Assert.Same(when.SubjectVariable,
            Assert.IsType<BoundVariableExpression>(Assert.IsType<BoundBinaryExpression>(c).Left).Variable));
    }

    [Fact]
    public void StringSubject_UsesStringEquality()
    {
        var when = Assert.IsType<BoundWhenExpression>(BindLastInitializer("""
            let s = "b"
            let v = when s {
                "a" -> 1
                else -> 2
            }
            """));
        var test = Assert.Single(Assert.Single(when.Entries).Conditions);
        Assert.Equal(BoundBinaryOperatorKind.StringEqual, Assert.IsType<BoundBinaryExpression>(test).Operator.Kind);
    }

    [Fact]
    public void ValueOfAWiderType_WidensTheSubject()
    {
        AssertNoDiagnostics("""
            func Main() {
                let n = 2
                when n {
                    3000000000L -> Print("big")
                }
            }
            """);
    }

    [Fact]
    public void RangeCondition_BindsARangeTest()
    {
        var when = Assert.IsType<BoundWhenExpression>(BindLastInitializer("""
            let n = 2
            let v = when n {
                in 1..<5 -> "small"
                !in 0...100 -> "out"
                else -> "other"
            }
            """));
        var inTest = Assert.IsType<BoundRangeTestExpression>(Assert.Single(when.Entries[0].Conditions));
        Assert.False(inTest.IsInclusive);
        Assert.False(inTest.IsNegated);

        var notInTest = Assert.IsType<BoundRangeTestExpression>(Assert.Single(when.Entries[1].Conditions));
        Assert.True(notInTest.IsInclusive);
        Assert.True(notInTest.IsNegated);
    }

    [Fact]
    public void RangeLiterals_AdaptToANarrowSubject()
    {
        AssertNoDiagnostics("""
            func Main() {
                let b: UInt8 = 7
                when b {
                    in 0...9 -> Print("digit")
                }
            }
            """);
    }

    [Fact]
    public void WhenBoundOfAnInCondition_AdaptsToANarrowSubject()
    {
        var program = AssertNoDiagnostics("""
            func Main() {
                let c = true
                let s: UInt8 = 150
                when s {
                    in 0...(when { c -> 200; else -> 3 }) -> Print("in")
                }
            }
            """);

        var when = Assert.IsType<BoundWhenExpression>(Assert.IsType<BoundExpressionStatement>(MainOf(program).Statements[2]).Expression);
        var test = Assert.IsType<BoundRangeTestExpression>(Assert.Single(when.Entries[0].Conditions));
        Assert.Equal(TypeSymbol.UInt8, test.Upper.Type);
    }

    [Theory]
    [InlineData("70000...s")]
    [InlineData("s...70000")]
    public void InConditionWithALiteralBoundTheSubjectCannotHold_ComparesInTheRangesType(string range)
    {
        // 70000 does not fit Int16, so the range is an Int range, whichever side it is on,
        // and the subject widens to Int.
        var program = AssertNoDiagnostics($$"""
            func Main() {
                let s: Int16 = 1
                when s {
                    in {{range}} -> Print("in")
                }
            }
            """);

        var when = Assert.IsType<BoundWhenExpression>(Assert.IsType<BoundExpressionStatement>(MainOf(program).Statements[1]).Expression);
        var test = Assert.IsType<BoundRangeTestExpression>(Assert.Single(when.Entries[0].Conditions));
        Assert.Equal([TypeSymbol.Int, TypeSymbol.Int, TypeSymbol.Int], [test.Value.Type, test.Lower.Type, test.Upper.Type]);
    }

    [Fact]
    public void IncomparableValue_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let n = 2
                when n {
                    "two" -> Print(2)
                }
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 4, 9);
        Assert.Equal("Operator '==' cannot be applied to operands of type 'Int' and 'String'", d.Message);
    }

    [Fact]
    public void NonIntegerRange_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let n = 2
                when n {
                    in 1.0...2.0 -> Print(2)
                }
            }
            """, DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, 4, 12);
    }

    [Fact]
    public void RangeOfAnotherTypeThanTheSubject_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let s = "x"
                when s {
                    in 1...3 -> Print(2)
                }
            }
            """, DiagnosticDescriptors.Binder.SubjectNotInRangeType, 4, 9);
        Assert.Equal("A subject of type 'String' cannot be tested against a range of 'Int'", d.Message);
    }

    [Fact]
    public void RangeACharDoesNotConvertTo_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let first: UInt16 = 97
                when 'c' {
                    in first...122 -> Print(2)
                }
            }
            """, DiagnosticDescriptors.Binder.SubjectNotInRangeType, 4, 9);
        Assert.Equal("A subject of type 'Char' cannot be tested against a range of 'UInt16'", d.Message);
    }

    [Theory]
    [InlineData("'c'", "'a'...'z'", 12)]
    [InlineData("99", "97...'z'", 17)]
    public void CharRangeBound_IsAnError(string subject, string range, int column)
    {
        var d = AssertSingleError($$"""
            func Main() {
                when {{subject}} {
                    in {{range}} -> Print(2)
                }
            }
            """, DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, 3, column);
        Assert.Equal("The bounds of a range must be integers, not 'Char'", d.Message);
    }

    [Theory]
    [InlineData("97...122", "Int")]
    [InlineData("97L..<123", "Long")]
    public void RangeNextToACharSubject_ComparesInTheRangesType(string range, string type)
    {
        var when = Assert.IsType<BoundWhenExpression>(BindLastInitializer($$"""
            let c = 'c'
            let v = when c {
                in {{range}} -> "lower"
                else -> "other"
            }
            """));
        var test = Assert.IsType<BoundRangeTestExpression>(Assert.Single(Assert.Single(when.Entries).Conditions));

        Assert.Equal([type, type, type], [test.Value.Type.Name, test.Lower.Type.Name, test.Upper.Type.Name]);
    }

    [Fact]
    public void InOverANonRange_IsNotYetSupported()
    {
        AssertSingleError("""
            func Main() {
                let n = 2
                let m = 3
                when n {
                    in m -> Print(2)
                }
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 5, 12);
    }

    [Fact]
    public void NonExhaustiveExpressionWithoutElse_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let n = 2
                let v = when n {
                    1 -> "one"
                }
            }
            """, DiagnosticDescriptors.Binder.WhenExpressionMissingElse, 3, 13);
    }

    // ---- Bool exhaustiveness ----

    [Fact]
    public void BoolSubjectCoveringTrueAndFalse_NeedsNoElse()
    {
        var when = Assert.IsType<BoundWhenExpression>(BindLastInitializer("""
            let flag = true
            let v = when flag { true -> "yes"; false -> "no" }
            """));
        Assert.Equal(TypeSymbol.String, when.Type);
        // The last entry acts as the else branch: its test can't fail.
        Assert.True(when.IsExhaustive);
        Assert.Null(when.Else);
        Assert.Equal(2, when.Entries.Count);
    }

    [Fact]
    public void BoolSubjectCoveringOnlyTrue_NeedsElse()
    {
        AssertSingleError("""
            func Main() {
                let flag = true
                let v = when flag { true -> "yes" }
            }
            """, DiagnosticDescriptors.Binder.WhenExpressionMissingElse, 3, 13);
    }

    [Fact]
    public void BoolSubjectWithBothValuesInOneEntry_IsExhaustive()
    {
        AssertNoDiagnostics("""
            func Main() {
                let flag = true
                let v = when flag { true, false -> 1 }
            }
            """);
    }

    [Fact]
    public void ExhaustiveBoolWhenStatement_SatisfiesTheReturnType()
    {
        AssertNoDiagnostics("""
            func F(flag: Bool): Int {
                when flag {
                    true -> return 1
                    false -> return 0
                }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void ExhaustiveBoolWhenStatement_AssignsDefinitely()
    {
        AssertNoDiagnostics("""
            func F(flag: Bool) {
                let label: String
                when flag {
                    true -> { label = "on" }
                    false -> { label = "off" }
                }
                Print(label)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void NonExhaustiveWhenStatement_DoesNotAssignDefinitely()
    {
        AssertSingleError("""
            func F(n: Int) {
                let label: String
                when n {
                    1 -> { label = "one" }
                    2 -> { label = "two" }
                }
                Print(label)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 7, 11);
    }

    [Fact]
    public void DuplicateBoolValue_IsAWarning()
    {
        var (program, text) = Bind("""
            func Main() {
                let flag = true
                when flag {
                    true -> Print(1)
                    true -> Print(2)
                    else -> Print(3)
                }
            }
            """);
        var d = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.DuplicateWhenValue, d.Descriptor);
        Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
        Assert.Equal("'true' is already covered by an earlier 'when' entry", d.Message);
        Assert.Equal((5, 9), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void SubjectOfTypeUnit_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                when Print(1) {
                    else -> Print(2)
                }
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 10);
    }

    /// <summary>
    /// The missing value is the only mistake, so no error says that the entries or the code after the <c>when</c> can't be reached.
    /// </summary>
    [Theory]
    [InlineData("when (return 1) {\n1 -> Print(1)\n}\nPrint(2)", 7)]
    [InlineData("when Fail() {\n1 -> Print(1)\nelse -> Print(2)\n}", 6)]
    [InlineData("when Fail() {\nelse -> Print(2)\n}", 6)]
    [InlineData("when Fail() {\n1 -> {\nPrint(1)\n}\nelse -> {\nPrint(2)\n}\n}\nPrint(3)", 6)]
    [InlineData("when Fail() {\nFail() -> Print(1)\nelse -> Print(2)\n}", 6)]
    [InlineData("return when Fail() {\n1 -> 1\nelse -> 2\n}", 13)]
    [InlineData("let x = when throw Exception() {\n1 -> 1\nelse -> 2\n}\nreturn x", 14)]
    public void SubjectThatNeverCompletes_IsOneError(string statements, int column) => AssertErrors(
        $"func F(): Int {{\n{statements}\n}}\nfunc Fail(): Nothing {{\nthrow Exception()\n}}\nfunc Main() {{ }}",
        $"SILK2016 2:{column}: An expression of type 'Nothing' does not produce a value");

    /// <summary>
    /// A subject that has a type but never completes is no mistake itself, so the body of the first entry is reported (rule 6.28).
    /// </summary>
    [Theory]
    [InlineData("throw Exception()")]
    [InlineData("return")]
    public void SubjectWithAnOperandThatNeverCompletes_MakesTheEntriesUnreachable(string operand)
    {
        var (_, diagnostics, text) = Analyze($"func Main() {{\nwhen Id({operand}) {{\n1 -> Print(1)\nelse -> Print(2)\n}}\nPrint(3)\n}}\nfunc Id(n: Int): Int = n");

        var error = Assert.Single(diagnostics);
        Assert.Equal((DiagnosticDescriptors.Binder.UnreachableCode, (3, 6)), (error.Descriptor, text.GetLineAndColumn(error.Span.Start)));
    }

    /// <summary>
    /// The errors in the entries are still reported, and so is a subject that can't be reached.
    /// </summary>
    [Fact]
    public void SubjectThatNeverCompletes_HidesNoOtherMistake()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                when throw Exception() {
                    1 -> missing
                }
            }
            func G() {
                return
                when (return) {
                    1 -> Print(1)
                }
            }
            """);

        Assert.Equal(["SILK2016 (2, 10)", "SILK2001 (3, 14)", "SILK2016 (8, 11)"],
            diagnostics.OrderBy(static diagnostic => diagnostic.Span.Start)
                .Select(diagnostic => $"{diagnostic.Descriptor.Id} {text.GetLineAndColumn(diagnostic.Span.Start)}"));
    }

    // ---- A subject whose type is not known, whose entries may cover every value ----

    [Theory]
    [InlineData("func F(b: Bol): Int = when b { true -> 1; false -> 2 }")]
    [InlineData("func F(b: Bol): Int = when b { Color.Red -> 1; 2 -> 2 }", "SILK2014", "SILK2001")]
    [InlineData("func F(b: Bol) = when b { true -> 1; false -> 2 }\nfunc G(b: Bol): Int = F(b)", "SILK2014", "SILK2014")]
    [InlineData("func F(b: Bol) { Print(when b { true -> 1; false -> \"a\" }) }")]
    [InlineData("func F(b: Bol): Int { when b { true -> return 1; false -> return 2 } }")]
    [InlineData("func F(b: Bol): Int { let x: Int; when b { true -> x = 1; false -> x = 2 }; return x }")]
    [InlineData("func F(b: Bol) { when b { true -> return; false -> return }; Print(1) }")]
    [InlineData("func F(b: Bol) { let x: Int = when b { true -> return; false -> return }; Print(x) }")]
    [InlineData("func F(b: Bol): Int { while true { when b { true -> return 1; false -> break } }; return 2 }")]
    [InlineData("class C(b: Bol) { let P: Int\ninit { when b { true -> P = 1; false -> P = 2 } } }")]
    public void SubjectOfAnUnknownType_NeedsNoElse(string function, params string[] expected)
        => Assert.Equal(
            expected is [] ? ["SILK2014"] : expected,
            Analyze($"{function}\nfunc Main() {{ }}").Diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id));

    [Fact]
    public void SubjectOfAnUnknownType_LeavesNoLoop()
    {
        var (_, diagnostics, text) = Analyze("""
            func F(): Int {
                while true {
                    when B() { 1 -> Print(1); 2 -> return 2 }
                }
                return 3
            }
            func B(): Bol = throw Exception()
            func Main() { }
            """);

        Assert.Equal([DiagnosticDescriptors.Binder.UndefinedType, DiagnosticDescriptors.Binder.UnreachableCode], diagnostics.Select(static diagnostic => diagnostic.Descriptor));
        Assert.Equal((5, 5), text.GetLineAndColumn(diagnostics[1].Span.Start));
    }

    [Fact]
    public void SubjectOfAnUnknownType_LeavesTheBodiesChecked()
        => AssertErrors("""
            class A {
                let B: Bol = true
                func F(): Int = when B { true -> 1; false -> "a" }
                func G() { let x: Int; when B { true -> x = 1; false -> Print(x) }; x = 2 }
            }
            func Main() { }
            """,
            "SILK2014 2:12: The type 'Bol' could not be found",
            "SILK2009 3:50: Cannot convert type 'String' to 'Int'",
            "SILK2030 4:67: Variable 'x' must be assigned before it is used",
            "SILK2031 4:73: Cannot assign to 'x' because it is declared with 'let' and may already have been assigned");
}
