using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The methods of classes: how calls choose them and evaluate their arguments, what the names in
/// their bodies mean, and <c>self</c> (sections 4.4.9, 4.16 and 4.17).
/// </summary>
public sealed class ClassMethodTests
{
    [Fact]
    public Task Methods_HaveBlockAndExpressionBodies_AndCallEachOther() => AssertRunsAsync("""
        class Maths(let Base: Int) {
            func Double(n: Int) = n * 2
            func Quadruple(n: Int) = Double(self.Double(n))
            func Factorial(n: Int): Int = n <= 1 ? 1 : n * Factorial(n - 1)
            func IsEven(n: Int): Bool = n == 0 || IsOdd(n - 1)
            func IsOdd(n: Int): Bool { return n != 0 && self.IsEven(n - 1) }
            func Tell() { Print("base $Base") }
            func New() = Maths(Base + 1)
        }
        func Main() {
            let m = Maths(1)
            Print("${m.Quadruple(3)} ${m.Factorial(5)} ${m.IsEven(7)} ${m.IsOdd(7)}")
            m.Tell()
            m.New().New().Tell()
        }
        """, "12 120 false true\nbase 1\nbase 3\n");

    [Theory]
    [InlineData("a.")]
    [InlineData("")]
    [InlineData("self.")]
    public Task Overloads_NamedArgumentsAndDefaults_WorkWithAndWithoutAReceiver(string receiver)
    {
        var calls = $$"""
            {{receiver}}Show(1)
                {{receiver}}Show("s")
                {{receiver}}Show(1, 2)
                {{receiver}}Pair(b: T(1), a: T(2))
                {{receiver}}Pair(T(3))
                {{receiver}}Pair(b: 4)
            """;
        return AssertRunsAsync($$"""
            func T(n: Int): Int { Print("eval $n"); return n }
            class A {
                func Show(n: Int) { Print("int $n") }
                func Show(s: String) { Print("string $s") }
                func Show(a: Int, b: Int) { Print("two $a $b") }
                func Pair(a: Int = 10, b: Int = a + 1) { Print("$a $b") }
                func Run() {
                    {{(receiver == "a." ? "" : calls)}}
                }
            }
            func Main() {
                let a = A()
                {{(receiver == "a." ? calls : "a.Run()")}}
            }
            """, "int 1\nstring s\ntwo 1 2\neval 1\neval 2\n2 1\neval 3\n3 4\n10 4\n");
    }

    [Fact]
    public Task Receiver_IsEvaluatedOnce_BeforeTheArguments() => AssertRunsAsync("""
        class Total(var Sum: Int) {
            func Add(n: Int, m: Int = Sum): Total {
                Sum += n + m
                return self
            }
        }
        class Source(let Made: Total) {
            func Next(): Total { Print("next"); return Made }
        }
        func Arg(n: Int): Int { Print("arg $n"); return n }
        func Main() {
            let s = Source(Total(1))
            s.Next().Add(Arg(1), Arg(2))
            Print(s.Made.Sum)
            s.Next().Add(Arg(3)).Add(m: Arg(4), n: Arg(5))
            Print(s.Made.Sum)
            s.Next().Sum = Arg(6)
            s.Next().Sum += Arg(7)
            s.Next().Sum++
            Print(s.Made.Sum)
        }
        """, "next\narg 1\narg 2\n4\nnext\narg 3\narg 4\narg 5\n20\nnext\narg 6\nnext\narg 7\nnext\n14\n");

    [Fact]
    public Task PropertyName_AndSelf_MeanTheSameProperty_UnlessALocalHidesIt() => AssertRunsAsync("""
        class Counter(var Count: Int) {
            func Bump() {
                Count++
                self.Count += 10
            }
            func Set(Count: Int) { self.Count = Count }
            func Local(): Int {
                let Count = 100
                return Count + self.Count
            }
        }
        func Main() {
            let c = Counter(1)
            c.Bump()
            Print(c.Count)
            c.Set(5)
            Print(c.Count)
            Print(c.Local())
        }
        """, "12\n5\n105\n");

    [Fact]
    public Task Self_IsAnOrdinaryReferenceToTheObject() => AssertRunsAsync("""
        class Log(var Last: Item)
        class Item(let Name: String, var N: Int) {
            func Me() = self
            func Keep(log: Log) { log.Last = self }
            func Send() { Bump(self) }
            func Through() {
                let me = self
                me.N += 100
                Print("$N")
            }
            func Show() {
                Print(self)
                Print("${self}")
            }
        }
        func Bump(i: Item) { i.N++ }
        func Main() {
            let a = Item("a", 1)
            a.Me().N = 5
            a.Send()
            Print(a.N)
            let log = Log(Item("b", 2))
            a.Keep(log)
            log.Last.N = 7
            Print(a.N)
            a.Through()
            a.Show()
        }
        """, "6\n7\n107\nItem\nItem\n");

    [Fact]
    public void AssigningSelf_IsAnError() => AssertDiagnostics("""
        class A(var X: Int) {
            func F(o: A) {
                self = o
                self = A(1)
            }
        }
        func Main() { self = A(1) }
        """,
        "SILK2128 3:9: Cannot assign to 'self' in a class",
        "SILK2128 4:9: Cannot assign to 'self' in a class",
        "SILK2101 7:15: 'self' can be used only in a member of a type");

    [Fact]
    public Task DefaultOfAMethod_ReadsSelfMembersAndEarlierParameters() => AssertRunsAsync("""
        class Counter(var Count: Int) {
            func Pad(by: Int = Count): Int = Count + by
            func More(a: Int, b: Int = a + self.Count, c: Int = Twice(b)): Int = c
            func Twice(n: Int): Int = n * 2
            func Same(other: Counter = self): Bool = other.Equals(self)
            func Around(): Int = Pad() + More(1)
        }
        func Main() {
            let c = Counter(2)
            Print(c.Pad())
            Print(c.Pad(5))
            Print(c.More(1))
            Print("${c.Same()} ${c.Same(Counter(2))}")
            Print(c.Around())
        }
        """, "4\n7\n6\ntrue false\n10\n");

    [Theory]
    [InlineData("Count++", "2:17")]
    [InlineData("self.Count++", "2:22")]
    [InlineData("if true { Count = 1; 1 } else { 2 }", "2:27")]
    [InlineData("if true { self.Count += 1; 1 } else { 2 }", "2:32")]
    public void AssignmentInADefault_IsAnError(string value, string position) => AssertDiagnostics(
        $"class A(var Count: Int) {{\nfunc F(n: Int = {value}) {{ }}\n}}\nfunc Main() {{ A(1).F() }}",
        $"SILK2087 {position}: Cannot change 'Count' because a default value cannot change 'self'");

    [Theory]
    [InlineData("self.A")]
    [InlineData("F()")]
    public void SelfInAConstructorDefault_IsAnError(string value) => AssertDiagnostics(
        $"class S(let A: Int, let B: Int = {value}) {{ func F(): Int = 1 }}\nfunc Main() {{ }}",
        "SILK2120 1:34: The default value of constructor parameter 'B' cannot use 'self'");

    [Fact]
    public Task MembersOfAny_WorkOnAnObject() => AssertRunsAsync("""
        class A(let N: Int) {
            func Own(): String = ToString() + GetType().Name
            func Equals(n: Int): Bool = N == n
        }
        func Main() {
            let a = A(1)
            Print(a.ToString())
            Print(a.Own())
            Print(a.GetHashCode() == a.GetHashCode())
            Print("${a.Equals(1)} ${a.Equals(a)} ${a.Equals(A(1))}")
            Print(a)
            let any: Any = a
            Print(any.Equals(a))
        }
        """, "A\nAA\ntrue\ntrue true false\nA\ntrue\n");

    [Theory]
    [InlineData("h.Held.P.Q.X = h.Replace(b, 50)", "50 2")]
    [InlineData("h.Held.P.Q.X += h.Replace(b, 50)", "51 2")]
    [InlineData("h.Held.P.Q.Add(h.Replace(b, 50))", "51 2")]
    [InlineData("h.Held.P = P(Q(h.Replace(b, 50)))", "50 2")]
    public Task ChangeOfAStructInAnObject_StaysInTheObjectThatWasRead(string change, string values) => AssertRunsAsync($$"""
        struct Q(var X: Int) { mutating func Add(n: Int) { X += n } }
        struct P(var Q: Q)
        class C(var P: P)
        class H(var Held: C) { func Replace(c: C, n: Int): Int { Held = c; return n } }
        func Main() {
            let a = C(P(Q(1)))
            let b = C(P(Q(2)))
            let h = H(a)
            {{change}}
            Print("${a.P.Q.X} ${b.P.Q.X} ${h.Held.Equals(b)}")
        }
        """, $"{values} true\n");

    [Fact]
    public Task DefaultOfAMethod_CanChangeOtherObjects_AndCallMethodsThatChangeSelf() => AssertRunsAsync("""
        class Cell(var X: Int)
        class A(var N: Int, let Other: Cell) {
            func Next(): Int { N++; return N }
            func Set(n: Int = if true { Other.X = 5; 1 } else { 2 }): Int = n + Other.X
            func Take(n: Int = Next()): Int = n * 10
        }
        func Main() {
            let a = A(1, Cell(0))
            Print("${a.Set()} ${a.Take()} ${a.Take()} ${a.N}")
        }
        """, "6 20 30 3\n");

    [Theory]
    [InlineData("if true { S.V = 2; 1 } else { 2 }", "SILK2087 3:33: Cannot change 'V' because a default value cannot change 'self'")]
    [InlineData("S.V++", "SILK2087 3:23: Cannot change 'V' because a default value cannot change 'self'")]
    [InlineData("self.S.V++", "SILK2087 3:28: Cannot change 'V' because a default value cannot change 'self'")]
    [InlineData("S.Inc()", "SILK2105 3:23: Cannot call 'mutating' method 'St.Inc' because a default value cannot change 'self'")]
    public void DefaultOfAMethod_CannotChangeAStructInSelf(string value, string error) => AssertDiagnostics($$"""
        struct St(var V: Int) { mutating func Inc(): Int { V++; return V } }
        class A(var S: St) {
            func F(n: Int = {{value}}) { }
        }
        func Main() { }
        """, error);

    [Fact]
    public Task MutatingMethod_OfAStructInAProperty_ChangesTheProperty() => AssertRunsAsync("""
        struct Money(var Cents: Int) { mutating func Add(n: Int) { Cents += n } }
        class Account(var Balance: Money) { func Deposit(n: Int) { Balance.Add(n) } }
        struct Bank(let Main: Account)
        func Main() {
            let a = Account(Money(1))
            a.Deposit(2)
            a.Balance.Add(3)
            a.Balance.Cents++
            let bank = Bank(a)
            bank.Main.Balance.Cents += 10
            Print(a.Balance)
        }
        """, "Money(Cents=17)\n");
}
