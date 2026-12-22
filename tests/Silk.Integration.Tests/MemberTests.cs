using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Properties, fields and constants of .NET types: reading and assigning them, the order in
/// which that is done, and what cannot be done with one.
/// </summary>
public sealed class MemberTests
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
    public Task Property_IsReadAndAssigned() => AssertBodyRunsAsync("""
        let sb = System.Text.StringBuilder("abc")
        Print(sb.Length)
        sb.Capacity = 100
        Print(sb.Capacity)
        sb.Length = 1
        Print(sb.ToString())
        Traced.Shared = 3
        Print(Traced.Shared)
        Print(Environment.GetCommandLineArgs().Length > 0)
        Print(System.DateTime(2024, 1, 15).Year)
        Print(5.ToString().Length)
        """, "3\n100\na\nset 3\nget 3\n3\ntrue\n2024\n1\n");

    [Fact]
    public Task ValueOfAProperty_ConvertsToItsType() => AssertBodyRunsAsync("""
        let traced = Traced()
        traced.Narrow = 200
        Print(traced.Narrow)
        traced.Narrow = if (traced.Narrow > 100) { 1 } else { 2 }
        Print(traced.Narrow)
        Fields.Total = "abc".Length
        Print(Fields.Total)
        Fields.Total = 5
        """, "200\n1\n3\n");

    [Fact]
    public Task Member_IsUsedWhereverAnExpressionIs() => AssertRunsAsync("""
        func Size(sb: System.Text.StringBuilder = System.Text.StringBuilder("four")): Int = sb.Length
        func Limit(limit: Int = Int.MaxValue): Int {
            return limit
        }
        func Main() {
            let s = "abc"
            for i in 0..<s.Length { Print(i) }
            Print(when s.Length {
                Constants.Int32 -> "large"
                "xyz".Length -> "three"
                else -> "other"
            })
            Print(when 3 { in 0..<s.Length -> "in"
                in 0...s.Length -> "at the end"
                else -> "out" })
            if s.Length == 3 && Constants.Boolean { Print("yes") }
            Print("${s.Length}")
            Print("$s.Length")
            Print(Size() + s.Length)
            Print(Limit())
            var n = 0
            while n < s.Length { n += 1 }
            Print(n * s.Length)
        }
        """, "0\n1\n2\nthree\nat the end\nyes\n3\nabc.Length\n7\n2147483647\n9\n", WithLibrary);

    [Fact]
    public Task VariableComesFirst_ThenAType_ThenANamespace() => AssertRunsAsync("""
        func Main() {
            let Math = "abc"
            Print(Math.Length)
            Print(Math.Max(1, 2))
            Print(Math.PI > 3.0)
            Print(System.Math.PI > 3.0)
        }
        """, "3\n2\ntrue\ntrue\n");

    [Fact]
    public Task Constant_HasTheValueAndTypeOfItsDeclaration() => AssertBodyRunsAsync("""
        Print(Constants.Int8)
        Print(Constants.Int16)
        Print(Constants.Int32)
        Print(Constants.Int64)
        Print(Constants.UInt8)
        Print(Constants.UInt16)
        Print(Constants.UInt32)
        Print(Constants.UInt64)
        Print(Constants.Single)
        Print(Constants.Double)
        Print(Constants.Boolean)
        Print(Constants.Character)
        Print(Constants.Text)
        Print("[${Constants.NoText}]")
        Print(Int.MaxValue)
        Print(Long.MinValue)
        Print(UInt64.MaxValue)
        Print(Double.NaN)
        Print(Double.PositiveInfinity > Double.MaxValue)
        Print(String.Empty.Length)
        let wide: Double = Constants.UInt32
        Print(wide)
        """, """
        -128
        -32768
        1000000
        -9223372036854775808
        255
        65535
        4294967295
        18446744073709551615
        0.1
        0.1
        true
        ñ
        a "text"
        [null]
        2147483647
        -9223372036854775808
        18446744073709551615
        NaN
        true
        0
        4294967295

        """);

    [Fact]
    public Task EnumMember_IsAConstantOfItsType() => AssertBodyRunsAsync("""
        let day = DayOfWeek.Friday
        Print(day.ToString())
        Print(Traced.Level.High.ToString())
        Print(System.DateTime(2024, 1, 15).DayOfWeek.ToString())
        """, "Friday\nHigh\nMonday\n");

    [Fact]
    public Task Field_IsReadAndAssigned() => AssertBodyRunsAsync("""
        let fields = Fields()
        Print(fields.Name)
        fields.Narrow = 7
        Print(fields.Narrow)
        fields.Flag = fields.Flag + 5
        Print(fields.Flag)
        Fields.SharedFlag = "on"
        Print(Fields.SharedFlag)
        Fields.Total = 6
        Fields.Total += 1
        Print(Fields.Total)
        Fields.Total = 5
        fields.Next = Fields()
        fields.Next.Narrow = 9
        Print(fields.Next.Narrow + fields.Narrow)
        """, "fixed\n7\n5\non\n7\n16\n");

    [Fact]
    public Task FieldOfAStruct_IsAssignedInPlace() => AssertBodyRunsAsync("""
        var v = System.Numerics.Vector2(1f, 2f)
        v.X = 5f
        Print(v.X + v.Y)
        var line = Line()
        line.From.X = 4
        line.From.X += 1
        Print(line.From.X)
        line.From.Y = 6
        Print(line.From.Y)
        Print(line.From.X++)
        Print(++line.From.X)
        let copy = line.From
        line.From.X = 0
        Print(copy.X)
        let fields = Fields()
        fields.Spot.X = 8
        fields.Spot.Y = 9
        fields.Spot.Y -= 2
        Print(fields.Spot.X + fields.Spot.Y)
        Fields.SharedSpot.X = 10
        Print(Fields.SharedSpot.X)
        """, "7\n5\n6\n5\n7\n7\n15\n10\n");

    [Fact]
    public Task Method_ThatChangesAStruct_RunsOnTheFieldThatHoldsIt() => AssertRunsAsync("""
        func Tell(name: String): Fields {
            Print(name)
            return Fields()
        }
        func Number(n: Int): Int {
            Print(n)
            return n
        }
        func Main() {
            var line = System.Line()
            line.From.Move(3)
            Print(line.From.X)
            Print(line.From.Ticks)
            Print(line.From.X)
            line.Fixed.Move(3)
            Print(line.Fixed.X)
            let fixed = System.Line()
            fixed.From.Move(3)
            Print(fixed.From.X)
            let fields = System.Fields()
            fields.Spot.Move(2)
            Print(fields.Spot.X)
            Print(Tell("object").Spot.MoveTwice(second: Number(1), first: Number(2)))
            Fields.Origin.Move(1)
            Print(Fields.Origin.X)
        }
        """, "3\n4\n4\n0\n0\n2\nobject\n1\n2\n21\n3\n", WithLibrary);

    [Fact]
    public Task SetterThatDoesNotChangeItsStruct_CanBeUsedOnAnyStruct() => AssertRunsAsync("""
        func Set(spot: System.Spot) { spot.Last = 1 }
        func Main() {
            let fixed = System.Spot(0)
            Set(fixed)
            fixed.Last += 2
            Print(fixed.Last)
            System.Spot(1).Last++
            Print(System.Spot(1).Last)
        }
        """, "3\n4\n", WithLibrary);

    [Fact]
    public Task Assignment_EvaluatesTheObjectThenTheValue_AndEachAccessorOnce() => AssertRunsAsync("""
        func Find(traced: System.Traced): System.Traced {
            Print("find")
            return traced
        }
        func Next(): Int {
            Print("next")
            return 5
        }
        func Main() {
            let traced = System.Traced()
            Find(traced).Value = Next()
            Print("-")
            Find(traced).Value += Next()
            Print("-")
            Find(traced).Value++
            Print("-")
            Print(Find(traced).Value--)
            Print("-")
            Print(--Find(traced).Value)
            Print("-")
            Traced.Shared = Next()
            Traced.Shared *= 2
            Print(Traced.Shared++ + 1)
        }
        """, """
        find
        next
        set 5
        -
        find
        get 5
        next
        set 10
        -
        find
        get 10
        set 11
        -
        find
        get 11
        set 10
        11
        -
        find
        get 10
        set 9
        9
        -
        next
        set 5
        get 5
        set 10
        get 10
        set 11
        11

        """, WithLibrary);

    [Fact]
    public Task CompoundAssignment_KeepsTheObject_WhenTheValueReplacesTheVariable() => AssertBodyRunsAsync("""
        var sb = System.Text.StringBuilder("abcd")
        let first = sb
        sb.Length -= if (true) { sb = System.Text.StringBuilder("x")
            2 } else { 0 }
        Print(first.ToString())
        Print(sb.ToString())
        sb.Length = if (true) { sb = System.Text.StringBuilder("yy")
            0 } else { 1 }
        Print(sb.ToString())
        var fields = Fields()
        let before = fields
        fields.Spot.X += if (true) { fields = Fields()
            3 } else { 0 }
        Print(before.Spot.X)
        Print(fields.Spot.X)
        """, "ab\nx\nyy\n3\n0\n");

    [Fact]
    public Task Increment_KeepsTheType_AndGivesTheOldOrTheNewValue() => AssertBodyRunsAsync("""
        let traced = Traced()
        traced.Narrow--
        Print(traced.Narrow)
        Print(traced.Narrow++)
        Print(++traced.Narrow)
        let fields = Fields()
        Print(--fields.Narrow)
        Print(fields.Narrow++)
        Print(fields.Narrow)
        let sb = System.Text.StringBuilder("abc")
        let old = sb.Length--
        Print(old)
        Print(--sb.Length)
        """, "255\n255\n1\n255\n255\n0\n3\n1\n");

    [Fact]
    public Task Override_WithOneAccessor_InheritsTheOther() => AssertBodyRunsAsync("""
        let traced = HalfTraced()
        traced.Value = 4
        traced.Value += 1
        Print(traced.Value)
        Print(traced.Narrow())
        """, "set 8\nget 8\nset 18\nget 18\n18\n7\n");

    [Fact]
    public Task Override_InheritsAnAccessor_PastAPropertyThatItCannotSee() => AssertBodyRunsAsync("""
        let traced = HalfHiding()
        traced.Value = 4
        Print(traced.Value)
        Print(traced.Narrow)
        traced.Value++
        Print(traced.Narrow)
        """, "get 0\n0\n4\nget 0\n1\n");

    [Fact]
    public Task MemberOfNull_Throws() => AssertNullReferenceAsync("Print(Box.Missing().Size)", "");

    [Fact]
    public Task AssignmentToAMemberOfNull_ThrowsAfterTheValueRan()
        => AssertNullReferenceAsync("Traced().Other.Value = Tell()", "value\n");

    private static async Task AssertNullReferenceAsync(string statement, string output)
    {
        var result = await RunAsync($$"""
            func Tell(): Int {
                Print("value")
                return 1
            }
            func Main() { {{statement}} }
            """, options: WithLibrary);

        Assert.IsType<NullReferenceException>(result.Exception);
        Assert.Equal(output, result.Output);
    }

    /// <summary>
    /// A default that is a .NET constant is computed by the function, as any that is not a
    /// literal, so C# cannot leave the argument out (rule 10.5.1).
    /// </summary>
    [Fact]
    public void ConstantAsADefault_IsNotOptionalForCSharp()
        => WithLoadedProgram("""
            func F(a: Int = Int.MaxValue, b: Int = 1) { }
            func Main() { F() }
            """, program => Assert.Equal([false, true], program.GetMethod("F")!.GetParameters().Select(static parameter => parameter.IsOptional)));

    [Theory]
    // A method is not a value.
    [InlineData("let f = System.Text.StringBuilder().ToString", "SILK2084 2:37: 'StringBuilder.ToString' is a method and must be called")]
    [InlineData("Print(Math.Max)", "SILK2084 2:12: 'Math.Max' is a method and must be called")]
    [InlineData("\"abc\".Trim.Length", "SILK2084 2:7: 'String.Trim' is a method and must be called")]
    [InlineData("HalfTraced().Narrow = 1", "SILK2024 2:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("Print(HalfTraced().Narrow)", "SILK2084 2:20: 'HalfTraced.Narrow' is a method and must be called")]
    // A property, field or constant cannot be called.
    [InlineData("Math.PI()", "SILK2058 2:6: 'PI' is a constant of type 'Double' and cannot be called")]
    [InlineData("Fields().Name()", "SILK2058 2:10: 'Name' is a field of type 'String' and cannot be called")]
    [InlineData("\"abc\".Length(1)", "SILK2058 2:7: 'Length' is a property of type 'Int' and cannot be called")]
    // The wrong kind.
    [InlineData("Print(System.Text.StringBuilder.Length)", "SILK2067 2:33: 'StringBuilder.Length' is not static; use it through a value of type 'StringBuilder'")]
    [InlineData("Fields.Name.Length", "SILK2067 2:8: 'Fields.Name' is not static; use it through a value of type 'Fields'")]
    [InlineData("Traced().Shared = 1", "SILK2072 2:10: 'Traced.Shared' is static; use it through the type 'Traced'")]
    [InlineData("Print(5.MaxValue)", "SILK2072 2:9: 'Int.MaxValue' is static; use it through the type 'Int'")]
    [InlineData("Print(Traced().Level)", "SILK2072 2:16: 'Traced.Level' is static; use it through the type 'Traced'")]
    // Members that are not there, or not public.
    [InlineData("Print(\"abc\".length)", "SILK2065 2:13: The type 'String' has no member named 'length'")]
    [InlineData("System.Text.StringBuilder().length = 1", "SILK2065 2:29: The type 'StringBuilder' has no member named 'length'")]
    // An indexer has no name in Silk.
    [InlineData("Print(Traced().Item)", "SILK2065 2:16: The type 'Traced' has no member named 'Item'")]
    [InlineData("Print(\"abc\".Chars)", "SILK2065 2:13: The type 'String' has no member named 'Chars'")]
    [InlineData("Print(DayOfWeek.value__)", "SILK2065 2:17: The type 'DayOfWeek' has no member named 'value__'")]
    [InlineData("Traced().Secret = 1", "SILK2066 2:10: 'Secret' is protected and cannot be used here")]
    [InlineData("Fields().Hidden++", "SILK2066 2:10: 'Hidden' is protected and cannot be used here")]
    // Members that need something the compiler does not have yet, or that Silk has no form for.
    [InlineData("Print(Traced().Reference)", "SILK2068 2:16: 'Traced.Reference' needs 'ref' returns, which is not yet supported by the compiler")]
    [InlineData("Traced().Reference = 1", "SILK2068 2:10: 'Traced.Reference' needs 'ref' returns, which is not yet supported by the compiler")]
    [InlineData("Traced().Function()", "SILK2068 2:10: 'Traced.Function' needs delegates, which is not yet supported by the compiler")]
    [InlineData("Print(Fields().Items)", "SILK2068 2:16: 'Fields.Items' needs generic types, which is not yet supported by the compiler")]
    [InlineData("Print(Fields.Buffer().Values)", "SILK2069 2:23: 'Buffer.Values' cannot be used from Silk because it uses a pointer")]
    [InlineData("Library.Changed = 1", "SILK2068 2:9: 'Library.Changed' needs events, which is not yet supported by the compiler")]
    [InlineData("Print(System.Collections.Generic.Comparer.Default)", "SILK2068 2:43: 'Comparer.Default' needs generic types, which is not yet supported by the compiler")]
    [InlineData("self = 1", "SILK2101 2:1: 'self' can be used only in a member of a type")]
    [InlineData("Print(\"abc\"?[0])", "SILK2005 2:7: An index access is not yet supported by the compiler")]
    [InlineData("Traced()?[0] = 1", "SILK2005 2:1: An index access is not yet supported by the compiler")]
    [InlineData("Print(\"abc\"?.Length)", "SILK2005 2:7: A member access is not yet supported by the compiler")]
    [InlineData("Traced()?.Value = 1", "SILK2005 2:1: A member access is not yet supported by the compiler")]
    [InlineData("Print(String.self)", "SILK2015 2:7: 'Type.self' is not yet supported by the compiler")]
    // Not a value, or none that a member can be used through.
    [InlineData("Traced.Level = 1", "SILK2064 2:1: 'Traced.Level' is a type and cannot be used as a value")]
    [InlineData("System.Text = 1", "SILK2074 2:1: 'System.Text' is a namespace and cannot be used as a value")]
    [InlineData("Console.WriteLine().Length = 1", "SILK2016 2:1: An expression of type 'Unit' does not produce a value")]
    public void MemberThatCannotBeUsed_IsAnError(string statement, string expected) => AssertErrors(statement, expected);

    [Theory]
    [InlineData("\"abc\".Length = 1", "SILK2085 2:7: Cannot assign to 'String.Length' because it has no setter")]
    [InlineData("\"abc\".Length += 1", "SILK2085 2:7: Cannot assign to 'String.Length' because it has no setter")]
    [InlineData("\"abc\".Length++", "SILK2085 2:7: Cannot assign to 'String.Length' because it has no setter")]
    [InlineData("Library.Calls = 1", "SILK2085 2:9: Cannot assign to 'Library.Calls' because its setter is private")]
    [InlineData("Traced().HiddenSetter = 1", "SILK2085 2:10: Cannot assign to 'Traced.HiddenSetter' because its setter is protected")]
    [InlineData("Traced().InitOnly = 1", "SILK2085 2:10: Cannot assign to 'Traced.InitOnly' because it can only be set while the object is created")]
    [InlineData("Int.MaxValue = 1", "SILK2085 2:5: Cannot assign to 'Int.MaxValue' because it is a constant")]
    [InlineData("--DayOfWeek.Friday", "SILK2085 2:13: Cannot assign to 'DayOfWeek.Friday' because it is a constant")]
    [InlineData("String.Empty = \"a\"", "SILK2085 2:8: Cannot assign to 'String.Empty' because it is a read-only field")]
    [InlineData("Fields().Name = \"a\"", "SILK2085 2:10: Cannot assign to 'Fields.Name' because it is a read-only field")]
    [InlineData("Spot(1).Start = 1", "SILK2085 2:9: Cannot assign to 'Spot.Start' because it is a read-only field")]
    [InlineData("Print(Traced().WriteOnly)", "SILK2086 2:16: Cannot read 'Traced.WriteOnly' because it has no getter")]
    [InlineData("Traced().WriteOnly += 1", "SILK2086 2:10: Cannot read 'Traced.WriteOnly' because it has no getter")]
    [InlineData("Traced().WriteOnly.ToString()", "SILK2086 2:10: Cannot read 'Traced.WriteOnly' because it has no getter")]
    [InlineData("Print(Traced().HiddenGetter)", "SILK2086 2:16: Cannot read 'Traced.HiddenGetter' because its getter is private")]
    public void MemberThatCannotBeReadOrAssigned_IsAnErrorWithItsReason(string statement, string expected) => AssertErrors(statement, expected);

    [Fact]
    public Task WriteOnlyProperty_IsAssigned() => AssertBodyRunsAsync("""
        let traced = Traced()
        traced.WriteOnly = 3
        traced.HiddenGetter = 4
        Print(traced.ReadHidden())
        """, "write 3\n4\n");

    [Theory]
    [InlineData("let p = Spot(1); p.X = 2", "SILK2087 2:20: Cannot change 'X' because 'p' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("let p = Spot(1); p.Y++", "SILK2087 2:20: Cannot change 'Y' because 'p' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("let l = Line(); l.From.X += 2", "SILK2087 2:24: Cannot change 'X' because 'l' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("var l = Line(); l.Fixed.X = 2", "SILK2087 2:25: Cannot change 'X' because 'Fixed' is a read-only field")]
    [InlineData("Fields.Origin.X = 2", "SILK2087 2:15: Cannot change 'X' because 'Origin' is a read-only field")]
    [InlineData("Spot(1).X = 2", "SILK2087 2:9: Cannot change 'X' because it belongs to a copy returned by a call")]
    [InlineData("Spot(1).Y = 2", "SILK2087 2:9: Cannot change 'Y' because it belongs to a copy returned by a call")]
    [InlineData("(true ? Spot(1) : Spot(2)).X = 2", "SILK2087 2:28: Cannot change 'X' because it belongs to a temporary copy")]
    [InlineData("Traced().Place.X = 1", "SILK2015 2:1: Changing a struct through a .NET property is not yet supported by the compiler")]
    [InlineData("Traced().Place.Y += 1", "SILK2015 2:1: Changing a struct through a .NET property is not yet supported by the compiler")]
    [InlineData("var l = Line(); l.To.X = 1", "SILK2015 2:17: Changing a struct through a .NET property is not yet supported by the compiler")]
    // The copy could never be stored back.
    [InlineData("Traced().FixedPlace.X = 1", "SILK2087 2:21: Cannot change 'X' because 'FixedPlace' has no setter")]
    [InlineData("Traced().FixedLine.From.X = 1", "SILK2087 2:25: Cannot change 'X' because 'FixedLine' has no setter")]
    [InlineData("Traced().FixedLine.To.X++", "SILK2087 2:23: Cannot change 'X' because 'FixedLine' has no setter")]
    [InlineData("Traced().InitPlace.X = 1", "SILK2087 2:20: Cannot change 'X' because 'InitPlace' can only be set while the object is created")]
    [InlineData("Traced().HiddenPlace.X += 1", "SILK2087 2:22: Cannot change 'X' because the setter of 'HiddenPlace' is private")]
    [InlineData("let l = Line(); l.To.X = 1", "SILK2087 2:22: Cannot change 'X' because 'l' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("Line().To.X = 1", "SILK2087 2:11: Cannot change 'X' because it belongs to a copy returned by a call")]
    // Of two reasons, the first from the left is given.
    [InlineData("let l = Line(); l.Fixed.X = 2", "SILK2087 2:25: Cannot change 'X' because 'l' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("Line().Fixed.X = 2", "SILK2087 2:14: Cannot change 'X' because it belongs to a copy returned by a call")]
    [InlineData("var l = Line(); l.FixedTo.X = 1", "SILK2087 2:27: Cannot change 'X' because 'FixedTo' has no setter")]
    [InlineData("let l = Line(); l.FixedTo.X = 1", "SILK2087 2:27: Cannot change 'X' because 'l' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("Line().FixedTo.X = 1", "SILK2087 2:16: Cannot change 'X' because it belongs to a copy returned by a call")]
    // A setter that does not change its struct can be used on any, so the copy could be stored back.
    [InlineData("let l = Line(); l.Shared.X = 1", "SILK2015 2:17: Changing a struct through a .NET property is not yet supported by the compiler")]
    public void StructThatMayNotChange_IsAnError(string statement, string expected) => AssertErrors(statement, expected);

    [Fact]
    public void ParameterThatIsAStruct_MayNotChange() => AssertDiagnostics(WithLibrary, """
        func F(p: System.Spot) { p.X = 1 }
        func Main() { }
        """, "SILK2087 1:28: Cannot change 'X' because 'p' is a parameter; copy it into a 'var' first");

    [Theory]
    [InlineData("Traced().Narrow = 1.5", "SILK2026 2:19: Cannot implicitly convert type 'Double' to 'UInt8' because the conversion could lose data; use 'ToUInt8()' to convert it")]
    [InlineData("Traced().Narrow = 256", "SILK2012 2:19: Integer literal '256' is out of range for type 'UInt8'")]
    [InlineData("Fields.Total = \"a\"", "SILK2009 2:16: Cannot convert type 'String' to 'Long'")]
    [InlineData("Traced().Narrow += 1", "SILK2026 2:1: Cannot implicitly convert type 'Int' to 'UInt8' because the conversion could lose data; use 'ToUInt8()' to convert it")]
    [InlineData("let b: Byte = Int.MaxValue", "SILK2026 2:15: Cannot implicitly convert type 'Int' to 'UInt8' because the conversion could lose data; use 'ToUInt8()' to convert it")]
    [InlineData("Traced().Narrow = Constants.Int32", "SILK2026 2:19: Cannot implicitly convert type 'Int' to 'UInt8' because the conversion could lose data; use 'ToUInt8()' to convert it")]
    [InlineData("DayOfWeek.Friday + 1", "SILK2020 2:18: Operator '+' cannot be applied to operands of type 'DayOfWeek' and 'Int'")]
    [InlineData("Traced().Other++", "SILK2021 2:15: Operator '++' cannot be applied to an operand of type 'Traced'")]
    [InlineData("Fields.SharedFlag++", "SILK2021 2:18: Operator '++' cannot be applied to an operand of type 'String'")]
    public void ValueThatDoesNotConvert_IsAnError(string statement, string expected) => AssertErrors(statement, expected);

    [Fact]
    public void ErrorsInTheValue_AreReportedWithThoseInTheTarget() => AssertErrors(
        "\"abc\".Length = nope",
        "SILK2085 2:7: Cannot assign to 'String.Length' because it has no setter",
        "SILK2001 2:16: The name 'nope' does not exist in the current context");

    [Fact]
    public void MemberOfAnUnassignedLocal_IsAnError() => AssertErrors("""
        let a: Traced; Print(a.Value)
        let b: Traced; b.Value = 1; Print(b.Value)
        var c: Spot; c.X = 1; Print(c.X)
        var d: Spot; d.X += 1
        let e: Fields; e.Spot.X++
        """,
        "SILK2030 2:22: Variable 'a' must be assigned before it is used",
        "SILK2030 3:16: Variable 'b' must be assigned before it is used",
        "SILK2030 4:14: Variable 'c' must be assigned before it is used",
        "SILK2030 5:14: Variable 'd' must be assigned before it is used",
        "SILK2030 6:16: Variable 'e' must be assigned before it is used");

    [Fact]
    public Task MembersOfPrimitives_AreThoseOfDotNet() => AssertBodyRunsAsync("""
        Print(Int.Parse("42") + 1)
        Print("abc".Substring(1))
        Print(true.ToString())
        Print(true)
        Print("abc".Substring(1).Length)
        """, "43\nbc\nTrue\ntrue\n2\n");

    [Fact]
    public Task ArgumentThatJumps_LeavesTheFunction() => AssertRunsAsync("""
        func F(jump: Bool): Double {
            return Math.Sqrt(if jump { return 1.5 } else { 16.0 })
        }
        func Main() {
            Print(F(true) + F(false))
            Environment.ExitCode = if true { return } else { 1 }
            Print("not reached")
        }
        """, "5.5\n");

    /// <summary>
    /// The object or address that is assigned is on the stack when the value leaves.
    /// </summary>
    [Fact]
    public Task AssignedValueThatJumps_LeavesTheMemberAsItWas() => AssertRunsAsync("""
        func F(fields: Fields, jump: Bool): Int {
            fields.Spot.X = if jump { return 1 } else { 3 }
            fields.Next = if jump { return 2 } else { fields }
            return fields.Spot.X
        }
        func Main() {
            let fields = Fields()
            Print(F(fields, true))
            Print(fields.Spot.X)
            Print(F(fields, false))
            for i in 1...4 {
                fields.Spot.X += if i == 2 { continue } else if i == 4 { break } else { i }
                Print(fields.Spot.X)
            }
            Print(fields.Spot.X)
        }
        """, "1\n0\n3\n4\n7\n7\n", WithLibrary);

    [Fact]
    public async Task ExitCode_IsThatOfTheProcess()
    {
        var assigned = await ProcessRunner.RunAsync("func Main() { Environment.ExitCode = 3 }");
        Assert.Equal((3, ""), (assigned.ExitCode, assigned.Error));

        var exited = await ProcessRunner.RunAsync("""
            func F(): Int {
                Environment.Exit(4)
                return 1
            }
            func Main() {
                Print(F())
            }
            """);
        Assert.Equal((4, "", ""), (exited.ExitCode, exited.Output, exited.Error));
    }
}
