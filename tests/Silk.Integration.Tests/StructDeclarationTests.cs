using System.Reflection;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Structs that the program declares: they are created with their primary constructor, used as
/// types, and their properties are read (section 4.2).
/// </summary>
public sealed class StructDeclarationTests
{
    private const string Point = "struct Point(let X: Int, let Y: Int)";

    [Fact]
    public Task Property_OfANewStruct_IsRead() => AssertRunsAsync("""
        struct Point(let X: Int, let Y: Int)
        func Main() {
            Print(Point(1, 2).X)
            Print(Point(1, 2).Y)
        }
        """, "1\n2\n");

    [Fact]
    public Task Struct_CanBeUsedBeforeItIsDeclared()
    {
        // The two orders of the declarations are opposite.
        string[] declarations =
        [
            "struct Line(let Start: Point, var End: Point)",
            "func Main() { Print(LengthOf(Horizontal(3))); Print(XOf()); Print(XOf(Point(4, 5))) }",
            "func LengthOf(line: Line): Int = line.End.X - line.Start.X",
            "func Horizontal(length: Int): Line = Line(Point(1, 0), Point(1 + length, 0))",
            "func XOf(p: Point = Point(7, 8)) = p.X",
            Point,
        ];
        return Task.WhenAll(
            AssertRunsAsync(string.Join('\n', declarations), "3\n7\n4\n"),
            AssertRunsAsync(string.Join('\n', declarations.Reverse()), "3\n7\n4\n"));
    }

    [Fact]
    public Task Name_WorksWhereverATypeIsWritten() => AssertRunsAsync($$"""
        {{Point}}
        struct Holder(let Held: Point)
        func Swapped(p: Point): Point = Point(p.Y, p.X)
        func Main() {
            let annotated: Point = Point(1, 2)
            let deferred: Point
            if annotated.X == 1 { deferred = Swapped(annotated) } else { deferred = annotated }
            var changed = Holder(deferred).Held
            Print("${changed.X} ${changed.Y}")
            changed = annotated
            Print("${changed.X} ${changed.Y}")
        }
        """, "2 1\n1 2\n");

    [Fact]
    public void StructsWithTheSameProperties_AreDifferentTypes() => AssertDiagnostics("""
        struct Point(let X: Int)
        struct Other(let X: Int)
        func Main() {
            let p: Point = Other(0)
            let q = p.X == 0 ? p : Other(1)
        }
        """,
        "SILK2009 4:20: Cannot convert type 'Other' to 'Point'",
        "SILK2034 5:22: The branches of '? :' have incompatible types 'Point' and 'Other'");

    [Fact]
    public Task StructInANamespace_IsFoundByItsSimpleAndFullName()
        => AssertRunsAsync($$"""
            namespace A.B
            {{Point}}
            func Main() {
                let p: Point = A.B.Point(1, 2)
                let q: A.B.Point = Point(3, 4)
                Print(p.X + q.Y)
            }
            """, "5\n");

    [Fact]
    public Task StructNamedLikeABuiltInType_IsWhatTheNameMeans_ButNotTheTypeOfALiteral() => AssertRunsAsync("""
        struct String(let N: Int)
        func NOf(s: String): Int = s.N
        func Main() {
            let text = "abc"
            Print(NOf(String(4)) + text.Length)
        }
        """, "7\n");

    [Fact]
    public void ErrorAboutAStructNamedLikeABuiltInType_NamesBothInFull() => AssertDiagnostics("""
        struct String(let N: Int)
        func Main() {
            let s: String = "a"
            String("a")
        }
        """,
        "SILK2009 3:21: Cannot convert type 'System.String' to 'String'",
        "SILK2007 4:12: Argument for parameter 'N' of 'String': cannot convert type 'System.String' to 'Int'");

    [Fact]
    public void ErrorAboutTheTypeThatAPlaceNeeds_NamesAStructLikeItInFull() => AssertDiagnostics("""
        namespace A
        struct Bool(let N: Int)
        struct Int(let N: Long)
        func Main(): Int {
            if Bool(Int(1)) { }
            return Int(1)
        }
        """,
        "SILK2019 4:14: The entry point 'Main' must return 'Unit' or 'System.Int32', not 'A.Int'",
        "SILK2029 5:8: A condition must be of type 'System.Boolean', not 'A.Bool'");

    [Fact]
    public void ErrorAboutAStructNamedUnit_NamesTheBuiltInTypeInFull() => AssertDiagnostics("""
        struct Unit(let N: Int)
        func F() { return Unit(1) }
        func Main(): Unit { return Unit(1) }
        """,
        "SILK2009 2:19: Cannot convert type 'Unit' to 'System.Void'",
        "SILK2019 3:14: The entry point 'Main' must return 'System.Void' or 'Int', not 'Unit'");

    [Fact]
    public Task Struct_HidesTheTypesOfImportedNamespaces() => AssertRunsAsync("""
        import System.Text
        struct StringBuilder(let N: Int)
        struct Guid(let Id: Int)
        func Main() {
            let b: StringBuilder = StringBuilder(1)
            Print(b.N + Guid(2).Id)
        }
        """, "3\n");

    [Fact]
    public Task Struct_HidesATypeOfTheReferencesInItsNamespace() => AssertRunsAsync("""
        namespace System.Text
        struct StringBuilder(let N: Int)
        func Main() { Print(StringBuilder(1).N) }
        """, "1\n");

    [Theory]
    [InlineData("import System.Text.StringBuilder", "1:20")]
    [InlineData("import System.Text.Encoder as StringBuilder", "1:31")]
    [InlineData("import System.Collections.Generic.LinkedList as StringBuilder", "1:49")]
    public void ImportOfATypeWithTheNameOfAStruct_IsAnError(string import, string position) => AssertDiagnostics($$"""
        {{import}}
        struct StringBuilder(let N: Int)
        func Main() { Print(StringBuilder(1).N) }
        """, $"SILK2003 {position}: A symbol named 'StringBuilder' is already defined in this scope");

    [Fact]
    public Task ImportOfAStructOfTheFile_IsNoClash() => AssertRunsAsync("""
        namespace A.B
        import A.B.Point
        import A.B.Point as Alias
        struct Point(let X: Int)
        func Main() {
            let p: Point = Alias(1)
            Print(p.X)
        }
        """, "1\n");

    [Fact]
    public Task EscapedName_IsTheNameOfAProperty() => AssertRunsAsync("""
        struct Token(let `class`: Int)
        func Main() {
            let t = Token(`class`: 3)
            Print(t.class)
            Print(t.`class`)
        }
        """, "3\n3\n");

    [Fact]
    public Task Arguments_AreEvaluatedOnceInSourceOrder_AndGoToTheirParameters() => AssertRunsAsync($$"""
        {{Point}}
        func Trace(n: Int): Int { Print("eval $n"); return n }
        func Main() {
            let p = Point(Y: Trace(2), X: Trace(1))
            Print("${p.X} ${p.Y}")
        }
        """, "eval 2\neval 1\n1 2\n");

    [Fact]
    public Task Arguments_ConvertToTheTypesOfTheParameters() => AssertRunsAsync("""
        struct D(let V: Double, let B: Byte, let O: Any)
        func Main() {
            let one = 1
            let d = D(one, 255, 'c')
            Print("${d.V / 2} ${d.B} ${d.O}")
            Print(D(one == 1 ? 1 : 2.5f, when { one > 1 -> 1; else -> 200 }, 0).V / 2)
        }
        """, "0.5 255 c\n0.5\n");

    [Fact]
    public Task ParameterWithoutLetOrVar_TakesAnArgumentButIsNoProperty() => AssertRunsAsync("""
        struct S(ignored: Int, let X: Int)
        func Main() { Print(S(1, 2).X) }
        """, "2\n");

    [Fact]
    public Task Property_IsReadFromEveryKindOfValue() => AssertRunsAsync($$"""
        {{Point}}
        struct Line(let A: Point, let B: Point)
        func XOf(p: Point): Int = p.X
        func Make(): Point { Print("make"); return Point(5, 6) }
        func Main() {
            let p = Point(1, 2)
            var v = Point(3, 4)
            let line = Line(p, v)
            Print(p.X)
            Print(v.Y)
            Print(XOf(p))
            Print(Make().X)
            Print((p.X == 1 ? Make() : v).Y)
            Print(when p.X { 1 -> v; else -> p }.X)
            Print(line.A.X)
            Print(Line(Make(), p).A.Y)
        }
        """, "1\n4\n1\nmake\n5\nmake\n6\n3\n1\nmake\n6\n");

    [Fact]
    public Task Properties_CanHaveEveryKindOfType() => AssertRunsAsync("""
        import System.Text
        struct Inner(let N: Int)
        struct All(
            let A: Int8, let B: Int16, let C: Int, let D: Long, let E: Byte, let F: UInt16, let G: UInt32, let H: UInt64,
            let I: Float, let J: Double, let K: Char, let L: String, let M: Bool, let N: Any, let O: Inner,
            let P: StringBuilder, let Q: Decimal, let R: DayOfWeek, let S: NInt)
        func Main() {
            let a = All(1, 2, 3, 4, 5, 6, 7, 8, 1.5f, 2.5, 'k', "l", true, "n", Inner(9), StringBuilder("p"), Decimal(10), DayOfWeek.Monday, NInt.Zero)
            Print("${a.A} ${a.B} ${a.C} ${a.D} ${a.E} ${a.F} ${a.G} ${a.H}")
            Print("${a.I} ${a.J} ${a.K} ${a.L} ${a.M} ${a.N} ${a.O.N}")
            Print("${a.P} ${a.Q} ${a.R} ${a.S}")
        }
        """, "1 2 3 4 5 6 7 8\n1.5 2.5 k l true n 9\np 10 Monday 0\n");

    [Fact]
    public Task ObjectInAProperty_IsSharedByCopies() => AssertRunsAsync("""
        import System.Text
        struct Log(let Text: StringBuilder)
        func Main() {
            let first = Log(StringBuilder())
            let second = first
            first.Text.Append("a")
            second.Text.Append("b")
            Print(first.Text)
            Print(second.Text)
        }
        """, "ab\nab\n");

    [Fact]
    public void ArrayInAProperty_IsNotYetSupported() => AssertDiagnostics("""
        struct S(let Items: Array<Int>)
        func Main() { Print(1) }
        """, "SILK2015 1:21: A generic type is not yet supported by the compiler");

    [Fact]
    public void DotNet_SeesTheProperties() => WithLoadedProgram($$"""
        {{Point}}
        struct Counter(var Count: Int)
        struct Empty
        func Main() { }
        """, static program =>
    {
        var types = program.Assembly.GetTypes();
        Assert.Equal(["Program", "Point", "Counter", "Empty"], types.Select(static type => type.FullName));

        var point = Activator.CreateInstance(types[1], 1, 2);
        var x = types[1].GetProperty("X");
        Assert.Equal(1, x?.GetValue(point));
        Assert.Equal(2, types[1].GetProperty("Y")?.GetValue(point));
        Assert.False(x?.CanWrite);

        var counter = Activator.CreateInstance(types[2], 3);
        var count = types[2].GetProperty("Count");
        Assert.True(count?.CanWrite);
        count?.SetValue(counter, 4);
        Assert.Equal(4, count?.GetValue(counter));

        Assert.All(types, static type => Assert.Empty(type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)));
    });
}
