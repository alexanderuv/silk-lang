using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Arrays that .NET members return: reading, assigning and changing their elements, passing
/// them on, and what cannot be done with one.
/// </summary>
public sealed class ArrayTests
{
    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/> that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    /// <summary>
    /// Asserts what is wrong in a <c>Main</c> of <paramref name="statements"/>, which start on line 2.
    /// </summary>
    private static void AssertErrors(string statements, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statements}\n}}", expected);

    [Fact]
    public Task Array_IsHeldPassedOnIndexedAndMeasured() => AssertBodyRunsAsync("""
        let numbers = Arrays.Numbers()
        Print(numbers.Length)
        Print(numbers[0])
        Print(numbers[numbers.Length - 1])
        Print(Arrays.Join(numbers))
        Print(Arrays.Nested()[0][1])
        var sum = 0
        for i in 0..<numbers.Length { sum += numbers[i] }
        Print(sum)
        """, "3\n1\n3\n1 2 3\nb\n6\n");

    [Fact]
    public Task Element_OfEveryKindOfType_IsReadAndAssigned() => AssertBodyRunsAsync("""
        let bytes = Arrays.Bytes()
        bytes[0] = 255
        Print(bytes[0] + bytes[1])
        let longs = Arrays.Longs()
        longs[1] = bytes[0].ToLong()
        Print(longs[0] + longs[1])
        let doubles = Arrays.Doubles()
        doubles[1] = 4
        Print(doubles[0] + doubles[1])
        let chars = Arrays.Chars()
        chars[0] = 'z'
        Print("${chars[0]}${chars[1]}")
        let flags = Arrays.Flags()
        flags[1] = !flags[1]
        Print(flags[0] && flags[1])
        let days = Arrays.Days()
        days[0] = DayOfWeek.Sunday
        Print(days[0].ToString() + days[1].ToString())
        let nested = Arrays.Nested()
        nested[1] = nested[0]
        nested[1][0] = "changed"
        Print(nested[0][0])
        """, "456\n256\n5.5\nzb\ntrue\nSundayFriday\nchanged\n");

    [Theory]
    [InlineData("Int8s", "Print(all[0])", "all[0] = -128", "-1\n-128\n")]
    [InlineData("Int16s", "Print(all[0])", "all[0] = 300", "-2\n300\n")]
    [InlineData("UInt16s", "Print(all[0])", "all[0]--", "65535\n65534\n")]
    [InlineData("UInt32s", "Print(all[0])", "all[0]--", "4294967295\n4294967294\n")]
    [InlineData("UInt64s", "Print(all[0])", "all[0]--", "18446744073709551615\n18446744073709551614\n")]
    [InlineData("Floats", "Print(all[0])", "all[0] += 1f", "0.5\n1.5\n")]
    [InlineData("Natives", "Print(all[0].ToString())", "all[0] = NInt.Zero", "-3\n0\n")]
    [InlineData("UnsignedNatives", "Print(all[0].ToString())", "all[0] = NUInt.Zero", "3\n0\n")]
    [InlineData("Suits", "Print(all[0].ToString())", "all[0] = all[1]", "Hearts\nSpades\n")]
    public Task Element_OfANumericType_KeepsItsValue(string array, string print, string change, string expected)
        => AssertBodyRunsAsync($"let all = Arrays.{array}()\n{print}\n{change}\n{print}", expected);

    [Fact]
    public Task AssignedValue_ConvertsToTheTypeOfTheElements() => AssertBodyRunsAsync("""
        let objects = Arrays.Objects()
        objects[1] = 5
        objects[0] = Guid()
        Print(Arrays.TypeName(objects[0]))
        Print(Arrays.TypeName(objects[1]))
        objects[0] = if (objects.Length > 5) { "text" } else { DayOfWeek.Monday }
        Print(Arrays.TypeName(objects[0]))
        let boxes = Arrays.Boxes()
        boxes[1] = SmallBox()
        Print(boxes[0].Describe())
        Print(boxes[1].Describe())
        let items = Arrays.Items()
        items[0] = Described.Make()
        Print(items[0].Describe())
        """, "Guid\nInt32\nDayOfWeek\ntext first\nsmall\nItem\n");

    [Fact]
    public Task CompoundAssignmentAndIncrement_EvaluateTheArrayAndTheIndexOnce() => AssertRunsAsync("""
        func Traced(values: Any, name: String): Int {
            Print(name)
            return 1
        }
        func Main() {
            let parts = Arrays.Nested()[0]
            var i = 0
            parts[i++] += "x"
            Print("$i ${parts[0]}")
            let numbers = Arrays.Numbers()
            i = 0
            numbers[i++] += i * 10
            Print("$i ${Arrays.Join(numbers)}")
            Print(numbers[i++]++)
            Print(--numbers[i++])
            numbers[0]--
            Print("$i ${Arrays.Join(numbers)}")
            numbers[Traced(numbers, "index")] = Traced(numbers, "value") + numbers[1]
            Print(Arrays.Join(numbers))
        }
        """, "1 ax\n1 11 2 3\n2\n2\n3 10 3 2\nindex\nvalue\n10 4 2\n", WithLibrary);

    [Fact]
    public Task StructElement_KeepsWhatWasAssignedBeforeAnException() => AssertBodyRunsAsync("""
        let spots = Arrays.Spots()
        try {
            spots[1].X = 10
            spots[1].X += spots[0].Move(5) + Int.Parse("x")
        } catch {
            Print("${spots[0].X} ${spots[1].X}")
        }
        try {
            spots[1].MoveTwice(1, Int.Parse("x"))
        } catch {
            Print(spots[1].X)
        }
        """, "6 10\n10\n");

    [Fact]
    public Task StructElement_ChangesInPlace() => AssertBodyRunsAsync("""
        let spots = Arrays.Spots()
        spots[0].X = 10
        Print(spots[0].X)
        spots[1].Move(5)
        Print(spots[1].X)
        var i = 0
        spots[i++].X += 7
        Print("$i ${spots[0].X}")
        i = 0
        Print(spots[i++].X++)
        spots[i].Y = 3
        Print("$i ${spots[0].X} ${spots[1].Y}")
        var copy = spots[0]
        copy.X = 0
        Print(spots[0].X)
        spots[0] = copy
        Print(spots[0].X)
        i = 0
        Print(spots[i++].MoveTwice(second: i++, first: i))
        Print("$i ${spots[0].X}")
        """, "10\n7\n1 17\n17\n1 18 3\n18\n0\n21\n2 21\n");

    [Theory]
    [InlineData("Print(Arrays.Numbers()[3])")]
    [InlineData("Print(Arrays.Numbers()[-1])")]
    [InlineData("Arrays.Numbers()[3] = 1")]
    [InlineData("Arrays.Nested()[2][0] += \"x\"")]
    [InlineData("Arrays.Spots()[2].X = 1")]
    public async Task IndexOutOfRange_Throws(string statement)
    {
        var result = await RunAsync($"func Main() {{ {statement} }}", options: WithLibrary);

        Assert.IsType<IndexOutOfRangeException>(result.Exception);
    }

    [Theory]
    [InlineData("let n: Int = Arrays.Nested()[0]", "SILK2009 2:14: Cannot convert type 'Array<String>' to 'Int'")]
    [InlineData("Arrays.Numbers()[0] = \"a\"", "SILK2009 2:23: Cannot convert type 'String' to 'Int'")]
    [InlineData("let s: String = Arrays.Objects()[0]", "SILK2009 2:17: Cannot convert type 'Any' to 'String'")]
    [InlineData("Arrays.Bytes()[0] = 256", "SILK2012 2:21: Integer literal '256' is out of range for type 'UInt8'")]
    [InlineData("Print(Arrays.Numbers()[\"a\"])", "SILK2007 2:24: Argument for parameter 'index' of 'Array<Int>.subscript': cannot convert type 'String' to 'Int'")]
    [InlineData("Print(Arrays.Numbers()[1L])", "SILK2026 2:24: Cannot implicitly convert type 'Long' to 'Int' because the conversion could lose data; use 'ToInt()' to convert it")]
    [InlineData("Print(Arrays.Numbers()[0, 1])", "SILK2006 2:27: Too many arguments for 'Array<Int>.subscript': it takes 1")]
    [InlineData("Print(Arrays.Numbers()[missing])", "SILK2001 2:24: The name 'missing' does not exist in the current context")]
    [InlineData("Print(missing[0])", "SILK2001 2:7: The name 'missing' does not exist in the current context")]
    [InlineData("Arrays.Objects()[0] = Console.WriteLine()", "SILK2016 2:23: An expression of type 'Unit' does not produce a value")]
    [InlineData("Arrays.Boxes()[0] = Object()", "SILK2009 2:21: Cannot convert type 'Any' to 'Box'")]
    [InlineData("(Arrays.Numbers()[0]) = 1", "SILK2024 2:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("let n: Int\nArrays.Numbers()[n] = n", "SILK2030 3:18: Variable 'n' must be assigned before it is used")]
    [InlineData("Arrays.Numbers().Length = 1", "SILK2085 2:18: Cannot assign to 'Array.Length' because it has no setter")]
    [InlineData("Arrays.Flags()[0]++", "SILK2021 2:18: Operator '++' cannot be applied to an operand of type 'Bool'")]
    public void ArrayUsedWrongly_IsAnError(string statement, string expected) => AssertErrors(statement, expected);

    [Fact]
    public Task FunctionThatReturnsWhileAnElementIsAssigned_AssignsNothing() => AssertRunsAsync("""
        func Index(values: Int): Int {
            let numbers = Arrays.Numbers()
            numbers[return values] = 5
        }
        func Value(): Int {
            let numbers = Arrays.Numbers()
            numbers[1] = return numbers[2]
        }
        func Main() {
            Print(Index(4))
            Print(Value())
        }
        """, "4\n3\n", WithLibrary);
}
