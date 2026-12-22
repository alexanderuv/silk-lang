using System.Reflection;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Changing a struct that is inside another struct: from outside, on a copy that is stored back,
/// and from inside, in place (rules 4.4.2 to 4.4.3).
/// </summary>
public sealed class NestedStructMutationTests
{
    private const string Pair = """
        struct Counter(var Count: Int) {
            mutating func Increment() { Count += 1 }
            mutating func Next(): Int { Count += 1; return Count }
            func Get(): Int = Count
        }
        struct Pair(var A: Counter, var B: Counter) {
            mutating func Change() {
                A.Count = 1
                A.Increment()
                self.B.Count += 3
                B.Count++
            }
            mutating func NextOfA(): Int = A.Next()
        }
        struct Outer(var P: Pair, var N: Int) {
            mutating func Change() {
                P.A.Count = 1
                P.A.Increment()
                P.B.Count += 3
                self.P.B.Count++
            }
        }
        func Trace(n: Int): Int { Print("trace $n"); return n }
        """;

    // The program of the acceptance criteria on the order of evaluation.
    private const string Box = """
        struct C(var N: Int, var M: Int) {
            mutating func Bump(): Int { N = 10; M = 7; return 5 }
            func Sum(k: Int): Int = N + k
            mutating func Add(k: Int): Int { N += k; return N }
        }
        struct Box(var A: C) {
            mutating func Bump(): Int = A.Bump()
            mutating func AddInside() { A.N += Bump() }
            mutating func AssignInside() { A.N = Bump() }
            mutating func SumInside(): Int = A.Sum(Bump())
            mutating func CallInside(): Int = A.Add(Bump())
        }
        """;

    [Fact]
    public Task ChangesOutside_ReachTheOriginal() => AssertRunsAsync($$"""
        {{Pair}}
        func Main() {
            var p = Pair(Counter(0), Counter(0))
            p.A.Count = 1
            p.A.Increment()
            p.B.Count += 3
            p.B.Count++
            Print("${p.A.Count} ${p.B.Count} ${p == Pair(Counter(2), Counter(4))}")
        }
        """, "2 4 true\n");

    [Fact]
    public Task ChangesInside_ReachTheOriginal() => AssertRunsAsync($$"""
        {{Pair}}
        func Main() {
            var p = Pair(Counter(0), Counter(0))
            p.Change()
            Print("${p.A.Count} ${p.B.Count}")
            var o = Outer(Pair(Counter(0), Counter(0)), 5)
            o.Change()
            Print("${o.P.A.Count} ${o.P.B.Count} ${o.N}")
        }
        """, "2 4\n2 4 5\n");

    [Fact]
    public Task PathOfThreeStructs_IsStoredBackAtEachStep() => AssertRunsAsync($$"""
        {{Pair}}
        func Main() {
            var o = Outer(Pair(Counter(0), Counter(0)), 5)
            o.P.A.Count = 1
            o.P.A.Increment()
            o.P.B.Count += 3
            let old = o.P.B.Count++
            let new = ++o.P.B.Count
            Print("${o.P.A.Count} ${o.P.B.Count} ${o.N} $old $new")
            o.P.Change()
            Print("${o.P.A.Count} ${o.P.B.Count}")
            o.P.B = Counter(9)
            Print("${o.P.A.Next()} ${o.P.NextOfA()} ${o.P.A.Count} ${o.P.B.Get()}")
            (o.P).A.Count = 7
            ((o.P).A).Increment()
            Print(o.P.A.Count)
        }
        """, "2 5 5 3 5\n2 9\n3 4 4 9\n8\n");

    [Fact]
    public Task Copies_StayUnchanged() => AssertRunsAsync($$"""
        {{Pair}}
        struct Holder(let Held: Pair)
        func Changed(p: Pair): Pair {
            var own = p
            own.A.Count = 50
            own.B.Increment()
            return own
        }
        func Main() {
            var a = Pair(Counter(1), Counter(2))
            var b = a
            let h = Holder(a)
            var inner = a.A
            b.A.Count = 10
            b.B.Increment()
            inner.Count = 20
            let c = Changed(a)
            Print("${a.A.Count} ${a.B.Count}")
            Print("${b.A.Count} ${b.B.Count} ${c.A.Count} ${c.B.Count} ${h.Held.A.Count} ${h.Held.B.Count}")
            for i in 1...2 {
                var fresh = Pair(Counter(0), Counter(0))
                fresh.A.Increment()
                Print(fresh.A.Count)
            }
        }
        """, "1 2\n10 3 50 3 1 2\n1\n1\n");

    [Fact]
    public Task MutatingCall_KeepsItsChange_WhereverItIs() => AssertRunsAsync($$"""
        {{Pair}}
        func Both(a: Int, b: Int): Int = a * 10 + b
        func Main() {
            var p = Pair(Counter(0), Counter(0))
            Print(Both(p.A.Next(), p.A.Next()))
            Print(Both(b: p.A.Next(), a: p.A.Next()))
            Print("${p.A.Next()} ${p.A.Next()}")
            if p.A.Next() == 7 { p.B.Increment() } else { p.B.Count = 100 }
            while p.A.Next() < 10 { p.B.Increment() }
            let chosen = p.B.Next() > 3 ? p.B.Next() : -1
            Print("${p.A.Count} ${p.B.Count} $chosen ${p.A.Next() + p.B.Next()}")
        }
        """, "12\n43\n5 6\n10 5 5 17\n");

    [Fact]
    public Task MutatingMethod_KeepsChangesOfANestedStruct_WhenItReturnsEarlyOrCallsItself() => AssertRunsAsync($$"""
        {{Pair}}
        struct Runner(var P: Pair) {
            mutating func Run(n: Int): Int {
                P.A.Count += n
                if n == 0 { return P.A.Next() }
                return Run(n - 1)
            }
        }
        func Main() {
            var r = Runner(Pair(Counter(0), Counter(0)))
            Print("${r.Run(3)} ${r.P.A.Count}")
        }
        """, "7 7\n");

    [Theory]
    [InlineData("c.N += c.Bump()", "6 7")]
    [InlineData("c.N = c.Bump()", "5 7")]
    [InlineData("Print(c.Sum(c.Bump()))", "15\n10 7")]
    [InlineData("Show(c, c.Bump())", "1 0 5\n10 7")]
    public Task OrderOfEvaluation_OnAVariable(string statement, string expected) => AssertRunsAsync($$"""
        {{Box}}
        func Show(c: C, k: Int) { Print("${c.N} ${c.M} $k") }
        func Main() {
            var c = C(1, 0)
            {{statement}}
            Print("${c.N} ${c.M}")
        }
        """, $"{expected}\n");

    [Theory]
    // The right side and the arguments run before the copy is read, but `+=` reads it first.
    [InlineData("b.A.N = b.Bump()", "5 7")]
    [InlineData("b.A.N += b.Bump()", "6 0")]
    [InlineData("Print(b.A.Add(b.Bump()))", "15\n15 7")]
    // A method that is not `mutating` runs on a copy that is read before the arguments.
    [InlineData("Print(b.A.Sum(b.Bump()))", "6\n10 7")]
    [InlineData("b.AddInside()", "6 7")]
    [InlineData("b.AssignInside()", "5 7")]
    [InlineData("Print(b.SumInside())", "15\n10 7")]
    [InlineData("Print(b.CallInside())", "15\n15 7")]
    public Task OrderOfEvaluation_OnANestedStruct(string statement, string expected) => AssertRunsAsync($$"""
        {{Box}}
        func Main() {
            var b = Box(C(1, 0))
            {{statement}}
            Print("${b.A.N} ${b.A.M}")
        }
        """, $"{expected}\n");

    [Fact]
    public Task MethodThatIsNotMutating_RunsInPlaceInsideTheStruct() => AssertRunsAsync("""
        struct C(let N: Int) {
            func Sum(k: Int): Int = N + k
            func Two(a: Int, b: Int): Int = N * 100 + a * 10 + b
        }
        struct Box(var A: C, let B: C) {
            func OfVar(): Int {
                var me = self
                return me.A.Sum(if true { me = Box(C(9), C(8)); 1 } else { 2 })
            }
            func OfLet(): Int {
                var me = self
                return me.B.Sum(if true { me = Box(C(9), C(8)); 1 } else { 2 })
            }
            func Named(): Int {
                var me = self
                return me.B.Two(b: if true { me = Box(C(9), C(8)); 1 } else { 2 }, a: me.A.N)
            }
            mutating func OfSelf(): Int = A.Sum(if true { self = Box(C(9), C(8)); 1 } else { 2 })
        }
        func Main() {
            var b = Box(C(1), C(2))
            Print("${b.OfVar()} ${b.OfLet()} ${b.Named()} ${b.OfSelf()}")
        }
        """, "10 9 891 10\n");

    [Fact]
    public Task Arguments_AreEvaluatedOnceInSourceOrder_BeforeTheCopyIsRead() => AssertRunsAsync($$"""
        {{Pair}}
        struct Sum(var Total: Int) {
            mutating func Add(a: Int, b: Int = Total, c: Int = 1000): Int {
                Total = Total * 2 + a * 100 + b * 10 + c
                return Total
            }
        }
        struct Holder(var S: Sum) {
            mutating func Set(n: Int): Int { S.Total = n; return n }
        }
        func Main() {
            var h = Holder(Sum(1))
            Print(h.S.Add(c: Trace(3), a: Trace(1), b: Trace(2)))
            Print(h.S.Total)
            h.S.Total = 0
            var n = 1
            Print(h.S.Add(n, n++, n))
            h.S.Total = 5
            // The default sees the struct that the last argument changed.
            Print(h.S.Add(1, c: h.Set(2)))
        }
        """, "trace 3\ntrace 1\ntrace 2\n125\n125\n112\n126\n");

    [Fact]
    public Task JumpsOutOfTheValue_LeaveTheStructUnchanged() => AssertRunsAsync($$"""
        {{Pair}}
        func Assign(p: Pair, stop: Bool): Int {
            var own = p
            for i in 1...3 {
                own.A.Count = if i == 2 { continue } else { i }
                own.B.Count += if i == 3 { break } else { i }
            }
            own.A.Count = stop ? return own.A.Count * 10 + own.B.Count : 7
            return own.A.Count
        }
        struct Adder(var C: Counter) {
            mutating func Add(n: Int): Int { C.Count += n; return C.Count }
        }
        struct Deep(var D: Adder)
        func Call(stop: Bool): Int {
            var d = Deep(Adder(Counter(1)))
            Print(100 + d.D.Add(if stop { return d.D.C.Count } else { 4 }))
            return d.D.C.Count
        }
        func Main() {
            let p = Pair(Counter(0), Counter(0))
            Print("${Assign(p, stop: true)} ${Assign(p, stop: false)}")
            Print(Call(stop: true))
            Print(Call(stop: false))
        }
        """, "31 7\n1\n105\n5\n");

    [Fact]
    public void CodeThatThrows_StoresNoCopyBack() => WithLoadedProgram("""
        struct Part(var N: Int) {
            mutating func Break(by: Int): Int { N = 99; return N / by }
        }
        struct Middle(var P: Part)
        struct Whole(var M: Middle) {
            mutating func Assign(zero: Int) { M.P.N = 1 / zero }
            mutating func Add(zero: Int) { M.P.N += 1 / zero }
            mutating func Argument(zero: Int) { M.P.Break(1 / zero) }
            mutating func Call(zero: Int) { M.P.Break(zero) }
        }
        func Main() { }
        """, static program =>
    {
        var middle = Create("Middle", Create("Part", 5));
        var whole = Create("Whole", middle);
        foreach (var method in (string[])["Assign", "Add", "Argument", "Call"])
        {
            var exception = Assert.Throws<TargetInvocationException>(() => whole.GetType().GetMethod(method)!.Invoke(whole, [0]));
            Assert.IsType<DivideByZeroException>(exception.InnerException);
            Assert.Equal(middle, whole.GetType().GetProperty("M")!.GetValue(whole));
        }

        whole.GetType().GetMethod("Call")!.Invoke(whole, [1]);
        Assert.Equal(Create("Middle", Create("Part", 99)), whole.GetType().GetProperty("M")!.GetValue(whole));

        object Create(string type, object argument)
            => Activator.CreateInstance(program.Assembly.GetType(type, throwOnError: true)!, argument)!;
    });

    [Fact]
    public Task OtherValuesOfTheStruct_AreUsedInPlaceInItsBody() => AssertRunsAsync("""
        struct Node(var N: Int, let Id: Int) {
            func Same(other: Node): Bool = N == other.N && Id == other.Id
            func Raised(): Node { var copy = self; copy.N += 1; return copy }
        }
        struct Link(var To: Node, let From: Node) {
            func Moved(other: Link): Link {
                var copy = other
                copy.To.N = From.N + other.From.N
                copy.To.N++
                return copy
            }
        }
        struct Chain(var L: Link, let Next: Link) {
            // 'To' belongs to another struct, so it is used through its accessors here.
            mutating func Step(): Int {
                L.To.N += 1
                L.To = Next.From
                L.To.N *= 5
                return L.To.N
            }
        }
        func Main() {
            let a = Node(1, 2)
            Print("${a.Same(Node(1, 2))} ${a.Same(a.Raised())}")
            let l = Link(Node(1, 1), Node(20, 2))
            let m = l.Moved(l)
            Print("${l.To.N} ${m.To.N} ${m.To.Id}")
            var c = Chain(l, m)
            Print("${c.Step()} ${c.L.To.N} ${c.L.To.Id} ${c.Next.To.N}")
        }
        """, "true false\n1 41 1\n100 100 2 41\n");

    [Fact]
    public Task OwnFieldsOfAStructInAPropertyOfAnother_AreChangedInACopyThatIsStoredBack() => AssertRunsAsync("""
        struct C(var N: Int, var In: Part) {
            mutating func Up() { N += 1 }
            func Changed(b: Box): Box {
                var q = b
                q.A.N = 5
                q.A.N += N
                q.A.N++
                q.A.Up()
                q.A.In.X = q.A.N
                q.A.In.X += 1
                return q
            }
        }
        struct Part(var X: Int)
        struct Box(var A: C, let Id: Int)
        func Main() {
            let b = Box(C(1, Part(0)), 7)
            let q = C(10, Part(0)).Changed(b)
            Print("${q.A.N} ${q.A.In.X} ${q.Id} ${b.A.N} ${b.A.In.X}")
        }
        """, "17 18 7 1 0\n");

    [Fact]
    public Task DefaultsInsideAStruct_UseItsPropertiesInPlace() => AssertRunsAsync("""
        struct C(var N: Int) { mutating func Up(): Int { N += 1; return N } }
        struct Box(var A: C, let B: Int = if true { var made = Box(A, 7); made.A.Up() + made.B } else { 0 }) {
            func F(n: Int = A.N, m: Int = if true { var me = self; me.A.Up() } else { 0 }): Int = n * 10 + m
        }
        func Main() {
            let b = Box(C(1))
            Print("${b.B} ${b.F()} ${b.A.N}")
        }
        """, "9 12 1\n");

    [Fact]
    public Task DotNetStructOutside_IsStoredBackAfterAnAssignment_ButNotAfterACall() => AssertRunsAsync("""
        struct H(var P: System.Drawing.Point, let Q: System.Drawing.Point)
        func Main() {
            var h = H(System.Drawing.Point(1, 2), System.Drawing.Point(3, 4))
            h.P.X = 9
            h.P.Y += 5
            h.P.Y++
            Print("${h.P.X} ${h.P.Y}")
            h.P.Offset(1, 1)
            h.Q.Offset(1, 1)
            Print("${h.P.X} ${h.P.Y} ${h.Q.X} ${h.Q.Y}")
        }
        """, "9 8\n9 8 3 4\n");

    [Fact]
    public Task DotNetStructInside_ChangesInPlace_WhereItMayChange() => AssertRunsAsync("""
        struct H(var P: System.Drawing.Point, let Q: System.Drawing.Point) {
            mutating func Change() {
                P.X = 9
                P.Offset(1, 1)
                self.P.Y += 10
                Q.Offset(1, 1)
            }
            func Keep(): Int {
                P.Offset(1, 1)
                self.P.Offset(1, 1)
                var copy = self
                copy.P.Offset(100, 1)
                copy.Q.Offset(100, 1)
                return copy.P.X + copy.Q.X
            }
        }
        func Main() {
            var h = H(System.Drawing.Point(1, 2), System.Drawing.Point(3, 4))
            h.Change()
            Print("${h.P.X} ${h.P.Y} ${h.Q.X} ${h.Q.Y}")
            Print("${h.Keep()} ${h.P.X} ${h.P.Y}")
        }
        """, "10 13 3 4\n113 10 13\n");

    [Fact]
    public Task FieldsSettersAndIndexersOfADotNetStruct_ChangeIt() => AssertRunsAsync("""
        struct H(var S: Spot, var L: Line, var C: Cells, var R: Segment, let F: SpotReference) {
            mutating func Change() {
                S.X += 1
                S.Move(10)
                Print(S.Ticks)
                L.From.X = 5
                L.From.Move(1)
                C[1] += 3
            }
            func Read(): Int = S.Move(1) + S.Ticks
        }
        func Trace(n: Int): Int { Print("trace $n"); return n }
        func Main() {
            let values = Arrays.Numbers()
            let target = Fields()
            var h = H(Spot(1), Line(), Cells(), Segment(values), SpotReference(target))
            h.S.X = 2
            h.S.X += 1
            h.S.Y = 4
            h.S.Y--
            // A method or getter that may change the struct runs on a copy.
            Print("${h.S.Move(5)} ${h.S.Ticks} ${h.S.X} ${h.S.Y}")
            h.L.From.X = 7
            h.L.From.Y += 2
            h.L.From.Move(5)
            Print("${h.L.From.X} ${h.L.From.Y}")
            h.C[Trace(0)] = Trace(1)
            h.C[Trace(1)] += Trace(2)
            let old = h.C[Trace(1)]++
            Print("${h.C[0]} ${h.C[1]} $old")
            // These setters do not change their struct, so nothing is stored back.
            h.F.X = 8
            h.F.X += 1
            h.R[0] = 7
            h.R[1] += 1
            Print("${target.Spot.X} ${values[0]} ${values[1]}")
            h.Change()
            Print("${h.S.X} ${h.L.From.X} ${h.C[1]} ${h.Read()} ${h.S.X}")
        }
        """, """
        8 4 3 3
        7 2
        trace 0
        trace 1
        trace 1
        trace 2
        trace 1
        1 3 2
        9 7 3
        15
        15 6 6 32 15

        """, WithLibrary);

    [Fact]
    public Task FieldOfADotNetStructInAProperty_IsPassedByReferenceInside() => AssertRunsAsync("""
        struct H(var S: Spot, let F: Spot, var N: Int, let T: String) {
            mutating func Change(): Int {
                ByReference.Marshalled(&S.X)
                Int.TryParse("40", &self.S.X)
                return ByReference.Add(&S.X, 2)
            }
            func Read(): String {
                // A property is no variable, but a field of a struct in one is.
                let same = "${ByReadOnlyReference.AreSame(N, N)} ${ByReadOnlyReference.AreSame(S.X, S.X)}"
                return "$same ${ByReadOnlyReference.Sum(S, F)} ${ByReadOnlyReference.AreSame(F.X, F.X)} ${ByReadOnlyReference.Variable(F.X)}"
            }
        }
        func Main() {
            var h = H(Spot(1), Spot(2), 3, "a")
            Print("${h.Change()} ${h.S.X}")
            Print(h.Read())
            Print("${ByReadOnlyReference.AreSame(h.S.X, h.S.X)} ${ByReadOnlyReference.Sum(h.S, h.F)}")
        }
        """, "42 42\nfalse true 44 true ref readonly 2\nfalse 44\n", WithLibrary);

    [Fact]
    public Task MembersOfALetProperty_AreUsedInPlaceInside() => AssertRunsAsync("""
        struct Inner(let N: Int, var S: Spot) { func Get(): Int = N }
        struct H(let I: Inner, let S: Spot, let N: Int, let T: String, let D: System.DateTime) {
            func Read(): String {
                let moved = S.Move(5) + S.Ticks + I.S.Move(7)
                return "$moved ${S.X} ${S.Start} ${I.Get()} ${I.N} ${I.S.X} ${N.ToString()} ${N.CompareTo(3)} ${T.Length} ${D.Year}"
            }
            func Same(other: H): Bool = I == other.I && I.Equals(other.I) && N.Equals(other.N) && S.Equals(other.S) && I.GetHashCode() == other.I.GetHashCode()
        }
        func Main() {
            let h = H(Inner(4, Spot(6)), Spot(1), 3, "ab", System.DateTime(2024, 1, 1))
            Print(h.Read())
            Print("${h.Same(h)} ${h.Same(H(Inner(4, Spot(7)), Spot(1), 3, "ab", h.D))}")
        }
        """, "21 1 1 4 4 6 3 0 2 2024\ntrue false\n", WithLibrary);

    [Fact]
    public Task FieldOfADotNetStructInAProperty_IsPassedByReferenceOutside() => AssertRunsAsync("""
        struct H(var S: Spot, var L: Line)
        struct Outer(var H: H)
        func Main() {
            var h = H(Spot(1), Line())
            ByReference.Marshalled(&h.S.X)
            ByReference.GetBoth(&h.L.From.X, &h.L.To.X)
            Print("${h.S.X} ${h.L.From.X} ${h.L.To.X}")
            ByReference.Swap(&h.S.X, &h.L.From.X)
            var o = Outer(h)
            ByReference.Swap(&o.H.L.To.X, &o.H.S.X)
            Print("${h.S.X} ${h.L.From.X} ${o.H.S.X} ${o.H.L.To.X}")
        }
        """, "2 1 2\n1 2 2 1\n", WithLibrary);

    [Theory]
    [InlineData("&h.F.X", "SILK2087 4:29: Cannot change 'X' because 'F' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("&k.S.X", "SILK2087 4:29: Cannot change 'X' because 'k' is declared with 'let'; declare it with 'var' to allow changes")]
    public void FieldOfACopyThatMayNotChange_CannotBePassedByReference(string argument, string error) => AssertDiagnostics(WithLibrary, $$"""
        struct H(var S: Spot, let F: Spot)
        func Main() {
        var h = H(Spot(1), Spot(2)); let k = h
        ByReference.Marshalled({{argument}})
        }
        """, error);

    [Fact]
    public void ReferenceToAFieldThatMayNotChange_IsAnErrorInside() => AssertDiagnostics(WithLibrary, """
        struct H(var S: Spot, let F: Spot) {
            func Keep() { ByReference.Marshalled(&S.X) }
            mutating func Change() { ByReference.Marshalled(&F.X) }
        }
        func Main() { }
        """,
        "SILK2087 2:45: Cannot change 'X' because 'H.Keep' is not 'mutating'; mark it 'mutating' to allow changes",
        "SILK2087 3:56: Cannot change 'X' because 'F' is declared with 'let'; declare it with 'var' to allow changes");
}
