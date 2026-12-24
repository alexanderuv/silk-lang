using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Default values of the parameters of a struct's primary constructor (rules 4.16.1 to 4.16.4 and
/// 10.5.3), and functions that share the name of a struct (rules 4.17.5 and 6.26.2).
/// </summary>
public sealed class StructConstructorTests
{
    private const string Trace = """
        func Trace(n: Int): Int { Print("eval $n"); return n }
        """;

    [Fact]
    public Task OmittedArgument_TakesItsDefault_WhichReadsAnEarlierParameter() => AssertRunsAsync("""
        struct Box(let W: Int, let H: Int = W)
        func Main() {
            Print(Box(3).H)
            Print("${Box(3, 4).H} ${Box(H: 5, W: 6).W}")
        }
        """, "3\n4 6\n");

    [Fact]
    public Task Defaults_RunOnEachCallThatOmitsThem_AfterTheArguments_InParameterOrder() => AssertRunsAsync($$"""
        {{Trace}}
        struct S(let A: Int, let B: Int = Trace(A + 10), let C: Int = Trace(B + 10)) {
            func Text(): String = "$A $B $C"
        }
        func Main() {
            Print(S(Trace(1)).Text())
            Print(S(C: Trace(3), A: Trace(2)).Text())
            Print(S(C: Trace(6), B: Trace(5), A: Trace(4)).Text())
            for i in 1...2 { Print(S(i, C: i).Text()) }
        }
        """, """
        eval 1
        eval 11
        eval 21
        1 11 21
        eval 3
        eval 2
        eval 12
        2 12 3
        eval 6
        eval 5
        eval 4
        4 5 6
        eval 11
        1 11 1
        eval 12
        2 12 2

        """);

    [Fact]
    public Task StructWith33Defaults_FillsInAllButTheLastOne()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 33).Select(static i => $"let P{i}: Int = {(i == 0 ? "1" : $"P{i - 1} + 1")}"));
        return AssertRunsAsync($$"""
            struct S({{parameters}})
            func Main() {
                let last = S(P32: 100)
                Print("${last.P0} ${last.P31} ${last.P32}")
                Print(S().P32)
            }
            """, "1 32 100\n33\n");
    }

    [Fact]
    public Task Default_ReadsParametersThatAreNoProperties_AndMembersOfEarlierOnes() => AssertRunsAsync("""
        struct Point(let X: Int, let Y: Int = X) { func Sum(): Int = X + Y }
        struct S(
            p: Point,
            q: Point = Point(p.Y + 1),
            let Total: Int = p.Sum() * 100 + q.Sum(),
            let Copy1: Point = q,
            let Text: String = "${p.X} ${q.X} $Total")
        func Main() {
            Print(S(Point(1, 2)).Text)
            Print(S(Point(1, 2), Point(5)).Text)
            Print(S(Point(1, 2)).Copy1.X)
        }
        """, "1 3 306\n1 5 310\n3\n");

    [Fact]
    public Task DefaultsOfEveryKindOfType_AreReadBackByLaterDefaults() => AssertRunsAsync("""
        struct Empty
        struct S(
            a: Int8 = -8, b: Int16 = -16, c: Int = -32, d: Long = 64L, e: Byte = 8, f: UInt16 = 16, g: UInt32 = 32, h: UInt64 = 64,
            i: Float = 1.5f, j: Double = 2.5, k: Bool = true, l: Char = 'l', m: String = "m", n: NInt = NInt.Parse("7"),
            o: Any = 9, p: System.Text.StringBuilder = System.Text.StringBuilder(m), q: Guid = Guid(), r: Empty = Empty(),
            s: DayOfWeek = DayOfWeek.Friday,
            let Numbers: String = "$a $b $c $d $e $f $g $h $i $j",
            let Others: String = "$k $l $m $n $o $p ${q == Guid()} ${r == Empty()} $s")
        func Main() {
            let s = S()
            Print(s.Numbers)
            Print(s.Others)
            Print(S(c: 1, k: false).Numbers)
        }
        """, "-8 -16 -32 64 8 16 32 64 1.5 2.5\ntrue l m 7 9 m true true Friday\n-8 -16 1 64 8 16 32 64 1.5 2.5\n");

    [Fact]
    public Task DefaultsThatNeedLoweringAndLocals_RunInTheConstructor() => AssertRunsAsync("""
        struct S(
            n: Int,
            let Kind: String = when n { 0 -> "zero"; in 1...9 -> "small"; else -> "big" },
            let Sum: Int = if n > 0 { var sum = 0; for i in 1...n { if i == 3 { continue }; sum += i }; sum } else { -1 })
        func Main() {
            for n in 0...4 { Print("${S(n).Kind} ${S(n).Sum}") }
            Print(S(n: 10, Sum: 5).Kind)
        }
        """, "zero -1\nsmall 1\nsmall 3\nsmall 3\nsmall 7\nbig\n");

    [Fact]
    public Task CreationsInArguments_KeepTheirValuesApart() => AssertRunsAsync("""
        struct Box(let W: Int, let H: Int = W * 10, let D: Int = 1)
        func Pick(limit: Int): Int {
            var i = 0
            while true {
                i++
                Box(1, if i < 3 { continue } else { i })
                Box(Box(if i == limit { return Box(i).H } else { i }).H)
            }
        }
        func Main() {
            let b = Box(Box(2).H, D: Box(Box(3).H).H)
            Print("${b.W} ${b.H} ${b.D}")
            Print(Pick(4))
        }
        """, "20 200 300\n40\n");

    [Fact]
    public Task CreationWithDefaults_WorksInDefaultsAndMethods() => AssertRunsAsync("""
        struct Box(let W: Int = 2, let H: Int = W) {
            func Wider(by: Box = Box(W)): Box = Box(W + by.H)
        }
        struct Pair(let A: Box = Box(), let B: Box = Box(A.H + 1))
        func Area(b: Box = Box(H: 5)): Int = b.W * b.H
        func Main() {
            Print(Box().Wider().H)
            Print("${Pair().B.H} ${Pair(Box(7)).B.W}")
            Print(Area())
        }
        """, "4\n3 8\n10\n");

    [Fact]
    public Task UnqualifiedCallInADefault_PassesOverMethodsItDoesNotFit() => AssertRunsAsync("""
        func Size(text: String): Int = text.Length
        struct S(let Text: String, let N: Int = Size(Text)) { func Size(n: Int): Int = n }
        func Main() { Print(S("abc").N) }
        """, "3\n");

    [Fact]
    public Task CallerMemberName_InADefault_IsThatOfAConstructor() => AssertRunsAsync("""
        struct S(let Where: String = CallerInfo.Where())
        func Main() { Print(S().Where) }
        """, ".ctor 1\n", TestReferences.WithLibrary);

    [Fact]
    public Task FunctionsAndTheConstructorOfTheirName_AreOverloads() => AssertRunsAsync("""
        func Point(n: Int): Point = Point(n, n)
        struct Point(let X: Int, let Y: Int) {
            func Twice(): Point = Point(X * 2)
        }
        func Point(text: String, scale: Int = 1): Point = Point(text.Length * scale, 0)
        func Main() {
            Print("${Point(1, 2).Y} ${Point(3).Y} ${Point("abcd").X} ${Point("ab", scale: 3).X} ${Point(4).Twice().Y}")
            Print(Point(true ? 5 : 6).Y)
        }
        """, "2 3 4 6 8\n5\n");

    [Fact]
    public Task Overload_ThatFillsNoParameterFromADefault_IsPreferredToTheConstructor() => AssertRunsAsync("""
        struct Box(let W: Int, let H: Int = W)
        func Box(size: Int): Box = Box(size, 100)
        func Main() { Print("${Box(3).H} ${Box(W: 3).H} ${Box(3, 4).H}") }
        """, "100 3 4\n");

    [Fact]
    public Task StructNamedLikeABuiltInFunction_ShadowsItOnlyWhereTheCallFits() => AssertRunsAsync("""
        struct Print(let X: String) {
            func Show() { Print(Print("inner").X.Length) }
        }
        func Main() {
            let made = Print("a")
            Print(1)
            Print(made.X.Length + 1)
            made.Show()
        }
        """, "1\n2\n5\n");

    [Fact]
    public Task PropertyOfItsName_DoesNotHideTheConstructor() => AssertRunsAsync("""
        struct Point(let X: Int, let Y: Int = X)
        struct Line(let Point: Int, let End: Point = Point(2, 3)) {
            func Start(): Point = Point(self.Point + 1)
        }
        func Main() {
            let line = Line(3)
            Print(line.Start().Y + line.End.Y)
        }
        """, "7\n");

    [Fact]
    public void DotNet_SeesLiteralDefaults_AndAConstructorThatAppliesThemAll() => WithLoadedProgram("""
        public struct Inner(let N: Int = 7)
        public struct S(let A: Long = 1, let B: String = "b", let C: Long = A + 1, let D: Inner = Inner(), e: Char = 'e', let F: Double = -2)
        struct Some(let A: Int, let B: Int = 5)
        struct Empty
        public func Make(): S = S()
        func Main() { }
        """, static program =>
    {
        var type = program.Assembly.GetType("S", throwOnError: true)!;
        var parameters = Assert.Single(type.GetConstructors(), static constructor => constructor.GetParameters().Length > 0).GetParameters();
        Assert.Equal(["A", "B", "C", "D", "e", "F"], parameters.Select(static parameter => parameter.Name));
        Assert.Equal([true, true, false, false, true, true], parameters.Select(static parameter => parameter.IsOptional));
        Assert.Equal([1L, "b", 'e', -2.0], parameters.Where(static parameter => parameter.HasDefaultValue).Select(static parameter => parameter.DefaultValue));

        var created = Activator.CreateInstance(type)!;
        Assert.Equal(program.GetMethod("Make")!.Invoke(null, null), created);
        Assert.Equal(2L, type.GetProperty("C")!.GetValue(created));
        Assert.Equal(7, type.GetProperty("D")!.GetValue(created) is { } inner ? inner.GetType().GetProperty("N")!.GetValue(inner) : null);

        // The others have only the constructor that they declare.
        Assert.Equal(2, Assert.Single(program.Assembly.GetType("Some", throwOnError: true)!.GetConstructors()).GetParameters().Length);
        Assert.Empty(Assert.Single(program.Assembly.GetType("Empty", throwOnError: true)!.GetConstructors()).GetParameters());
    });
}
