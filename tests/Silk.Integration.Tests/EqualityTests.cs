using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>==</c> and <c>!=</c> on .NET values, which call <c>Equals</c> (rules 5.5.4 and 9.8), and
/// <c>===</c> and <c>!==</c>, which compare references (rule 5.5.6).
/// </summary>
public sealed class EqualityTests
{
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    private static void AssertErrors(string statement, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", expected);

    [Theory]
    [InlineData("Guid.Empty", "Guid()", true)]
    [InlineData("Guid.Empty", "Guid.NewGuid()", false)]
    [InlineData("Decimal(5)", "Decimal(5.0)", true)]
    [InlineData("TimeSpan.FromHours(1)", "TimeSpan.FromMinutes(60.0)", true)]
    [InlineData("DateTime(2024, 1, 15)", "DateTime(2024, 1, 16)", false)]
    [InlineData("Marker(1)", "Marker(1)", true)] // A struct without an Equals of its own
    [InlineData("Marker(1)", "Marker(2)", false)]
    [InlineData("DayOfWeek.Monday", "DayOfWeek.Monday", true)]
    [InlineData("DayOfWeek.Monday", "DayOfWeek.Friday", false)]
    [InlineData("Version(1, 2)", "Version(1, 2)", true)]
    [InlineData("Version(1, 2)", "Version(1, 3)", false)]
    [InlineData("Object()", "Object()", false)] // A class without an Equals of its own
    [InlineData("Tagged(\"a\")", "Tagged(\"a\")", false)]
    public Task ValuesOfOneType_AreComparedWithEquals(string left, string right, bool areEqual) => AssertBodyRunsAsync($$"""
        let a = {{left}}
        let b = {{right}}
        Print(a == b)
        Print(b == a)
        Print(a != b)
        Print(a == a)
        if a == b { Print("equal") } else { Print("different") }
        if a != b { Print("different") } else { Print("equal") }
        """, areEqual ? "true\ntrue\nfalse\ntrue\nequal\nequal\n" : "false\nfalse\ntrue\ntrue\ndifferent\ndifferent\n");

    [Theory]
    [InlineData("Any", "5", "Any", "5", true)]
    [InlineData("Any", "5", "Any", "5L", false)]
    [InlineData("Any", "\"ab\"", "Any", "\"a\" + 'b'", true)]
    [InlineData("Any", "Double.NaN", "Any", "Double.NaN", true)] // Unlike two Doubles
    [InlineData("Any", "DayOfWeek.Monday", "Any", "1", false)]
    [InlineData("Any", "5", "Int", "5", true)]
    [InlineData("Any", "5", "UInt8", "5", false)] // A UInt8 is not converted to Int here
    [InlineData("Any", "\"a\"", "String", "\"a\"", true)]
    [InlineData("Any", "true", "Bool", "false", false)]
    [InlineData("Any", "NInt(5)", "NInt", "NInt(5)", true)]
    [InlineData("Any", "Guid()", "Guid", "Guid()", true)]
    [InlineData("IComparable", "5", "IComparable", "5", true)]
    [InlineData("IComparable", "5", "Int", "5", true)]
    [InlineData("Enum", "DayOfWeek.Monday", "DayOfWeek", "DayOfWeek.Monday", true)]
    [InlineData("Enum", "DayOfWeek.Monday", "Enum", "ConsoleColor.DarkBlue", false)] // Both are 1
    [InlineData("ValueType", "5", "Int", "5", true)]
    [InlineData("INamed", "Marker(1)", "IRanked", "Marker(1)", true)]
    [InlineData("ITagged", "Tagged(\"a\")", "ITagged", "Tagged(\"a\")", true)] // ITagged is an IEquatable<ITagged>
    [InlineData("ITagged", "Tagged(\"a\")", "Tagged", "Tagged(\"b\")", false)]
    public Task ValueOfASubtype_IsComparedAsTheWiderType(string leftType, string left, string rightType, string right, bool areEqual)
        => AssertBodyRunsAsync($"""
            let a: {leftType} = {left}
            let b: {rightType} = {right}
            Print(a == b)
            Print(b == a)
            Print(a != b)
            Print(b != a)
            """, areEqual ? "true\ntrue\nfalse\nfalse\n" : "false\nfalse\ntrue\ntrue\n");

    [Theory]
    [InlineData("Any", "Object", "5")]
    [InlineData("Any", "Object", "Object()")]
    [InlineData("IComparable", "Comparable", "5")]
    [InlineData("Piece", "Piece", "Pawn()")]
    [InlineData("System.Text.StringBuilder", "Builder", "System.Text.StringBuilder()")]
    public Task Null_EqualsOnlyNull(string type, string member, string value) => AssertBodyRunsAsync($"""
        let none: {type} = Nulls.{member}()
        let other: {type} = Nulls.{member}()
        let some: {type} = {value}
        Print(none == other)
        Print(none != other)
        Print(none == some)
        Print(some == none)
        Print(none != some)
        Print(some != none)
        """, "true\nfalse\nfalse\nfalse\ntrue\ntrue\n");

    [Fact]
    public Task Equals_IsThatOfIEquatable_IfTheWiderTypeImplementsItForItself() => AssertBodyRunsAsync("""
        let coin = Coin(1)
        let rare = RareCoin(1)
        Print(coin == Coin(1))
        Print(coin == rare)
        Print(rare == rare)
        let held: Any = coin
        Print(held == rare)
        """, "Equals(Coin)\ntrue\nEquals(Coin)\ntrue\nEquals(object)\ntrue\nEquals(object)\ntrue\n");

    /// <summary>
    /// Null never calls <c>Equals</c>, whether it is a literal or a value.
    /// </summary>
    [Fact]
    public Task NullableObject_IsComparedWithEquals_IfBothArePresent() => AssertBodyRunsAsync("""
        let none: Coin? = null
        let coin: Coin? = Coin(1)
        let held: Any? = coin
        let same = coin
        Print("${coin == null} ${null != coin} ${none == null} ${coin === null}")
        Print("${none == coin} ${coin == none} ${none == none} ${none != Coin(1)} ${held == none}")
        Print(coin == Coin(1))
        Print(RareCoin(2) != coin)
        Print(held == coin)
        Print("${coin === same} ${coin === Coin(1)}")
        """, "false true true false\nfalse false true true false\nEquals(Coin)\ntrue\nEquals(Coin)\ntrue\nEquals(object)\ntrue\ntrue false\n");

    [Fact]
    public Task NullableStruct_IsComparedOnACopy_WithoutBoxing() => AssertBodyRunsAsync("""
        let a: Ticket? = Ticket(1)
        let b = Ticket(1)
        let none: Ticket? = null
        Print("${a == b} ${b != a} ${a == a} ${a == Ticket(2)} ${a == none} ${none == none} ${a == null}")
        Print(b.Uses)
        """, "true false true false false true false\n0\n");

    /// <summary>
    /// The operand that is null may be more than the literal, and either may jump.
    /// </summary>
    [Fact]
    public Task Operands_OfAComparisonWithNull_RunOnceFromLeftToRight() => AssertRunsAsync("""
        func Next(name: String, value: Int?): Int? {
            Print(name)
            return value
        }
        func Text(name: String): String? { Print(name); return name }
        func Is(name: String): Bool { Print(name); return true }
        func Early(c: Bool): Int {
            for i in 1...2 {
                if Next("in", null) == (c ? null : return 7) { continue }
                break
            }
            return 9
        }
        func Main() {
            Print(Next("a", 1) == (Is("b") ? null : null))
            Print((Is("c") ? null : null) != Text("d"))
            Print("${Next("e", 1) == 1} ${Next("f", 2) != Next("g", null)}")
            Print("${Early(false)}")
        }
        """, "a\nb\nfalse\nc\nd\ntrue\ne\nf\ng\ntrue true\nin\n7\n");

    [Fact]
    public Task Equals_IsThatOfTheLeftOperand() => AssertBodyRunsAsync("""
        let strict = Strict()
        let loose = Loose()
        Print(strict == loose)
        Print(loose == strict)
        """, "false\ntrue\n");

    [Fact]
    public Task Struct_IsComparedOnACopy_WithoutBoxing() => AssertBodyRunsAsync("""
        var a = Ticket(1)
        var b = Ticket(1)
        Print(a == b)
        Print(a != Ticket(2))
        Print(a.Uses + b.Uses)
        """, "true\ntrue\n0\n");

    [Fact]
    public Task Operands_AreEvaluatedOnce_FromLeftToRight() => AssertRunsAsync("""
        func Next(name: String): Any {
            Print(name)
            return name
        }
        func Main() {
            Print(Next("a") == Next("b"))
            Print(Next("c") != 1)
        }
        """, "a\nb\nfalse\nc\ntrue\n");

    [Theory]
    [InlineData("Early(true)", "in\nin\n9\n")]
    [InlineData("Early(false)", "in\n7\n")]
    public Task Operand_MayJump(string call, string expected) => AssertRunsAsync($$"""
        func Next(name: String): Any {
            Print(name)
            return name
        }
        func Early(c: Bool): Int {
            for i in 1...2 {
                if Next("in") == (c ? "in" : return 7) { continue }
                break
            }
            return 9
        }
        func Main() { Print({{call}}) }
        """, expected);

    [Fact]
    public Task ReferenceEquality_ComparesObjects() => AssertRunsAsync("""
        import System.Text
        func Main() {
            let a = Version(1, 2)
            let b = Version(1, 2)
            let c = a
            Print(a === b)
            Print(a !== b)
            Print(a === c)
            Print(a !== c)
            if a === c { Print("same") }
            if a !== b { Print("different") }

            // A class and its base class, an interface that it may implement, and two interfaces
            let pawn = Pawn()
            let piece: Piece = pawn
            let named: INamed = pawn
            let ranked: IRanked = Queen()
            Print(pawn === piece)
            Print(named === piece)
            Print(piece === ranked)
            Print(named === ranked)

            // Every conversion of a struct to an interface makes a new object.
            let marker = Marker(1)
            let first: INamed = marker
            let second: INamed = marker
            Print(first == second)
            Print(first === second)
            Print(Nulls.Piece() === Nulls.Comparable())
            Print(Nulls.Builder() === StringBuilder())
        }
        """, """
        false
        true
        true
        false
        same
        different
        true
        true
        false
        false
        true
        false
        true
        false

        """, WithLibrary);

    [Fact]
    public Task Arrays_AreComparedByReference_WithReferenceEqualityOrAsAnotherType() => AssertBodyRunsAsync("""
        let a = "ab".ToCharArray()
        let b = "ab".ToCharArray()
        Print(a === a)
        Print(a === b)
        let first: Any = a
        let second: Any = b
        let array: Array = a
        Print(first == first)
        Print(first == second)
        Print(first == a)
        Print(array == a)
        Print(array == b)
        Print(array === a)
        let words = "a b".Split(' ')
        Print(Arrays.Objects() === words) // .NET lets an Array<String> be an Array<Any>
        Print(Arrays.NestedObjects() !== Arrays.Nested())
        """, "true\nfalse\ntrue\nfalse\ntrue\ntrue\nfalse\ntrue\nfalse\ntrue\n");

    [Theory]
    [InlineData("a == b", "SILK2015 4:9: Comparing arrays with '==' is not yet supported by the compiler")]
    [InlineData("a != b", "SILK2015 4:9: Comparing arrays with '!=' is not yet supported by the compiler")]
    [InlineData("when a { b -> 1; else -> 2 }", "SILK2015 4:16: Comparing arrays with '==' is not yet supported by the compiler")]
    [InlineData("Nulls.Texts() == \"a\".Split(' ')", "SILK2015 4:21: Comparing arrays with '==' is not yet supported by the compiler")] // One says nothing about null
    public void EqualityOfArrays_IsNotYetSupported(string expression, string expected) => AssertDiagnostics(WithLibrary, $$"""
        func Main() {
            let a = "ab".ToCharArray()
            let b = "ab".ToCharArray()
        Print({{expression}})
        }
        """, expected);

    [Theory]
    [InlineData("Guid() == 1", 14, "==", "Guid", "Int")]
    [InlineData("1 != Guid()", 9, "!=", "Int", "Guid")]
    [InlineData("DayOfWeek.Monday == 1", 24, "==", "DayOfWeek", "Int")]
    [InlineData("DayOfWeek.Monday == ConsoleColor.Red", 24, "==", "DayOfWeek", "ConsoleColor")]
    [InlineData("Decimal(1) == 1.0", 18, "==", "Decimal", "Double")]
    [InlineData("Pawn() == Queen()", 14, "==", "Pawn", "Queen")]
    [InlineData("Pawn() != \"a\"", 14, "!=", "Pawn", "String")]
    [InlineData("Upcasts.Named == Nulls.Comparable()", 21, "==", "INamed", "IComparable")]
    [InlineData("Arrays.Numbers() == \"ab\".ToCharArray()", 24, "==", "Array<Int>", "Array<Char>")]
    [InlineData("Arrays.Numbers() == 1", 24, "==", "Array<Int>", "Int")]
    [InlineData("\"a\" === \"a\"", 11, "===", "String", "String")]
    [InlineData("Object() === Object()", 16, "===", "Any", "Any")]
    [InlineData("Object() !== Pawn()", 16, "!==", "Any", "Pawn")]
    [InlineData("Guid() === Guid()", 14, "===", "Guid", "Guid")]
    [InlineData("DayOfWeek.Monday !== DayOfWeek.Monday", 24, "!==", "DayOfWeek", "DayOfWeek")]
    [InlineData("NInt(1) === NInt(1)", 15, "===", "NInt", "NInt")]
    [InlineData("1.5 === 1.5", 11, "===", "Double", "Double")]
    [InlineData("Marker(1) === Upcasts.Named", 17, "===", "Marker", "INamed")]
    [InlineData("Pawn() === Queen()", 14, "===", "Pawn", "Queen")]
    [InlineData("Pawn() === Nulls.Comparable()", 14, "===", "Pawn", "IComparable")] // Pawn is sealed
    [InlineData("Arrays.Numbers() === \"ab\".ToCharArray()", 24, "===", "Array<Int>", "Array<Char>")]
    [InlineData("Arrays.Numbers() === Arrays.Objects()", 24, "===", "Array<Int>", "Array<Any>")] // An Int is no object
    [InlineData("Arrays.Numbers() === Nulls.Comparable()", 24, "===", "Array<Int>", "IComparable")]
    [InlineData("Arrays.NestedNumbers() === Arrays.NestedObjects()", 30, "===", "Array<Array<Int>>", "Array<Array<Any>>")]
    [InlineData("Person().Parts() == \"a\".Split(' ')", 24, "==", "Array<String?>", "Array<String>")] // Rule 10.1.4
    public void OtherOperands_AreAnError(string expression, int column, string op, string left, string right)
        => AssertErrors($"Print({expression})", $"SILK2020 2:{column}: Operator '{op}' cannot be applied to operands of type '{left}' and '{right}'");

    [Fact]
    public void ValueThatIsUnrelatedToTheSubject_IsAnError() => AssertErrors(
        "when DayOfWeek.Monday { 1 -> Print(1) }",
        "SILK2020 2:25: Operator '==' cannot be applied to operands of type 'DayOfWeek' and 'Int'");

    [Fact]
    public Task When_ComparesItsSubjectWithEquals() => AssertRunsAsync("""
        func Kind(day: DayOfWeek): String = when day {
            DayOfWeek.Saturday, DayOfWeek.Sunday -> "weekend"
            DayOfWeek.Monday -> "monday"
            else -> "weekday"
        }
        func Name(value: Any): String = when value {
            1 -> "one"
            "a" -> "letter"
            Guid.Empty -> "empty"
            else -> "other"
        }
        func Main() {
            Print(Kind(DayOfWeek.Sunday) + " " + Kind(DayOfWeek.Monday) + " " + Kind(DayOfWeek.Friday))
            Print(Name(1) + " " + Name("a") + " " + Name(Guid()) + " " + Name(1L) + " " + Name(Nulls.Object()))
            when Version(1, 2) { Version(1, 2) -> Print("found") }
        }
        """, "weekend monday weekday\none letter empty other other\nfound\n", WithLibrary);

    [Fact]
    public void WhenOnAnEnum_NeedsElseAsAnExpression() => AssertErrors(
        "let x = when DayOfWeek.Monday { DayOfWeek.Monday -> 1 }",
        "SILK2042 2:9: 'when' must have an 'else' branch when its value is used, unless its entries cover every value");

    [Fact]
    public Task HasFlag_TestsAFlagsEnum() => AssertRunsAsync("""
        import System.Globalization
        func Main() {
            let styles = NumberStyles.Integer
            Print(styles.HasFlag(NumberStyles.AllowLeadingSign))
            Print(styles.HasFlag(NumberStyles.AllowHexSpecifier))
        }
        """, "true\nfalse\n");
}
