using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Changing the structs that the program declares: assignment of their <c>var</c> properties,
/// <c>mutating</c> methods and assignment of <c>self</c> (rules 4.4, 4.4.4 and 6.6).
/// </summary>
public sealed class StructMutationTests
{
    private const string Counter = """
        struct Counter(var Count: Int) {
            mutating func Increment() { Count += 1 }
            func Get(): Int = Count
        }
        """;

    [Fact]
    public Task MutatingMethodAndAssignment_ChangeAVar() => AssertRunsAsync($$"""
        {{Counter}}
        func Main() {
            var c = Counter(0)
            c.Increment()
            Print(c.Count)
            c.Count += 1
            Print(c.Get())
            c.Count = 7
            c.Increment()
            Print(c.Get())
        }
        """, "1\n2\n8\n");

    [Fact]
    public Task CopyOfAParameter_DoesNotChangeTheStructOfTheCaller() => AssertRunsAsync($$"""
        {{Counter}}
        func Next(c: Counter): Int {
            var d = c
            d.Increment()
            d.Count *= 10
            return d.Count
        }
        func Main() {
            var c = Counter(1)
            Print(Next(c))
            Print(c.Count)
        }
        """, "20\n1\n");

    [Fact]
    public Task CompoundAssignments_ChangeAProperty() => AssertRunsAsync($$"""
        {{Counter}}
        func Main() {
            var c = Counter(20)
            c.Count += 5
            c.Count -= 1
            c.Count *= 3
            c.Count /= 2
            c.Count %= 10
            Print(c.Count)
        }
        """, "6\n");

    [Fact]
    public Task IncrementAndDecrement_GiveTheirValue_AndCanBeStatements() => AssertRunsAsync("""
        struct Counter(var Count: Int) {
            mutating func Steps() {
                Count++
                --self.Count
                let old = Count++
                let new = ++self.Count
                Print("$old $new $Count")
            }
        }
        func Main() {
            var c = Counter(0)
            c.Count++
            ++c.Count
            c.Count--
            let old = c.Count++
            let new = ++c.Count
            Print("$old $new ${c.Count-- + --c.Count} ${c.Count}")
            c.Steps()
        }
        """, "1 3 4 1\n1 3 3\n");

    [Fact]
    public Task PropertyTypes_FollowTheRulesOfLocals() => AssertRunsAsync("""
        struct S(var B: Byte, var D: Double, var Name: String, var Any: Any, var At: DateTime)
        func Main() {
            var s = S(255, 0.5, "a", "", DateTime(1L))
            s.B++
            s.D = 1
            s.D += 1
            s.Name += 1
            s.Name += true
            s.Any = 5
            s.At = DateTime(2L)
            Print("${s.B} ${s.D} ${s.Name} ${s.Any} ${s.At.Ticks}")
            s.B--
            s.B = 7 > 6 ? 200 : 3
            Print(s.B)
        }
        """, "0 2 a1true 5 2\n200\n");

    [Fact]
    public Task ClassObjectInALetProperty_CanChange() => AssertRunsAsync("""
        struct Log(let Text: System.Text.StringBuilder) {
            func Clear() { Text.Length = 0 }
        }
        func Main() {
            let log = Log(System.Text.StringBuilder("abc"))
            log.Text.Length = 1
            Print(log.Text)
            log.Clear()
            Print(log.Text.Length)
        }
        """, "a\n0\n");

    [Fact]
    public Task MutatingMethod_ChangesSelfThroughOtherMethods() => AssertRunsAsync("""
        struct Counter(var Count: Int) {
            mutating func Add(n: Int = Count): Int {
                Count = Count + n
                return self.Count
            }
            mutating func Twice(): Int = Add(1) + self.Add(n: 1)
            mutating func Down() {
                if Count == 0 { return }
                self.Count -= 1
                Down()
            }
            mutating func Shadow(Count: Int) { self.Count = Count }
        }
        func Main() {
            var c = Counter(3)
            Print(c.Add())
            Print(c.Twice())
            Print(c.Count)
            c.Down()
            Print(c.Count)
            c.Shadow(9)
            Print(c.Count)
        }
        """, "6\n15\n8\n0\n9\n");

    [Fact]
    public Task MethodThatIsNotMutating_ChangesItsOwnCopyOfSelf() => AssertRunsAsync("""
        struct Counter(var Count: Int) {
            mutating func Increment() { Count += 1 }
            func Next(): Counter {
                var copy = self
                copy.Increment()
                copy.Count += 1
                return copy
            }
        }
        func Main() {
            let c = Counter(1)
            Print("${c.Next().Count} ${c.Count}")
        }
        """, "3 1\n");

    [Fact]
    public Task Overloads_AreChosenByParameterTypes_WhetherMutatingOrNot() => AssertRunsAsync("""
        struct S(var X: Int) {
            func Set(text: String): Int = X
            mutating func Set(n: Int): Int { X = n; return X }
            mutating func Set(n: Double): Int { X = -1; return X }
        }
        func Main() {
            var s = S(0)
            Print("${s.Set(5)} ${s.Set("a")} ${s.Set(1.5)} ${s.Set("a")}")
            let fixed = S(3)
            Print(fixed.Set("a"))
        }
        """, "5 5 -1 -1\n3\n");

    [Fact]
    public Task AssigningSelf_ReplacesTheWholeStruct() => AssertRunsAsync("""
        struct Span(let Start: Int, let End: Int) {
            mutating func Clear() { self = Span(0, 0) }
            mutating func Swap() { self = Span(End, Start) }
            mutating func Widen(by: Int) {
                self = by < 0 ? self : if by == 0 { return } else { Span(Start - by, End + by) }
                Print("widened")
            }
        }
        struct Counter(var Count: Int) {
            mutating func Reset() { Count = 5; self = Counter(0); Count += 1 }
        }
        func Main() {
            var s = Span(1, 2)
            s.Swap()
            Print("${s.Start} ${s.End}")
            s.Widen(0)
            s.Widen(3)
            Print("${s.Start} ${s.End}")
            s.Clear()
            Print("${s.Start} ${s.End}")
            var c = Counter(9)
            c.Reset()
            Print(c.Count)
        }
        """, "2 1\nwidened\n-1 4\n0 0\n1\n");

    [Fact]
    public Task Parentheses_DoNotMakeACopy() => AssertRunsAsync($$"""
        {{Counter}}
        func Main() {
            var c = Counter(0)
            (c).Increment()
            ((c)).Count += 1
            Print(c.Count)
            (c).Count = 9
            Print((c).Count++ + c.Count)
        }
        """, "2\n19\n");

    [Fact]
    public Task DeferredLocals_ChangeOnceAssigned() => AssertRunsAsync($$"""
        {{Counter}}
        func Main() {
            var c: Counter
            c = Counter(1)
            c.Increment()
            c.Count += 1
            let d: Counter
            d = c
            Print("${c.Get()} ${d.Get()}")
        }
        """, "3 3\n");

    [Fact]
    public Task Assignment_EvaluatesItsValueBeforeTheStructChanges() => AssertRunsAsync("""
        struct C(var N: Int, var M: Int) {
            mutating func Bump(): Int { N = 10; M = 7; return 5 }
        }
        func Main() {
            var a = C(1, 0)
            a.N += a.Bump()
            Print("${a.N} ${a.M}")
            var b = C(1, 0)
            b.N = b.Bump()
            Print("${b.N} ${b.M}")
        }
        """, "6 7\n5 7\n");

    [Fact]
    public Task ChangedStruct_IsComparedByItsNewValue() => AssertRunsAsync($$"""
        {{Counter}}
        struct Span(let Start: Int, var End: Int) {
            mutating func Move(by: Int): Bool {
                let before = self
                self = Span(Start + by, End + by)
                return self == before
            }
        }
        func Main() {
            var c = Counter(0)
            let before = c
            Print("${c == before} ${c.GetHashCode() == before.GetHashCode()}")
            c.Increment()
            Print("${c == before} ${c != before} ${c.Equals(Counter(1))} ${c.GetHashCode() == Counter(1).GetHashCode()}")
            c.Count--
            Print(c == before)
            var s = Span(1, 2)
            Print("${s.Move(0)} ${s.Move(1)} ${s == Span(2, 3)}")
        }
        """, "true true\nfalse true true true\ntrue\ntrue false true\n");

    [Fact]
    public Task Box_KeepsTheValueFromBeforeAChange() => AssertRunsAsync($$"""
        {{Counter}}
        struct Holder(var Held: Any)
        func Main() {
            var c = Counter(1)
            let box: Any = c
            var h = Holder(c)
            c.Increment()
            Print("${box == Counter(1)} ${box == c} ${h.Held == box}")
            h.Held = c
            c.Count = 9
            Print("${h.Held == Counter(2)} ${h.Held == box} ${c.Equals(h.Held)}")
        }
        """, "true false true\ntrue false false\n");

    [Fact]
    public Task Comparison_ReadsAStructBeforeALaterChange() => AssertRunsAsync("""
        struct C(var N: Int) {
            mutating func Bump(): C { N += 1; return self }
        }
        func Main() {
            var c = C(1)
            Print("${c == c.Bump()} ${c.Bump() == c} ${c.N}")
        }
        """, "false true 3\n");

    [Fact]
    public void DotNet_ChangesAStructThroughItsSetterAndMethod()
        => WithLoadedProgram($$"""
            {{Counter}}
            func Main() { }
            """, static program =>
        {
            var type = program.Assembly.GetType("Counter", throwOnError: true)!;
            var counter = Activator.CreateInstance(type, 1);
            type.GetProperty("Count")!.SetValue(counter, 5);
            type.GetMethod("Increment")!.Invoke(counter, null);
            Assert.Equal(6, type.GetProperty("Count")!.GetValue(counter));
        });
}
