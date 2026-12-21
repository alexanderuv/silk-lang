using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>NInt</c> and <c>NUInt</c>, which convert only through .NET's own members (rule 3.1.6).
/// </summary>
public sealed class NativeIntegerTests
{
    [Fact]
    public Task NativeIntegers_AreWrittenPassedReturnedAndPrinted() => AssertRunsAsync("""
        func Next(n: NInt = NInt(4), m: NUInt = NUInt.MinValue): NInt {
            Print("$n $m")
            return NInt(n.ToInt32() + 1)
        }
        func Main() {
            Print(Next())
            Print(Next(NInt(-7), NUInt(Convert.ToUInt32(8))))
            Print(NInt(5).ToInt64())
            Print("text " + NInt(-3))
            var native: System.IntPtr = IntPtr.Zero
            native = Upcasts.Native
            Print(native)
            Print(Upcasts.UnsignedNative)
            Print(NUInt.MaxValue.ToUInt64())
            Print(NUInt.MaxValue)
            let traced = Traced()
            traced.Native = native
            Print(Library.TakesNativeInteger(traced.Native))
            let boxed: Any = native
            Print(boxed.ToString())
        }
        """, """
        4 0
        5
        -7 8
        -6
        5
        text -3
        -7
        4294967295
        18446744073709551615
        18446744073709551615
        -7
        -7

        """.ReplaceLineEndings("\n"), WithLibrary);

    [Fact]
    public Task NativeIntegers_AreComparedForEquality() => AssertRunsAsync("""
        func Test(a: NInt, b: NInt) {
            Print(a == b)
            Print(a != b)
            if a == b { Print("equal") }
            if a != b { Print("different") }
            Print(when a { b -> "first"; else -> "else" })
        }
        func Main() {
            Print(IntPtr.Zero == NInt(0))
            Print(NUInt.Zero == NUInt.MaxValue)
            Test(NInt(1), NInt(1))
            Test(NInt(1), NInt(2))
        }
        """, "true\nfalse\ntrue\nfalse\nequal\nfirst\nfalse\ntrue\ndifferent\nelse\n");

    [Theory]
    [InlineData("let x: NInt = 5", "SILK2009 3:15: Cannot convert type 'Int' to 'NInt'")]
    [InlineData("let x: Int = n", "SILK2009 3:14: Cannot convert type 'NInt' to 'Int'")]
    [InlineData("let x: Long = n", "SILK2009 3:15: Cannot convert type 'NInt' to 'Long'")]
    [InlineData("let x: NUInt = n", "SILK2009 3:16: Cannot convert type 'NInt' to 'NUInt'")]
    [InlineData("Library.TakesNativeInteger(1)", "SILK2007 3:28: Argument for parameter 'value' of 'Library.TakesNativeInteger': cannot convert type 'Int' to 'NInt'")]
    [InlineData("Print(n == 5)", "SILK2020 3:9: Operator '==' cannot be applied to operands of type 'NInt' and 'Int'")]
    [InlineData("Print(n == NUInt.Zero)", "SILK2020 3:9: Operator '==' cannot be applied to operands of type 'NInt' and 'NUInt'")]
    [InlineData("Print(n + \"a\")", "SILK2020 3:9: Operator '+' cannot be applied to operands of type 'NInt' and 'String'")]
    [InlineData("Print(!n)", "SILK2021 3:7: Operator '!' cannot be applied to an operand of type 'NInt'")]
    public void OtherUse_IsAnError(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\nvar n = NInt(1)\n{statement}\n}}", expected);

    [Theory]
    [InlineData("n + n", 9)]
    [InlineData("n - 1", 9)]
    [InlineData("2 * n", 9)]
    [InlineData("n / n", 9)]
    [InlineData("n % n", 9)]
    [InlineData("n < n", 9)]
    [InlineData("n <= 1", 9)]
    [InlineData("n > n", 9)]
    [InlineData("n >= n", 9)]
    [InlineData("NUInt.Zero < NUInt.Zero", 18)]
    [InlineData("-n", 7)]
    [InlineData("+n", 7)]
    [InlineData("n++", 8)]
    [InlineData("--n", 7)]
    public void ArithmeticAndOrdering_AreNotYetSupported(string expression, int column)
        => AssertDiagnostics($"func Main() {{\nvar n = NInt(1)\nPrint({expression})\n}}",
            $"SILK2015 3:{column}: An operator on 'NInt' or 'NUInt' is not yet supported by the compiler");

    [Theory]
    [InlineData("for i in n..<n { }", 10)]
    [InlineData("for i in 1...n { }", 14)]
    [InlineData("for i: NUInt in 1..<5 { }", 8)]
    [InlineData("Print(when 1 { in 0...n -> 1; else -> 2 })", 23)]
    public void Range_IsNotYetSupported(string statement, int column)
        => AssertDiagnostics($"func Main() {{\nlet n = NInt(1)\n{statement}\n}}",
            $"SILK2015 3:{column}: A range of 'NInt' or 'NUInt' is not yet supported by the compiler");

    [Fact]
    public void CompoundAssignment_IsNotYetSupported()
        => AssertDiagnostics("func Main() {\nvar n = NInt(1)\nn += n\n}",
            "SILK2015 3:3: An operator on 'NInt' or 'NUInt' is not yet supported by the compiler");
}
