using System.Collections;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Structs that the program declares are compared by their properties: by <c>==</c> and
/// <c>!=</c>, by <c>Equals</c> and when they are boxed, with hash codes that agree (rule 4.4.5).
/// </summary>
public sealed class StructEqualityTests
{
    private const string Point = "struct Point(let X: Int, let Y: Int)";

    [Fact]
    public Task Structs_AreEqualOnlyWhenEveryPropertyIs() => AssertRunsAsync($$"""
        {{Point}}
        func Main() {
            let p = Point(1, 2)
            Print("${p == Point(1, 2)} ${p == Point(1, 3)} ${p == Point(3, 2)}")
            Print("${p != Point(1, 2)} ${p != Point(1, 3)} ${p != Point(3, 2)}")
            if p == p { Print("equal") }
        }
        """, "true false false\nfalse true true\nequal\n");

    [Theory]
    [InlineData("Bool", "true", "false")]
    [InlineData("Char", "'a'", "'b'")]
    [InlineData("Int8", "-1", "1")]
    [InlineData("UInt8", "255", "254")]
    [InlineData("Int16", "-1", "1")]
    [InlineData("UInt16", "65535", "1")]
    [InlineData("Int", "1", "2")]
    [InlineData("UInt32", "1", "2")]
    [InlineData("Long", "4294967296L", "0L")] // Alike in their low 32 bits
    [InlineData("UInt64", "4294967296L.ToUInt64()", "0")]
    [InlineData("NInt", "NInt(1)", "NInt(2)")]
    [InlineData("NUInt", "NUInt(1.ToUInt32())", "NUInt(2.ToUInt32())")]
    [InlineData("Float", "1.5f", "1.25f")]
    [InlineData("Double", "1.5", "1.25")]
    [InlineData("Double", "Double.NaN", "1.0")]
    [InlineData("String", "\"a\" + 'b'", "\"b\"")] // Not the same object each time
    [InlineData("String", "Nulls.Text()", "\"a\"")]
    [InlineData("Any", "5", "5L")]
    [InlineData("Any", "\"a\" + 'b'", "\"b\"")]
    [InlineData("Any", "Nulls.Object()", "5")]
    [InlineData("Any", "Point(1, 2)", "Point(1, 3)")]
    [InlineData("Point", "Point(1, 2)", "Point(1, 3)")]
    [InlineData("DayOfWeek", "DayOfWeek.Monday", "DayOfWeek.Friday")]
    [InlineData("Guid", "Guid()", "Guid.NewGuid()")]
    [InlineData("Marker", "Marker(1)", "Marker(2)")] // A struct without an Equals of its own
    [InlineData("Version", "Version(1, 2)", "Version(1, 3)")]
    [InlineData("Piece", "Nulls.Piece()", "Pawn()")]
    [InlineData("IComparable", "5", "6")]
    public Task Property_IsComparedByTheRulesOfItsType(string type, string value, string other) => AssertRunsAsync($$"""
        {{Point}}
        struct S(let Before: Int, let V: {{type}}, var After: Int)
        func Main() {
            let s = S(0, {{value}}, 0)
            let same = S(0, {{value}}, 0)
            let other = S(0, {{other}}, 0)
            Print("${s == same} ${same == s} ${s == s} ${s.GetHashCode() == same.GetHashCode()}")
            Print("${s == other} ${other == s} ${s == S(1, {{value}}, 0)} ${s == S(0, {{value}}, 1)}")
        }
        """, "true true true true\nfalse false false false\n", WithLibrary);

    /// <summary>
    /// Null equals null and nothing else, and values are compared as without the <c>?</c>. The struct, <c>==</c> on the property
    /// and the value held as <c>Any?</c> agree, except that only for <c>==</c> on the property a <c>NaN</c> differs from a <c>NaN</c>.
    /// </summary>
    [Theory]
    [InlineData("String?", "\"a\" + 'b'", "\"\"")]
    [InlineData("Int?", "1", "0")]
    [InlineData("Int?", "0", "1")]
    [InlineData("UInt8?", "255", "0")]
    [InlineData("Bool?", "true", "false")]
    [InlineData("Char?", "'a'", "'b'")]
    [InlineData("NInt?", "NInt(1)", "NInt(0)")]
    [InlineData("Double?", "Double.NaN", "0.0")]
    [InlineData("Float?", "Float.NaN", "0.0f")]
    [InlineData("DayOfWeek?", "DayOfWeek.Monday", "DayOfWeek.Sunday")]
    [InlineData("Guid?", "Guid.Empty", "Guid.NewGuid()")]
    [InlineData("Marker?", "Marker(1)", "Marker(0)")] // A struct without an Equals of its own
    [InlineData("Point?", "Point(1, 2)", "Point(0, 0)")]
    [InlineData("Version?", "Version(1, 2)", "Version(1, 3)")]
    [InlineData("IComparable?", "5", "6")]
    [InlineData("Any?", "5", "5L")]
    [InlineData("Any?", "Point(1, 2)", "Point(1, 3)")]
    [InlineData("Shape?", "Origin", "Tile()")]
    public Task NullableProperty_EqualsTheSameValueOrNull(string type, string value, string other) => AssertRunsAsync($$"""
        {{Point}}
        interface Shape
        class Tile : Shape
        let Origin = Tile()
        struct S(let Before: Int?, let V: {{type}}, var After: String?)
        func Main() {
            let s = S(null, {{value}}, null)
            let same = S(null, {{value}}, null)
            let none = S(null, null, null)
            Print("${s == same} ${s.GetHashCode() == same.GetHashCode()} ${s == S(null, {{other}}, null)}")
            Print("${none == S(null, null, null)} ${none.GetHashCode() == S(null, null, null).GetHashCode()} ${none != S(null, null, null)}")
            Print("${none == s} ${s == none} ${none == S(null, {{other}}, null)} ${s == S(1, {{value}}, null)} ${s == S(null, {{value}}, "")}")
            let any: Any = none
            Print("${any == none} ${any.Equals(s)} ${none.Copy(V: {{value}}) == s} ${s.Copy(V: null) == none}")
            Print("${s.V == same.V} ${s.V != same.V} ${s.V == none.V} ${none.V == same.V} ${none.V == null} ${null != s.V}")
            let held: Any? = s.V
            let nothing: Any? = none.V
            Print("${held == same.V} ${same.V != held} ${held == none.V} ${nothing == none.V} ${nothing == null}")
        }
        """, "true true false\ntrue true false\nfalse false false false false\ntrue false true true\n"
             + (value.EndsWith("NaN", StringComparison.Ordinal) ? "false true" : "true false") + " false false true true\n"
             + "true false false true true\n", WithLibrary);

    /// <summary>
    /// A nullable .NET struct is compared by <c>IEquatable</c>, on a copy and without a box, as <c>==</c> compares it.
    /// </summary>
    [Fact]
    public Task NullableDotNetStruct_IsNotBoxedToCompareIt() => AssertRunsAsync("""
        struct S(let Held: Ticket?)
        func Main() {
            let s = S(Ticket(1))
            Print("${s == S(Ticket(1))} ${s == S(Ticket(2))} ${s == S(null)} ${s.GetHashCode() == S(Ticket(1)).GetHashCode()}")
            Print("${s.Held == S(Ticket(1)).Held} ${s.Held == null}")
        }
        """, "true false false true\ntrue false\n", WithLibrary);

    [Theory]
    [InlineData("Double", "0.0", "-0.0")]
    [InlineData("Float", "0.0f", "-0.0f")]
    [InlineData("Double", "Double.NaN", "BitConverter.Int64BitsToDouble(9221120237041090561L)")]
    [InlineData("Float", "Float.NaN", "BitConverter.Int32BitsToSingle(2143289345)")]
    [InlineData("Double?", "0.0", "-0.0")]
    [InlineData("Float?", "0.0f", "-0.0f")]
    [InlineData("Double?", "Double.NaN", "BitConverter.Int64BitsToDouble(9221120237041090561L)")]
    [InlineData("Float?", "Float.NaN", "BitConverter.Int32BitsToSingle(2143289345)")]
    public Task FloatingPointProperties_ThatAreEqualByEquals_HaveEqualHashCodes(string type, string value, string other) => AssertRunsAsync($$"""
        struct S(let V: {{type}})
        struct Outer(let Inner: S)
        func Main() {
            let s = Outer(S({{value}}))
            let other = Outer(S({{other}}))
            Print("${s == other} ${s != other} ${s.Equals(other)} ${s.GetHashCode() == other.GetHashCode()}")
            let held: Any? = s
            Print("${held == other} ${held != other}")
        }
        """, "true false true true\ntrue false\n");

    [Theory]
    [InlineData("Point(1, 2)", "true")]
    [InlineData("Point(2, 1)", "false")]
    public Task EveryWayToCompare_GivesTheSameAnswer(string other, string areEqual) => AssertRunsAsync($$"""
        {{Point}}
        func Main() {
            let p = Point(1, 2)
            let q = {{other}}
            let a: Any = p
            let b: Any = q
            let v: ValueType = q
            Print("${p == q} ${p.Equals(q)} ${p.Equals(b)} ${a == b} ${a.Equals(b)} ${a.Equals(q)}")
            Print("${p == b} ${a == q} ${p == v} ${v == p} ${Object.Equals(p, q)}")
        }
        """, $"{areEqual} {areEqual} {areEqual} {areEqual} {areEqual} {areEqual}\n{areEqual} {areEqual} {areEqual} {areEqual} {areEqual}\n");

    [Fact]
    public Task Equals_WithAValueOfAnotherType_IsFalse() => AssertRunsAsync($$"""
        {{Point}}
        struct Other(let X: Int, let Y: Int)
        func Main() {
            let p = Point(1, 2)
            let a: Any = Other(1, 2)
            Print("${p.Equals("x")} ${p.Equals(1)} ${p.Equals(Other(1, 2))} ${p == a} ${p.Equals(Nulls.Object())}")
        }
        """, "false false false false false\n", WithLibrary);

    [Fact]
    public Task HashCode_DependsOnEveryPropertyAndItsPosition() => AssertRunsAsync($$"""
        {{Point}}
        func Main() {
            let hash = Point(1, 2).GetHashCode()
            Print(hash == Point(1, 2).GetHashCode())
            Print("${hash == Point(2, 1).GetHashCode()} ${hash == Point(1, 3).GetHashCode()} ${hash == Point(0, 2).GetHashCode()}")
        }
        """, "true\nfalse false false\n");

    [Fact]
    public Task NineProperties_AreAllComparedAndHashed() => AssertRunsAsync("""
        struct S(let A: Int, let B: Int, let C: Int, let D: Int, let E: Int, let F: Int, let G: Int, let H: Int, let I: String)
        func Make(changed: Int): S
            = S(One(changed, 1), One(changed, 2), One(changed, 3), One(changed, 4), One(changed, 5), One(changed, 6), One(changed, 7), One(changed, 8), changed == 9 ? "a" : "b")
        func One(changed: Int, position: Int): Int = changed == position ? 1 : 0
        func Main() {
            Print("${Make(0) == Make(0)} ${Make(0).GetHashCode() == Make(0).GetHashCode()}")
            for i in 1...9 {
                if Make(0) == Make(i) { Print("equal without $i") }
                if Make(0).GetHashCode() == Make(i).GetHashCode() { Print("hashed without $i") }
            }
        }
        """, "true true\n");

    [Fact]
    public Task StructWithoutProperties_EqualsEveryOther() => AssertRunsAsync("""
        struct Empty
        struct Plain(x: Int)
        func Main() {
            let a: Any = Empty()
            Print("${Empty() == Empty()} ${a == Empty()} ${Empty().GetHashCode() == Empty().GetHashCode()} ${Plain(1) == Plain(2)}")
        }
        """, "true true true true\n");

    [Fact]
    public Task Comparison_EvaluatesItsOperandsOnceFromLeftToRight() => AssertRunsAsync($$"""
        {{Point}}
        func Make(name: String): Point { Print(name); return Point(1, 2) }
        func Main() {
            Print(Make("a") == Make("b"))
            Print(Make("c").Equals(Make("d")))
        }
        """, "a\nb\ntrue\nc\nd\ntrue\n");

    [Fact]
    public Task Comparison_StopsAtTheFirstPropertyThatDiffers() => AssertRunsAsync("""
        struct S(let Name: String, let C: Coin)
        func Main() {
            Print(S("a", Coin(1)) == S("b", Coin(1)))
            Print(S("a", Coin(1)) == S("a", Coin(1)))
        }
        """, "false\nEquals(Coin)\ntrue\n", WithLibrary);

    [Fact]
    public Task GeneratedMembers_AreCalledByTheirNameInAMethod_BeforeATopLevelFunction() => AssertRunsAsync($$"""
        struct Point(let X: Int, let Y: Int) {
            func Same(other: Point): Bool = Equals(other)
            func SameAs(other: Any): Bool = Equals(other)
            func Hash(): Int = GetHashCode()
            func Swapped(): Bool = self == Point(Y, X)
        }
        func Equals(a: Any): String = "function"
        func GetHashCode(): Int = 0
        func Main() {
            let p = Point(1, 2)
            Print("${p.Same(Point(1, 2))} ${p.SameAs(Point(1, 2))} ${p.SameAs(1)} ${p.Hash() == p.GetHashCode()} ${p.Swapped()}")
        }
        """, "true true false true false\n");

    [Fact]
    public Task Struct_ConvertsToAnyWhereverAnyIsExpected() => AssertRunsAsync($$"""
        {{Point}}
        struct Holder(let Held: Any)
        func Returned(): Any = Point(1, 2)
        func Same(a: Any, b: Any = Point(1, 2)): Bool = a == b
        func Main() {
            let p = Point(1, 2)
            var assigned: Any = 1
            assigned = p
            let chosen: Any = p.X == 1 ? p : "none"
            Print("${assigned == p} ${Returned() == p} ${Same(p)} ${Holder(p).Held == p} ${chosen == p}")
            Print(Holder(p) == Holder(Returned()))
        }
        """, "true true true true true\ntrue\n");

    [Fact]
    public Task BoxedStruct_IsACopy() => AssertRunsAsync($$"""
        {{Point}}
        func Main() {
            var p = Point(1, 2)
            let a: Any = p
            p = Point(3, 4)
            Print("${a == Point(1, 2)} ${a == p}")
        }
        """, "true false\n");

    [Fact]
    public Task OverloadThatTakesTheStruct_BeatsOneThatTakesAny() => AssertRunsAsync($$"""
        {{Point}}
        func F(p: Point): String = "Point"
        func F(x: Any): String = "Any"
        func Main() {
            let a: Any = Point(1, 2)
            Print("${F(Point(1, 2))} ${F(a)} ${F(1)}")
        }
        """, "Point Any Any\n");

    [Fact]
    public void DotNet_ComparesTheStructs() => WithLoadedProgram($$"""
        {{Point}}
        struct Named(let Name: String, let At: Point)
        func Main() { }
        """, static program =>
    {
        var types = program.Assembly.GetTypes();
        var type = types.Single(static type => type.Name == "Point");
        var one = Activator.CreateInstance(type, 1, 2)!;
        var same = Activator.CreateInstance(type, 1, 2)!;
        var other = Activator.CreateInstance(type, 1, 3)!;

        Assert.Equal([typeof(IEquatable<>).MakeGenericType(type)], type.GetInterfaces());
        Assert.True(one.Equals(same));
        Assert.False(one.Equals(other));
        Assert.False(one.Equals(null));
        Assert.Equal(true, type.GetMethod("op_Equality")!.Invoke(null, [one, same]));
        Assert.Equal(false, type.GetMethod("op_Equality")!.Invoke(null, [one, other]));
        Assert.Equal(false, type.GetMethod("op_Inequality")!.Invoke(null, [one, same]));
        Assert.Equal(true, type.GetMethod("op_Inequality")!.Invoke(null, [one, other]));
        Assert.Equal("found", new Hashtable { [one] = "found" }[same]);

        // The zero value, whose String is null.
        var named = types.Single(static type => type.Name == "Named");
        var zero = Activator.CreateInstance(named)!;
        Assert.True(zero.Equals(Activator.CreateInstance(named)));
        Assert.False(zero.Equals(Activator.CreateInstance(named, "a", Activator.CreateInstance(type))));
        Assert.Equal(zero.GetHashCode(), Activator.CreateInstance(named)!.GetHashCode());
    });
}
