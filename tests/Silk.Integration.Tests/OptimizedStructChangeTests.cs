using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Changing a struct when the new value or an argument branches, in code that .NET optimizes fully.
/// The JIT of .NET 10 loses such a change if the address of the struct is on the evaluation stack
/// across the branch (runtime semantics 11.5). This project turns tiered compilation off, so
/// .NET also optimizes the programs that <see cref="ProgramRunner"/> runs in its process.
/// </summary>
public sealed class OptimizedStructChangeTests
{
    private const string Structs = """
        struct C(var N: Int) {
            mutating func Next(): Int { N += 1; return N }
            mutating func Add(k: Int): Int { N += k; return N }
            mutating func Put(j: Int, k: Int) { N = N + j - 1 + k }
            mutating func AddOr(k: Int, j: Int = 0) { N += k + j }
        }
        struct M(var X: C, var Y: C)
        """;

    [Fact]
    public async Task ChangeOfANestedStruct_IsKept_WhenTheProcessOptimizesEverything()
    {
        var result = await ProcessRunner.RunAsync($$"""
            {{Structs}}
            struct O(var A: M) { mutating func In() { A.X.N += true ? A.Y.Next() : 2 } }
            func Main() {
                var o = O(M(C(10), C(0)))
                o.In()
                Print(o.A.X.N)
            }
            """, new Dictionary<string, string> { ["DOTNET_TieredCompilation"] = "0" });

        Assert.Equal((0, "11\n", ""), (result.ExitCode, result.Output, result.Error));
    }

    [Theory]
    [InlineData("A.X.N += true ? A.Y.Next() : 2")]
    [InlineData("A.X.N += false ? 2 : A.Y.Next()")]
    [InlineData("A.X.N += Yes() ? A.Y.Next() : 2")]
    [InlineData("A.X.N += when 1 { 1 -> A.Y.Next(); else -> 2 }")]
    [InlineData("A.X.N += (true ? A.Y.Next() : 2) + 0")]
    [InlineData("A.X.N -= -(true ? A.Y.Next() : 2)")]
    [InlineData("A.X.N *= (true ? A.Y.Next() : 2); A.X.N++")]
    [InlineData("A.X.N = true ? A.Y.Next() + 10 : 2")]
    [InlineData("A.X.Add(true ? A.Y.Next() : 2)")]
    [InlineData("A.X = C(true ? A.Y.Next() + 10 : 2)")]
    [InlineData("self = true ? O(M(C(A.Y.Next() + 10), C(0))) : self")]
    [InlineData("var c = A.X; c.N += true ? A.Y.Next() : 2; A.X = c")]
    [InlineData("var c = A.X; c.N = 10 + (true ? A.Y.Next() : 2); A.X = c")]
    [InlineData("var c = A.X; c.Add(true ? A.Y.Next() : 2); A.X = c")]
    [InlineData("var c = A.X; c.Put(1, true ? A.Y.Next() : 2); A.X = c")]
    [InlineData("var c = A.X; c.Put(k: true ? A.Y.Next() : 2, j: 1); A.X = c")]
    [InlineData("var c = A.X; c.AddOr(true ? A.Y.Next() : 2); A.X = c")]
    [InlineData("var m = A; m.X.N += true ? A.Y.Next() : 2; A = m")]
    [InlineData("var o = self; o.A.X.N += true ? A.Y.Next() : 2; self = o")]
    public Task ChangeOfAStruct_IsKept_WhenTheValueBranches(string change) => AssertRunsAsync($$"""
        {{Structs}}
        func Yes(): Bool = true
        struct O(var A: M) {
            mutating func In() {
                {{change}}
            }
        }
        func Main() {
            var o = O(M(C(10), C(0)))
            o.In()
            Print(o.A.X.N)
        }
        """, "11\n");

    [Theory]
    [InlineData("var p = P; p.X += true ? A.Y.Next() : 2; return p.X")]
    [InlineData("var p = P; p.X = 10 + (true ? A.Y.Next() : 2); return p.X")]
    [InlineData("var p = P; p.Offset(true ? A.Y.Next() : 2, 0); return p.X")]
    [InlineData("P.X += true ? A.Y.Next() : 2; return P.X")]
    [InlineData("P.Offset(true ? A.Y.Next() : 2, 0); return P.X")]
    [InlineData("var h = H(P); h.Q.X += true ? A.Y.Next() : 2; return h.Q.X")]
    [InlineData("var n = 10; ByReference.Add(&n, true ? A.Y.Next() : 2); return n")]
    [InlineData("var n = 10; ByReference.Add(amount: true ? A.Y.Next() : 2, value: &n); return n")]
    [InlineData("var s = Spot(10); s.X += true ? A.Y.Next() : 2; return s.X")]
    [InlineData("var s = Spot(10); ByReference.Move(&s, true ? A.Y.Next() : 2); return s.X")]
    [InlineData("var s = Spot(10); ByReference.Add(&s.X, true ? A.Y.Next() : 2); return s.X")]
    [InlineData("let r = ByReference(); r.Field = 10; ByReference.Add(&r.Field, true ? A.Y.Next() : 2); return r.Field")]
    public Task ChangeThroughDotNet_IsKept_WhenAnArgumentBranches(string body) => AssertRunsAsync($$"""
        import System.Drawing
        {{Structs}}
        struct H(var Q: Point)
        struct O(var A: M, var P: Point) {
            mutating func In(): Int {
                {{body}}
            }
        }
        func Main() {
            var o = O(M(C(10), C(0)), Point(10, 0))
            Print(o.In())
        }
        """, "11\n", WithLibrary);

    [Theory]
    [InlineData("b.M.X.N += true ? A.Y.Next() : 2; return b.M.X.N")]
    [InlineData("b.M.X.N = 10 + (true ? A.Y.Next() : 2); return b.M.X.N")]
    [InlineData("b.M.X.Add(true ? A.Y.Next() : 2); return b.M.X.N")]
    [InlineData("b.M.X.Put(k: true ? A.Y.Next() : 2, j: 1); return b.M.X.N")]
    [InlineData("b.R.X += true ? A.Y.Next() : 2; return b.R.X")]
    [InlineData("b.R.Location.X += true ? A.Y.Next() : 2; return b.R.X")]
    [InlineData("b.R.Location.X = 10 + (true ? A.Y.Next() : 2); return b.R.X")]
    [InlineData("p.Older.X = 10; p.Older.X += true ? A.Y.Next() : 2; return p.Older.X")]
    [InlineData("p.Older.X = 10; ByReference.Add(&p.Older.X, true ? A.Y.Next() : 2); return p.Older.X")]
    [InlineData("p.Older.X = 10; ByReference.Three(&p.Older.X, &p.Older.Y, &(true ? p : p).Older.Center.X); return p.Older.X")]
    public Task ChangeThroughAPropertyOfAnObject_IsKept_WhenTheValueBranches(string body) => AssertRunsAsync($$"""
        import System.Drawing
        {{Structs}}
        class B(var M: M, var R: Rectangle)
        struct O(var A: M) {
            mutating func In(b: B, p: Pane): Int {
                {{body}}
            }
        }
        func Main() {
            var o = O(M(C(10), C(0)))
            Print(o.In(B(M(C(10), C(0)), Rectangle(10, 0, 1, 1)), Pane("p")))
        }
        """, "11\n", WithLibrary);

    [Fact]
    public Task Operands_AreEvaluatedInSourceOrder_WhenOneBranches() => AssertRunsAsync($$"""
        {{Structs}}
        func Trace(n: Int): Int { Print("trace $n"); return n }
        func Main() {
            let yes = true
            var c = C(1)
            c.Put(Trace(1), yes ? Trace(2) : 0)
            c.Put(k: yes ? Trace(3) : 0, j: Trace(4))
            // The first argument is read before the second one changes the struct.
            c.Put(c.N, yes ? c.Next() : 0)
            Print(c.N)
            var m = 1
            ByReference.Add(&m, if yes { m = 5; Trace(6) } else { 0 })
            Print(m)
            // An argument of an 'in' parameter is the variable itself.
            Print(ByReadOnlyReference.Mixed(m, if yes { m = 12; 3 } else { 0 }, m))
            let spots = Arrays.Spots()
            spots[Trace(0)].X = yes ? Trace(8) : 0
            Print(spots[0].X)
        }
        """, "trace 1\ntrace 2\ntrace 3\ntrace 4\n28\ntrace 6\n11\n12 3 12\ntrace 0\ntrace 8\n8\n", WithLibrary);

    [Fact]
    public async Task ElementThatIsNotThere_FailsBeforeAValueThatBranches()
    {
        var result = await RunAsync("""
            func Trace(n: Int): Int { Print("trace $n"); return n }
            func Main() {
                let yes = true
                Arrays.Spots()[5].X = yes ? Trace(1) : 2
            }
            """, options: WithLibrary);

        Assert.IsType<IndexOutOfRangeException>(result.Exception);
        Assert.Equal("", result.Output);
    }

    [Fact]
    public Task StaticConstructor_RunsBeforeAValueThatBranches() => AssertRunsAsync("""
        func Trace(n: Int): Int { Print("trace $n"); return n }
        func Main() {
            let yes = true
            Announced.Spot.X = yes ? Trace(1) : 2
            Print(Announced.Spot.X)
        }
        """, "announced\ntrace 1\n1\n", WithLibrary);

    [Theory]
    [InlineData("s.X = if yes { s = Spot(1); 5 } else { s = Spot(2); 6 }", "SILK2030 4:5: Variable 's' must be assigned before it is used")]
    [InlineData("s.Move(if yes { s = Spot(1); 5 } else { s = Spot(2); 6 })", "SILK2030 4:5: Variable 's' must be assigned before it is used")]
    [InlineData("ByReference.Add(&s.X, if yes { s = Spot(1); 5 } else { s = Spot(2); 6 })", "SILK2030 4:22: Variable 's' must be assigned before it is used")]
    public void StructThatOnlyTheValueAssigns_IsNotAssignedInTime(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $$"""
            func Main() {
                let yes = true
                var s: Spot
                {{statement}}
            }
            """, expected);
}
