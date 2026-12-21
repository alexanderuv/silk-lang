using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Calls of methods on values: on objects, on structs and numbers, the order in which the
/// receiver and the arguments are evaluated, and what is wrong with a call.
/// </summary>
public sealed class InstanceCallTests
{
    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/> that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    /// <summary>
    /// Asserts that <paramref name="statement"/>, on line 2, is exactly one error.
    /// </summary>
    private static void AssertError(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", expected);

    [Fact]
    public Task Method_IsCalledOnEveryKindOfExpression() => AssertRunsAsync("""
        func Pad(value: Int) = value.ToString().PadLeft(4, '0')
        func Main() {
            let sb = System.Text.StringBuilder()
            sb.Append("a").Append(1).Append(true)
            Print(sb.ToString())
            Print("abc".ToUpper())
            Print("a${1}c".ToUpper())
            Print(5.ToString())
            Print(1.5.Equals(1.5))
            Print('c'.CompareTo('a'))
            Print((1 + 2).ToString().Trim())
            Print((if (true) { "x" } else { "y" }).ToUpper())
            Print(Pad(42))
            "ignored".Trim()
        }
        """, "a1True\nABC\nA1C\n5\ntrue\n2\n3\nX\n0042\n");

    [Fact]
    public Task Method_IsFoundInTheTypeAndThoseItDerivesFrom() => AssertBodyRunsAsync("""
        let small = SmallBox()
        Print(small.Describe())
        Print(small.Join(1, 2))
        Print(small.GetHashCode() == small.GetHashCode())
        Print(small.GetType().ToString())
        """, "small\nnothing: 1 2\ntrue\nSystem.SmallBox\n");

    [Fact]
    public Task Method_IsCalledThroughAnInterface() => AssertBodyRunsAsync("""
        let item = Described.Make()
        Print(item.Describe())
        Print(item.ToString())
        """, "Item\nan item\n");

    [Fact]
    public Task Method_IsCalledOnAnArray() => AssertBodyRunsAsync("""
        Print(Environment.GetCommandLineArgs().GetType().ToString())
        Print(Environment.GetCommandLineArgs().GetLength(0) > 0)
        """, "System.String[]\ntrue\n");

    [Fact]
    public Task InheritedMethodOfAValueType_IsCalled() => AssertBodyRunsAsync("""
        Print(Plain().ToString())
        Print(5.GetType().ToString())
        Print(Plain().GetType().ToString())
        Print(DateTime(2024, 1, 15).GetTypeCode().ToString())
        """, "System.Plain\nSystem.Int32\nSystem.Plain\nDateTime\n");

    [Fact]
    public Task Call_OnAVariable_RunsOnTheVariableItself() => AssertRunsAsync("""
        func OnParameter(counter: System.Counter): Int {
            counter.Next()
            return counter.Peek()
        }
        func Main() {
            var counter = System.Counter(5)
            counter.Next()
            (counter).Next()
            Print(counter.Peek())
            var n = 1
            Print(n.CompareTo(n++))
        }
        """, "7\n1\n", WithLibrary);

    [Fact]
    public Task Call_OnAValueThatCannotChange_RunsOnACopy() => AssertRunsAsync("""
        func OnParameter(counter: System.Counter): Int {
            Print(counter.Next())
            return counter.Peek()
        }
        func Main() {
            let fixed = System.Counter(5)
            Print(fixed.Next())
            Print(fixed.Next())
            Print(fixed.Peek())
            Print(OnParameter(fixed))
            Print(System.Counter(1).Next())
            var added = System.Counter(1)
            added.Add(added)
            Print(added.Peek())
        }
        """, "6\n6\n5\n6\n5\n2\n2\n", WithLibrary);

    [Fact]
    public Task Receiver_IsEvaluatedOnce_BeforeTheArgumentsAsWritten() => AssertRunsAsync("""
        func Tell(name: String): Int {
            Print(name)
            return 1
        }
        func MakeBox(): System.Box {
            Print("receiver")
            return System.Box("b")
        }
        func MakeCounter(): System.Counter {
            Print("receiver")
            return System.Counter(3)
        }
        func Main() {
            Print(MakeBox().Join(Tell("first"), Tell("second")))
            Print(MakeBox().Join(second: Tell("second"), first: Tell("first")))
            Print(MakeCounter().Sum(second: Tell("second"), first: Tell("first")))
        }
        """, "receiver\nfirst\nsecond\ntext b: 1 1\nreceiver\nsecond\nfirst\ntext b: 1 1\nreceiver\nsecond\nfirst\n311\n", WithLibrary);

    [Fact]
    public Task Receiver_KeepsTheObject_WhenAnArgumentReplacesTheVariable() => AssertBodyRunsAsync("""
        var box = Box("old")
        Print(box.Join(if (true) { box = Box("new")
            1 } else { 2 }, 3))
        var other = Box("old")
        var n = 1
        Print(other.Join(second: if (true) { other = Box("new")
            n++ } else { 2 }, first: n))
        """, "text old: 1 3\ntext old: 2 1\n");

    [Theory]
    [InlineData("Box.Missing().NotVirtual(Tell())")]
    [InlineData("Box.Missing().Join(second: Tell(), first: Tell())")]
    public async Task CallOnNull_ThrowsAfterTheArgumentsRan(string call)
    {
        var result = await RunAsync($$"""
            func Tell(): Int {
                Print("argument")
                return 1
            }
            func Main() { {{call}} }
            """, options: WithLibrary);

        Assert.IsType<NullReferenceException>(result.Exception);
        Assert.StartsWith("argument\n", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"abc\".Nope()", 7, "String", "Nope")]
    [InlineData("System.Text.StringBuilder().length()", 29, "StringBuilder", "length")]
    [InlineData("Print(System.Text.StringBuilder().length)", 35, "StringBuilder", "length")]
    [InlineData("\"abc\".Nope().Other(1).More()", 7, "String", "Nope")]
    [InlineData("\"abc\".Nope.Other", 7, "String", "Nope")]
    [InlineData("\"abc\".Nope(missing)", 7, "String", "Nope")]
    [InlineData("\"abc\".AsSpan()", 7, "String", "AsSpan")]
    [InlineData("5.Nope()", 3, "Int", "Nope")]
    [InlineData("\"abc\".Nope { it }", 7, "String", "Nope")]
    public void UnknownMember_IsOneErrorAtItsName(string statement, int column, string type, string member)
        => AssertError(statement, $"SILK2065 2:{column}: The type '{type}' has no member named '{member}'");

    [Theory]
    [InlineData("Guid().NewGuid()", "SILK2072 2:8: 'Guid.NewGuid' is static; use it through the type 'Guid'")]
    [InlineData("Print(Guid().NewGuid)", "SILK2072 2:14: 'Guid.NewGuid' is static; use it through the type 'Guid'")]
    [InlineData("let Guid = System.Guid(); Guid.NewGuid()", "SILK2072 2:32: 'System.Guid.NewGuid' is static; use it through the type 'System.Guid'")]
    [InlineData("let Int = 5; Print(Int.Parse)", "SILK2072 2:24: 'System.Int32.Parse' is static; use it through the type 'System.Int32'")]
    [InlineData("System.Text.Rune('a').IsLetter()", "SILK2072 2:23: 'System.Text.Rune.IsLetter' is static; use it through the type 'System.Text.Rune'")]
    [InlineData("SmallBox().Shared()", "SILK2072 2:12: 'SmallBox.Shared' is static; use it through the type 'SmallBox'")]
    [InlineData("Box().Secret()", "SILK2066 2:7: 'Secret' is protected and cannot be used here")]
    [InlineData("System.Text.StringBuilder().MemberwiseClone()", "SILK2066 2:29: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("Box().Size()", "SILK2015 2:1: Calling a member is not yet supported by the compiler")]
    [InlineData("Print(Box().Size)", "SILK2005 2:7: A member access is not yet supported by the compiler")]
    [InlineData("Print(Box().Join)", "SILK2005 2:7: A member access is not yet supported by the compiler")]
    [InlineData("\"abc\"?.Trim()", "SILK2015 2:1: Calling a member is not yet supported by the compiler")]
    [InlineData("\"abc\".CopyTo(1)", "SILK2068 2:7: 'String.CopyTo' needs 'ref struct' types, which is not yet supported by the compiler")]
    [InlineData("Box().Join(1)", "SILK2050 2:13: No argument for parameter 'second' of 'Box.Join'")]
    [InlineData("Box().Join(1, \"b\")", "SILK2007 2:15: Argument for parameter 'second' of 'Box.Join': cannot convert type 'String' to 'Int'")]
    [InlineData("Console.WriteLine().ToString()", "SILK2016 2:1: An expression of type 'Unit' does not produce a value")]
    [InlineData("nope.Trim()", "SILK2001 2:1: The name 'nope' does not exist in the current context")]
    [InlineData("Box().Describe() = 1", "SILK2024 2:1: Only a 'var' local variable can be assigned, incremented or decremented")]
    public void CallThatCannotBeMade_IsAnError(string statement, string expected) => AssertError(statement, expected);
}
