using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The type <c>Any</c>, and the implicit conversions to it, to base classes and to interfaces,
/// which box a value type.
/// </summary>
public sealed class ReferenceConversionTests
{
    private static Task AssertProgramRunsAsync(string source, string expectedOutput) => AssertRunsAsync(source, expectedOutput, WithLibrary);

    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertProgramRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput);

    /// <summary>
    /// Asserts that <paramref name="statement"/>, on line 2, has exactly the errors <paramref name="expected"/>.
    /// </summary>
    private static void AssertErrors(string statement, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", expected);

    [Theory]
    [InlineData("42", "Int32 42")]
    [InlineData("42L", "Int64 42")]
    [InlineData("5000000000", "Int64 5000000000")]
    [InlineData("'x'", "Char x")]
    [InlineData("true", "Boolean True")]
    [InlineData("\"text\"", "String text")]
    [InlineData("DayOfWeek.Friday", "DayOfWeek Friday")]
    [InlineData("Guid()", "Guid 00000000-0000-0000-0000-000000000000")]
    [InlineData("NInt(5)", "IntPtr 5")]
    [InlineData("Version(1, 2)", "Version 1.2")]
    [InlineData("\"ab\".ToCharArray()", "Char[] System.Char[]")]
    [InlineData("Described.Make()", "Item an item")]
    public Task EveryValue_ConvertsToAny(string value, string expected) => AssertBodyRunsAsync($"""
        let a: Any = {value}
        Print(a.GetType().Name + " " + a.ToString())
        """, $"{expected}\n");

    [Fact]
    public Task Any_IsWrittenWhereverATypeIs() => AssertProgramRunsAsync("""
        func Same(first: Any, second: System.Object = "x"): Any = first.Equals(second) ? "same" : first
        func Block(value: Object): Any { return value }
        func Main() {
            var a: Any = "x"
            Print(Same(a).ToString())
            a = 5
            Print(Same(a).ToString())
            Print(Same(a, 5).ToString())
            let b = Block(1.5)
            Print(b.GetType().Name)
        }
        """, "same\n5\nsame\nDouble\n");

    [Fact]
    public Task Any_HasTheMembersOfObject() => AssertBodyRunsAsync("""
        let a: Any = "ab"
        let b: Any = a
        Print(a.Equals("ab"))
        Print(a.GetHashCode() == "ab".GetHashCode())
        Print(a.ToString())
        Print(a.GetType().Name)
        Print(Object.ReferenceEquals(a, b))
        Print(Any.ReferenceEquals(1, 1))
        Print(Object.Equals(1, 1))
        """, "true\ntrue\nab\nString\ntrue\nfalse\ntrue\n");

    [Fact]
    public Task StaticMemberOfObject_IsFoundThroughEveryType() => AssertBodyRunsAsync("""
        Print(Circle.ReferenceEquals("a", 1))
        Print(GenericDerived.ReferenceEquals("a", 1))
        Print(ILeaf.ReferenceEquals("a", 1))
        """, "false\nfalse\nfalse\n");

    [Fact]
    public Task Value_ConvertsWhereverItIsUsed() => AssertProgramRunsAsync("""
        import System.IO
        func Read(stream: Stream): Bool = stream.CanRead
        func Make(): Stream = MemoryStream()
        func MakeInBlock(): INamed { return Pawn() }
        func Name(named: INamed = Marker(3)): String = named.Name
        func Main() {
            let stream: Stream = MemoryStream()
            var named: INamed = Piece()
            named = Queen()
            Print(Read(MemoryStream()) && Read(stream) && Read(Make()))
            Print(named.Name + MakeInBlock().Name + Name() + Name(Pawn()))
            Upcasts.Named = Marker(1)
            Upcasts.Value = 5
            Print(Upcasts.Named.Name + Upcasts.Value.ToString())
        }
        """, "true\nQueenPawnMarkerPawn\nMarker5\n");

    [Fact]
    public Task Value_ConvertsToEveryTypeAboveItsOwn() => AssertBodyRunsAsync("""
        let queen: IRanked = Queen()
        let named: INamed = queen
        let piece: INamed = Pawn()
        Print(named.Name + piece.Name)
        let number: IComparable = 5
        Print(number.CompareTo(3))
        let text: ICloneable = "abc"
        Print(text.Clone().ToString())
        let day: Enum = DayOfWeek.Friday
        let value: ValueType = day
        let formattable: IFormattable = DayOfWeek.Monday
        Print(day.ToString() + value.ToString() + formattable.ToString())
        let letters: Array = "abc".ToCharArray()
        let list: System.Collections.IList = "ab".ToCharArray()
        Print(letters.Length + list.IndexOf('b'))
        """, "QueenPawn\n1\nabc\nFridayFridayMonday\n4\n");

    [Fact]
    public Task Boxing_CopiesTheValue() => AssertBodyRunsAsync("""
        var token = Marker(1)
        let ranked: IRanked = token
        token.Rank = 2
        Print(token.Rank)
        Print(ranked.Rank)
        """, "2\n1\n");

    [Theory]
    [InlineData("let i: Int = Object()", "SILK2009 2:14: Cannot convert type 'Any' to 'Int'")]
    [InlineData("let s: String = Object()", "SILK2009 2:17: Cannot convert type 'Any' to 'String'")]
    [InlineData("let c: IComparable = Object()", "SILK2009 2:22: Cannot convert type 'Any' to 'IComparable'")]
    [InlineData("let p: Pawn = Piece()", "SILK2009 2:15: Cannot convert type 'Piece' to 'Pawn'")]
    [InlineData("let q: Queen = Pawn()", "SILK2009 2:16: Cannot convert type 'Pawn' to 'Queen'")]
    [InlineData("let r: IRanked = Upcasts.Named", "SILK2009 2:18: Cannot convert type 'INamed' to 'IRanked'")]
    [InlineData("let r: IRanked = Pawn()", "SILK2009 2:18: Cannot convert type 'Pawn' to 'IRanked'")]
    [InlineData("let i: Int = DayOfWeek.Monday", "SILK2009 2:14: Cannot convert type 'DayOfWeek' to 'Int'")]
    [InlineData("let d: DayOfWeek = 1", "SILK2009 2:20: Cannot convert type 'Int' to 'DayOfWeek'")]
    [InlineData("let a: Array = \"abc\"", "SILK2009 2:16: Cannot convert type 'String' to 'Array'")]
    [InlineData("let a: Any = Print(1)", "SILK2016 2:14: An expression of type 'Unit' does not produce a value")]
    [InlineData("Upcasts.Named = 5", "SILK2009 2:17: Cannot convert type 'Int' to 'INamed'")]
    [InlineData("Upcasts.Tie(5, 6)", "SILK2055 2:9: No overload of 'Upcasts.Tie' accepts these arguments")]
    [InlineData("Described.Make().Equals(Print(1))", "SILK2016 2:25: An expression of type 'Unit' does not produce a value")]
    public void OtherConversion_IsAnError(string statement, string expected) => AssertErrors(statement, expected);

    [Theory]
    [InlineData("a.MemberwiseClone()", "SILK2066 3:3: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("a.Finalize()", "SILK2066 3:3: 'Finalize' is protected and cannot be used here")]
    [InlineData("a.Length", "SILK2065 3:3: The type 'Any' has no member named 'Length'")]
    [InlineData("a.ReferenceEquals(a, a)", "SILK2072 3:3: 'Any.ReferenceEquals' is static; use it through the type 'Any'")]
    [InlineData("Print(a < a)", "SILK2020 3:9: Operator '<' cannot be applied to operands of type 'Any' and 'Any'")]
    [InlineData("Print(5 + a)", "SILK2020 3:9: Operator '+' cannot be applied to operands of type 'Int' and 'Any'")]
    public void OtherUseOfAny_IsAnError(string statement, string expected)
        => AssertDiagnostics($"func Main() {{\nlet a: Any = 1\n{statement}\n}}", expected);

    [Fact]
    public void FunctionsOfAnyAndObject_AreDuplicates() => AssertDiagnostics("""
        func F(value: Any) { }
        func F(value: System.Object) { }
        func Main() { }
        """, "SILK2054 2:6: Function 'F(Any)' is already declared; overloads must differ in parameter types");

    [Theory]
    [InlineData("? MemoryStream() : Stream.Null", "Stream")]
    [InlineData("? Stream.Null : MemoryStream()", "Stream")]
    public Task Branches_HaveTheTypeThatTheOtherConvertsTo(string branches, string type) => AssertRunsAsync($$"""
        import System.IO
        func Test(c: Bool) {
            let stream = c {{branches}}
            Print(stream.CanRead)
        }
        func Main() {
            Test(true)
            Test(false)
            let checked: {{type}} = true {{branches}}
            checked.Dispose()
        }
        """, "true\ntrue\n");

    [Fact]
    public Task Branches_OfIntAndAny_AreAny() => AssertBodyRunsAsync("""
        let a: Any = "x"
        let b = false ? a : 1
        Print(b.GetType().Name)
        Print((if true { 'c' } else { a }).GetType().Name)
        Print((when 2 { 1 -> a; else -> 1.5 }).GetType().Name)
        """, "Int32\nChar\nDouble\n");

    [Fact]
    public Task Branches_ConvertToTheExpectedType_WithoutACommonOne() => AssertProgramRunsAsync("""
        func Pick(n: Int): INamed = when n { 0 -> Pawn(); 1 -> Queen(); else -> Marker(1) }
        func Compare(c: Bool, d: Bool): IComparable = c ? 1 : d ? "a" : 2.5
        func Day(c: Bool): Enum = c ? DayOfWeek.Monday : ConsoleColor.Red
        func Items(c: Bool): Array = c ? "ab".ToCharArray() : Guid().ToByteArray()
        func Each(c: Bool): System.Collections.IEnumerable = c ? "ab".ToCharArray() : "ab"
        func Early(c: Bool): INamed { return c ? Pawn() : return Queen() }
        func Main() {
            Print(Pick(0).Name + Pick(1).Name + Pick(2).Name)
            Print(Compare(true, true).GetType().Name + Compare(false, true).GetType().Name + Compare(false, false).GetType().Name)
            Print(Day(true).ToString() + Day(false).ToString())
            Print(Items(true).Length + Items(false).Length)
            Print(Each(true).ToString() + Each(false).ToString())
            Print(Early(true).Name + Early(false).Name)
            Print(Upcasts.TypeOf(false ? Pawn() : 5))
            Print("${(if true { Pawn() } else { Upcasts.Named }).Name}!")
        }
        """, "PawnQueenMarker\nInt32StringDouble\nMondayRed\n18\nSystem.Char[]ab\nPawnQueen\nInt32\nPawn!\n");

    [Theory]
    [InlineData("true ? 1 : \"a\"", "SILK2034 2:14: The branches of '? :' have incompatible types 'Int' and 'String'")]
    [InlineData("true ? Pawn() : Queen()", "SILK2034 2:14: The branches of '? :' have incompatible types 'Pawn' and 'Queen'")]
    [InlineData("true ? (true ? Pawn() : Piece()) : \"a\"", "SILK2034 2:14: The branches of '? :' have incompatible types 'Piece' and 'String'")]
    [InlineData("true ? (true ? 'a' : 2.GetHashCode()) : 1.5", "SILK2034 2:14: The branches of '? :' have incompatible types 'Char' and 'Double'")]
    public void Branches_WithoutACommonType_AreAnError(string value, string expected) => AssertErrors($"let x = {value}", expected);

    [Fact]
    public Task Overload_WithTheMoreSpecificType_IsChosen() => AssertProgramRunsAsync("""
        func Take(value: Any): String = "any"
        func Take(value: INamed): String = "named"
        func Take(value: IRanked): String = "ranked"
        func Main() {
            Print(Take(Pawn()) + " " + Take(Queen()) + " " + Take(Marker(1)) + " " + Take(1))
            Print(Upcasts.Choose(Pawn()))
            Print(Upcasts.Choose("text"))
            Print(Upcasts.Choose(5))
            Print(System.Text.StringBuilder().Append(Version(1, 2)).ToString())
            Console.WriteLine(DayOfWeek.Monday)
        }
        """, "named ranked ranked any\npiece Pawn\nobject String\nlong 5\n1.2\nMonday\n");

    [Fact]
    public void Overloads_OfUnrelatedTypes_AreAmbiguous() => AssertErrors(
        "Upcasts.Tie(Queen())", "SILK2056 2:9: The call to 'Upcasts.Tie' is ambiguous between 2 overloads");

    [Theory]
    [InlineData("Int", "1", "1")]
    [InlineData("Int", "'a'", "97")]
    [InlineData("Float", "1.5f", "1.5")]
    [InlineData("UInt8", "7", "7")]
    public Task NumericArgument_OfADotNetMethod_Widens(string type, string value, string expected) => AssertBodyRunsAsync($"""
        let value: {type} = {value}
        Print(Upcasts.TakesDouble(value))
        Print(Upcasts.TakesDouble(3))
        """, $"{expected}\n3\n");

    [Theory]
    [InlineData("Upcasts.TakesDouble(5L)", "SILK2026 2:21: Cannot implicitly convert type 'Long' to 'Double' because the conversion could lose data; use 'ToDouble()' to convert it")]
    [InlineData("Upcasts.TakesDouble('a')", "SILK2007 2:21: Argument for parameter 'value' of 'Upcasts.TakesDouble': cannot convert type 'Char' to 'Double'")]
    [InlineData("let b: UInt8 = 1; let i: Int = b", "SILK2026 2:32: Cannot implicitly convert type 'UInt8' to 'Int' because signed and unsigned integers do not mix; use 'ToInt()' to convert it")]
    public void NumericArgument_ThatCouldLoseData_IsAnError(string statement, string expected) => AssertErrors(statement, expected);

    /// <summary>C# casts between an enum and a number.</summary>
    [Theory]
    [InlineData("DayOfWeek.Monday as Int", "SILK2275 2:26: A value of type 'DayOfWeek' can never be a 'Int'")]
    [InlineData("1 as DayOfWeek", "SILK2275 2:11: A value of type 'Int' can never be a 'DayOfWeek'")]
    public void CastBetweenAnEnumAndANumber_IsAnError(string value, string expected) => AssertErrors($"let x = {value}", expected);

    [Fact]
    public Task EnumMembersAndNestedTypes_AreFound() => AssertProgramRunsAsync("""
        func Folder(folder: Environment.SpecialFolder = Environment.SpecialFolder.UserProfile): Int
            = Environment.GetFolderPath(folder).Length
        func Main() {
            Print(Folder() > 0)
            Print(Convert.ToInt32(DayOfWeek.Friday))
            let level: Traced.Level = Traced.Level.High
            Print(level.ToString())
        }
        """, "true\n5\nHigh\n");

    [Fact]
    public Task DotNetTypes_AreTypesOfSilkFunctions() => AssertProgramRunsAsync("""
        func Later(date: DateTime, days: TimeSpan = TimeSpan(1, 0, 0, 0)) = date.Add(days)
        func Year(date: DateTime = DateTime(2024, 12, 31), suffix: String = "!"): String = date.Year.ToString() + suffix
        func Main() {
            let next = Later(DateTime(2024, 12, 31))
            Print(Year(next) + Year() + Year(suffix: "?"))
        }
        """, "2025!2024!2024?\n");
}
