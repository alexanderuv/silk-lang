using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// .NET structs that change: a method or getter runs on the struct itself where that may change,
/// and on a copy anywhere else. Its members can be assigned only where it may change, unless the
/// setter does not change it (rules 4.4 and 4.4.3).
/// </summary>
public sealed class StructTests
{
    [Fact]
    public Task Member_RunsOnAVarLocal() => AssertRunsAsync("""
        import System.Threading

        func Main() {
            var s = SpinWait()
            s.SpinOnce()
            Print(s.Count)
            (s).SpinOnce()
            Print(s.Count)

            var counter = Counter(1)
            Print(counter.ToString())
            Print(counter.Peek())
            var spot = Spot(1)
            Print(spot.Ticks)
            Print(spot.X)
        }
        """, "1\n2\ncounter 2\n2\n2\n2\n", WithLibrary);

    [Theory]
    // The struct is found before the arguments of a call or indexer run, wherever they are evaluated.
    [InlineData("Arrays.Spots()[9].MoveTwice(T(1), T(2))")]
    [InlineData("Arrays.Spots()[9].MoveTwice(second: T(1), first: T(2))")]
    [InlineData("Arrays.Cells()[9][T(1)] = T(2)")]
    [InlineData("Arrays.Cells()[9][T(1)] += T(2)")]
    [InlineData("Arrays.Cells()[9][T(1)]++")]
    [InlineData("Fields().Next.Spot.MoveTwice(T(1), T(2))", typeof(NullReferenceException))]
    [InlineData("Fields().Next.Spot.MoveTwice(second: T(1), first: T(2))", typeof(NullReferenceException))]
    // The static constructor of the class whose static field it is in runs before them too.
    [InlineData("Unready.Spot.MoveTwice(T(1), T(2))", typeof(TypeInitializationException))]
    [InlineData("Unready.Spot.MoveTwice(second: T(1), first: T(2))", typeof(TypeInitializationException))]
    [InlineData("Unready.Line.From.MoveTwice(second: T(1), first: T(2))", typeof(TypeInitializationException))]
    [InlineData("Unready.Cells[T(1)] += T(2)", typeof(TypeInitializationException))]
    [InlineData("Arrays.Cells()[T(0)][T(1)] += T(2)", null, "0\n1\n2\n")]
    public async Task MissingStruct_FailsBeforeTheArgumentsRun(string statement, Type? exception = null, string output = "")
    {
        var result = await RunAsync($$"""
            func T(n: Int): Int {
                Print(n)
                return n
            }
            func Main() {
                {{statement}}
            }
            """, options: WithLibrary);

        Assert.Equal(output, result.Output);
        Assert.Equal(output.Length > 0 ? null : exception ?? typeof(IndexOutOfRangeException), result.Exception?.GetType());
    }

    [Fact]
    public Task Copy_IsIndependent() => AssertRunsAsync("""
        import System.Threading

        func Same(s: SpinWait): SpinWait = s
        func Main() {
            var s = SpinWait()
            s.SpinOnce()
            var t = s
            let u = Same(s)
            s.SpinOnce()
            Print("${s.Count} ${t.Count} ${u.Count}")
            t.SpinOnce()
            t.SpinOnce()
            Print("${s.Count} ${t.Count} ${u.Count}")
            s = u
            s.SpinOnce()
            Print("${s.Count} ${t.Count} ${u.Count}")

            for i in 0..<2 {
                var fresh = SpinWait()
                fresh.SpinOnce()
                Print(fresh.Count)
            }
        }
        """, "2 1 1\n2 3 1\n2 3 1\n1\n1\n");

    [Fact]
    public Task Member_RunsOnACopy_OfAStructThatMayNotChange() => AssertRunsAsync("""
        import System.Threading

        func OnParameter(s: SpinWait): Int {
            s.SpinOnce()
            return s.Count
        }
        func Make(): SpinWait {
            Print("make")
            return SpinWait()
        }
        func Main() {
            let s = SpinWait()
            s.SpinOnce()
            Print(s.Count)
            Print(OnParameter(s))
            Make().SpinOnce()
            Print(Make().Count)

            let late: SpinWait
            late = SpinWait()
            late.SpinOnce()
            Print(late.Count)

            // A read-only field, a property and the value of an 'if'.
            Fields.Origin.Move(1)
            Print(Fields.Origin.Ticks)
            Print(Fields.Origin.X)
            let traced = Traced()
            traced.Place = Spot(5)
            traced.Place.Move(1)
            Print(traced.Place.Ticks)
            Print(traced.Place.X)
            var a = Spot(1)
            (if true { a } else { Spot(2) }).Move(1)
            Print(a.X)

            // A method that overrides one of 'Any'.
            let counter = Counter(1)
            Print(counter.ToString())
            Print(counter.Peek())
        }
        """, "0\n0\nmake\nmake\n0\n0\n4\n3\n6\n5\n1\ncounter 2\n1\n", WithLibrary);

    [Fact]
    public Task DefaultValue_CannotChangeAnEarlierParameter() => AssertRunsAsync("""
        func F(counter: Counter, next: Int = counter.Next(), now: Int = counter.Peek()) {
            Print("$next $now ${counter.Peek()}")
        }
        func Main() { F(Counter(1)) }
        """, "2 1 1\n", WithLibrary);

    [Fact]
    public Task Property_OfAVarLocal_IsAssigned() => AssertRunsAsync("""
        import System.Drawing

        func Main() {
            var p = Point(1, 2)
            p.X = 9
            Print("${p.X} ${p.Y}")
            let q = p
            p.Y += p.X
            Print("${p.X} ${p.Y}")
            Print(p.X++ + ++p.X)
            p.Offset(1, 1)
            Print(p.ToString())
            Print(q.ToString())
        }
        """, "9 2\n9 11\n20\n{X=12,Y=12}\n{X=9,Y=2}\n");

    /// <summary>
    /// The variable is assigned to after the value is evaluated, so what the value did to it is
    /// kept. A compound assignment reads the property before (rule 4.4.2.1).
    /// </summary>
    [Fact]
    public Task Assignment_ChangesTheVariable_ThatTheValueReplaced() => AssertRunsAsync("""
        import System.Drawing

        func Main() {
            var p = Point(1, 2)
            p.X = if true { p = Point(7, 7)
                3 } else { 0 }
            Print(p.ToString())
            p.X += if true { p = Point(8, 8)
                3 } else { 0 }
            Print(p.ToString())
        }
        """, "{X=3,Y=7}\n{X=6,Y=8}\n");

    [Fact]
    public Task SetterOfAReadOnlyStruct_CanBeUsedWhereverTheStructIs() => AssertRunsAsync("""
        func Set(spot: SpotReference) { spot.X = 1 }
        func Main() {
            let fields = Fields()
            let spot = SpotReference(fields)
            Set(spot)
            Print(fields.Spot.X)
            spot.X += 2
            Print(spot.X)
            spot.X++
            SpotReference(fields).X *= 2
            Print(fields.Spot.X)
        }
        """, "1\n3\n8\n", WithLibrary);

    [Theory]
    [InlineData("let p: Point; p = Point(1, 2); p.X = 9", "2:34: Cannot change 'X' because 'p' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("let p = Point(1, 2); (p).X += 9", "2:26: Cannot change 'X' because 'p' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("Point.Truncate(PointF()).X++", "2:26: Cannot change 'X' because it belongs to a copy returned by a call")]
    public void Property_OfAStructThatMayNotChange_CannotBeAssigned(string statements, string expected)
        => AssertDiagnostics($"import System.Drawing; func Main() {{\n{statements}\n}}", $"SILK2087 {expected}");
}
