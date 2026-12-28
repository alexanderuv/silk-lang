using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Assignments, compound assignments, and <c>++</c> and <c>--</c> on the properties of a class: the
/// order in which the object, the accessors and the value run, and what cannot be assigned (rules
/// 6.9.1 to 6.9.5) or passed with <c>&amp;</c> (rule 4.19.1).
/// </summary>
public sealed class ClassAssignmentTests
{
    /// <summary>
    /// A class whose accessors print when they run, and functions that do.
    /// </summary>
    private const string Traced = """

        class Traced {
            var Count: Int = 0
                get() { Print("get"); return field }
                set(value) { Print("set $value"); field = value }
            var Text: String = "a"
                get() { Print("get"); return field }
                set(value) { Print("set $value"); field = value }
        }
        func Get(t: Traced): Traced { Print("object"); return t }
        func F(): Int { Print("value"); return 7 }
        """;

    private static Task AssertTraceAsync(string statements, string trace)
        => AssertRunsAsync($"func Main() {{\nlet t = Traced()\n{statements}\n}}{Traced}", $"{trace.Replace(", ", "\n", StringComparison.Ordinal)}\n");

    [Fact]
    public Task PlainAssignment_RunsTheObjectThenTheValueThenTheSetter_AndNotTheGetter()
        => AssertTraceAsync("Get(t).Count = F()", "object, value, set 7");

    [Theory]
    [InlineData("Get(t).Count += F()", "object, get, value, set 7")]
    [InlineData("Get(t).Count -= F()", "object, get, value, set -7")]
    [InlineData("Get(t).Count *= F()", "object, get, value, set 0")]
    [InlineData("Get(t).Count /= F()", "object, get, value, set 0")]
    [InlineData("Get(t).Count %= F()", "object, get, value, set 0")]
    [InlineData("Get(t).Text += F()", "object, get, value, set a7")]
    [InlineData("Get(t).Text += \"b\" + F()", "object, get, value, set ab7")]
    public Task CompoundAssignment_RunsTheObjectThenTheGetterThenTheValueThenTheSetter_OnceEach(string statement, string trace)
        => AssertTraceAsync(statement, trace);

    [Theory]
    [InlineData("Get(t).Count++", "object, get, set 1")]
    [InlineData("--Get(t).Count", "object, get, set -1")]
    [InlineData("Print(Get(t).Count++)", "object, get, set 1, 0")]
    [InlineData("Print(++Get(t).Count)", "object, get, set 1, 1")]
    [InlineData("Print(Get(t).Count--)", "object, get, set -1, 0")]
    [InlineData("Print(--Get(t).Count)", "object, get, set -1, -1")]
    [InlineData("Print(t.Count++ * 10 + ++t.Count)", "get, set 1, get, set 2, 2")]
    [InlineData("t.Count = t.Count++ + F()", "get, set 1, value, set 7")]
    public Task Increment_RunsEachAccessorOnce_AndDoesNotReadTheNewValueAgain(string statement, string trace)
        => AssertTraceAsync(statement, trace);

    [Fact]
    public Task CompoundAssignment_ComputesFromTheValueThatTheGetterReturns() => AssertRunsAsync("""
        class A(var N: Int, var Text: String) {
            var Doubled: Int = 5
                get() = field * 2
            var Limited: Int = 0
                set(value) { field = if value > 10 { 10 } else { value } }
        }
        func Main() {
            let a = A(17, "x")
            a.N += 3
            a.N -= 2
            a.N *= 5
            a.N /= 4
            a.N %= 12
            Print(a.N)
            a.Doubled += 1
            Print(a.Doubled)
            a.Limited += 99
            Print(++a.Limited)
            Print(a.Limited)
            a.Text += 1
            a.Text += true
            a.Text += "!"
            Print(a.Text)
        }
        """, "10\n22\n11\n10\nx1true!\n");

    [Fact]
    public Task Members_AssignThePropertiesOfTheirObject() => AssertRunsAsync("""
        class A(var N: Int) {
            var Other: Int
                get() = N * 10
                set(value) { N = value / 10 }
            func Run(): Int {
                N = 5
                self.N += N++
                Other += 20
                return --self.N + Other--
            }
        }
        struct Holder(let A: A) {
            func Change() { A.N += 1; self.A.N++ }
        }
        func Main() {
            let a = A(1)
            Print(a.Run())
            Print(a.N)
            Holder(a).Change()
            Print(a.N)
        }
        """, "121\n10\n12\n");

    [Fact]
    public Task AssignedValue_ConvertsToTheTypeOfTheProperty() => AssertRunsAsync("""
        class A(let N: Int) {
            var Long: Long = 0
            var Byte: Byte = 0
            var Double: Double = 0.0
            var Any: Any = 0
            var Size: Int = 0
                set(value) { field = value }
        }
        func Main() {
            let a = A(3)
            a.Long = a.N
            a.Byte = 200
            a.Double = a.N
            Print("${a.Long} ${a.Byte} ${a.Double}")
            a.Long = if a.N > 2 { 5000000000 } else { a.N }
            a.Byte = when a.N { 3 -> 1; else -> 2 }
            a.Double = a.N > 2 ? a.N : 2.5
            a.Any = a.N > 2 ? "text" : 1
            Print("${a.Long} ${a.Byte} ${a.Double} ${a.Any}")
            a.Long += a.N
            a.Double -= 1
            a.Any = a
            a.Size = a.N
            Print("${a.Long} ${a.Double} ${a.Any} ${a.Size}")
        }
        """, "3 200 3\n5000000000 1 3 text\n5000000003 2 A 3\n");

    /// <summary>
    /// <c>NInt</c> and <c>NUInt</c> are missing because they have no arithmetic operators yet.
    /// </summary>
    [Fact]
    public Task Increment_WorksOnIntegersAndFloats_AndWrapsIntegers() => AssertRunsAsync("""
        class A {
            var I8: Int8 = 127
            var U8: Byte = 255
            var I16: Int16 = 32767
            var U16: UInt16 = 65535
            var I32: Int = 2147483647
            var U32: UInt32 = 0
            var I64: Long = 9223372036854775807
            var U64: UInt64 = 0
            var F: Float = 1.5f
            var D: Double = 0.5
        }
        func Main() {
            let a = A()
            Print("${a.I8++} ${a.I8} ${a.U8++} ${a.U8} ${--a.U8}")
            Print("${++a.I16} ${++a.U16} ${--a.U16}")
            a.I32++
            a.U32--
            a.I64++
            a.U64--
            a.F++
            a.D--
            Print("${a.I32} ${a.U32} ${a.I64} ${a.U64} ${a.F} ${a.D}")
        }
        """, "127 -128 255 0 255\n-32768 0 65535\n-2147483648 4294967295 -9223372036854775808 18446744073709551615 2.5 -0.5\n");

    [Fact]
    public Task Assignment_KeepsTheObject_WhenTheValueReplacesTheVariable() => AssertRunsAsync("""
        class A(var N: Int)
        func Main() {
            var a = A(1)
            let first = a
            a.N = if true { a = A(50); 2 } else { 3 }
            Print("${first.N} ${a.N}")
            let second = a
            a.N += if true { a = A(70); 5 } else { 3 }
            Print("${second.N} ${a.N}")
        }
        """, "2 50\n55 70\n");

    [Fact]
    public Task PathThroughObjects_RunsEachGetterOnTheWayOnce_AndOnlyTheLastSetter() => AssertRunsAsync("""
        class Inner(var N: Int)
        class Outer {
            var Inner: Inner = Inner(1)
                get() { Print("get"); return field }
                set(value) { Print("set"); field = value }
        }
        func Main() {
            let o = Outer()
            o.Inner.N = 5
            o.Inner.N += 2
            Print(o.Inner.N++)
            o.Inner = Inner(9)
            Print(o.Inner.N)
        }
        """, "get\nget\nget\n7\nset\nget\n9\n");

    /// <summary>
    /// The object and the value that was read are held when the value leaves.
    /// </summary>
    [Fact]
    public Task AssignedValueThatJumps_LeavesThePropertyAsItWas() => AssertRunsAsync("""
        class A(var N: Int)
        func Change(a: A, how: Int): Int {
            a.N = if how == 1 { return 1 } else { 10 }
            a.N += how == 2 ? 1 : 2
            a.N += if how == 2 { return 2 } else { 100 }
            return 3
        }
        func Main() {
            let a = A(0)
            for how in 1...3 { Print("${Change(a, how)} ${a.N}") }
            for i in 1...4 {
                a.N -= if i == 2 { continue } else if i == 4 { break } else { i }
            }
            Print(a.N)
            while a.N-- > 100 { }
            Print(a.N)
        }
        """, "1 0\n2 11\n3 112\n108\n99\n");

    [Theory]
    [InlineData("a.N = Int.Parse(\"x\")", typeof(FormatException), "")]
    [InlineData("a.N += Int.Parse(\"x\")", typeof(FormatException), "get\n")]
    [InlineData("a.N /= a.Zero", typeof(DivideByZeroException), "get\n")]
    [InlineData("a.Bad++", typeof(FormatException), "")]
    public async Task Exception_BeforeTheSetter_KeepsItFromRunning(string statement, Type exception, string output)
    {
        var result = await RunAsync($$"""
            class A(let Zero: Int) {
                var N: Int = 1
                    get() { Print("get"); return field }
                    set(value) { Print("set") }
                var Bad: Int
                    get() = Int.Parse("x")
                    set(value) { Print("set") }
            }
            func Main() {
                let a = A(0)
                {{statement}}
            }
            """);

        Assert.IsType(exception, result.Exception);
        Assert.Equal(output, result.Output);
    }

    [Fact]
    public void PropertyThatCannotBeAssigned_IsAnErrorWithItsReason() => AssertDiagnostics("""
        class A(let Fixed: Int) {
            var Computed: Int
                get() = 1
            func Change() {
                Fixed = 1
                self.Fixed += 1
                Computed = 1
                self.Computed--
            }
        }
        func Main() {
            let a = A(1)
            a.Fixed = 2
            a.Fixed += 2
            a.Fixed++
            Print(--a.Fixed)
            a.Computed = 2
            a.Computed += 2
            a.Computed++
            Print(--a.Computed)
        }
        """,
        "SILK2022 5:9: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2022 6:14: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2085 7:9: Cannot assign to 'A.Computed' because it has no setter",
        "SILK2085 8:14: Cannot assign to 'A.Computed' because it has no setter",
        "SILK2022 13:7: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2022 14:7: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2022 15:7: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2022 16:15: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2085 17:7: Cannot assign to 'A.Computed' because it has no setter",
        "SILK2085 18:7: Cannot assign to 'A.Computed' because it has no setter",
        "SILK2085 19:7: Cannot assign to 'A.Computed' because it has no setter",
        "SILK2085 20:15: Cannot assign to 'A.Computed' because it has no setter");

    [Fact]
    public void ValueThatDoesNotFitTheProperty_IsAnError() => AssertDiagnostics("""
        class A(var N: Int, var B: Byte, var Text: String, var Flag: Bool)
        func Main() {
            let a = A(1, 2, "", true)
            a.N = "x"
            a.N = if a.Flag { 1 } else { "x" }
            a.N += 1.5
            a.N -= "x"
            a.B = 300
            a.B += 1
            a.Text = 1
            a.Text -= "x"
            a.Text++
            a.Flag++
        }
        """,
        "SILK2009 4:11: Cannot convert type 'String' to 'Int'",
        "SILK2009 5:34: Cannot convert type 'String' to 'Int'",
        "SILK2026 6:5: Cannot implicitly convert type 'Double' to 'Int' because the conversion could lose data; write 'a.N = (a.N + 1.5).ToInt()'",
        "SILK2020 7:9: Operator '-=' cannot be applied to operands of type 'Int' and 'String'",
        "SILK2012 8:11: Integer literal '300' is out of range for type 'UInt8'",
        "SILK2026 9:5: Cannot implicitly convert type 'Int' to 'UInt8' because the conversion could lose data; write 'a.B = (a.B + 1).ToUInt8()'",
        "SILK2009 10:14: Cannot convert type 'Int' to 'String'",
        "SILK2020 11:12: Operator '-=' cannot be applied to operands of type 'String' and 'String'",
        "SILK2021 12:11: Operator '++' cannot be applied to an operand of type 'String'",
        "SILK2021 13:11: Operator '++' cannot be applied to an operand of type 'Bool'");

    [Theory]
    [InlineData("a.N = a.N = 1", "SILK1006 4:11: Consecutive statements on a line must be separated by ';' or a newline")]
    [InlineData("let n = a.N += 1", "SILK1006 4:13: Consecutive statements on a line must be separated by ';' or a newline")]
    [InlineData("Print(a.N = 1)", "SILK1001 4:11: Expected ')', got '='")]
    public void AssignmentInsideAnExpression_IsAnError(string statement, string error)
        => AssertDiagnostics($"class A(var N: Int)\nfunc Main() {{\nlet a = A(1)\n{statement}\n}}", error);

    [Fact]
    public void PropertyPassedByReference_IsAnError() => AssertDiagnostics("""
        class A(var Age: Int, let Fixed: Int, var Text: String) {
            var Computed: Int
                get() = 1
            var Stored: Int = 0
                get() { Int.TryParse("5", &field); return field }
                set(value) { Int.TryParse("5", &Stored) }
            func Read() {
                Int.TryParse("5", &Age)
                Int.TryParse("5", &self.Age)
            }
        }
        func Same(a: A): A = a
        func Main() {
            let p = A(1, 2, "")
            Int.TryParse("5", &p.Age)
            Int.TryParse("5", &Same(p).Age)
            Int.TryParse("5", &p.Fixed)
            Int.TryParse("5", &p.Computed)
            Int.TryParse("5", &p.Text)
            System.Threading.Interlocked.Increment(&p.Age)
        }
        """,
        "SILK2093 5:36: '&' needs a variable, and a backing field is not one",
        "SILK2093 6:41: '&' needs a variable, and a property is not one",
        "SILK2093 8:28: '&' needs a variable, and a property is not one",
        "SILK2093 9:28: '&' needs a variable, and a property is not one",
        "SILK2093 15:24: '&' needs a variable, and a property is not one",
        "SILK2093 16:24: '&' needs a variable, and a property is not one",
        "SILK2093 17:24: '&' needs a variable, and a property is not one",
        "SILK2093 18:24: '&' needs a variable, and a property is not one",
        "SILK2093 19:24: '&' needs a variable, and a property is not one",
        "SILK2093 20:45: '&' needs a variable, and a property is not one");
}
