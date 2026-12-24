using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Methods of the structs that the program declares: how they are called, what the names in them
/// mean, and <c>self</c> (section 4.2 and rules 4.17.6 and 4.17.7).
/// </summary>
public sealed class StructMethodTests
{
    private const string Counter = """
        struct Counter(var Count: Int) {
            func Get(): Int = Count
            func Pad(by: Int = Count): Int = Count + by
        }
        """;

    [Fact]
    public Task Method_ReadsAPropertyOfItsStruct() => AssertRunsAsync($$"""
        {{Counter}}
        func Main() { Print(Counter(3).Get()) }
        """, "3\n");

    [Fact]
    public Task Method_IsCalledOnEveryKindOfValue() => AssertRunsAsync($$"""
        {{Counter}}
        struct Holder(let Held: Counter)
        func Make(): Counter = Counter(4)
        func OfParameter(c: Counter): Int = c.Get()
        func Main() {
            let l = Counter(1)
            var v = Counter(2)
            Print("${l.Get()} ${v.Get()} ${OfParameter(Counter(3))} ${Make().Get()} ${Holder(Counter(5)).Held.Get()}")
            Print((l.Count == 1 ? v : l).Get())
            Print(if l.Count == 2 { v } else { Counter(6) }.Get())
        }
        """, "1 2 3 4 5\n2\n6\n");

    [Fact]
    public Task Methods_HaveBlockAndExpressionBodies_AndInferredReturnTypes() => AssertRunsAsync("""
        struct S(let Name: String) {
            func Block(n: Int): String {
                var result = ""
                for i in 1...n { result += Name }
                return result
            }
            func Inferred(n: Int) = Later(n).Length
            func Later(n: Int) = Block(n) + "!"
            func Nothing() = Print(Name)
            func Early(stop: Bool) {
                if stop { return }
                Print("on")
            }
        }
        func Main() {
            let s = S("ab")
            Print(s.Block(2))
            Print(s.Inferred(3))
            s.Nothing()
            s.Early(true)
            s.Early(false)
        }
        """, "abab\n7\nab\non\n");

    [Fact]
    public Task Methods_CanBeRecursive_AndMutuallyRecursive() => AssertRunsAsync("""
        struct Numbers(let Base: Int) {
            func Factorial(n: Int): Int = n <= 1 ? Base : n * Factorial(n - 1)
            func IsEven(n: Int) = n == 0 || self.IsOdd(n - 1)
            func IsOdd(n: Int): Bool = n != 0 && IsEven(n - 1)
        }
        func Main() {
            let n = Numbers(1)
            Print("${n.Factorial(5)} ${n.IsEven(4)} ${n.IsOdd(4)}")
        }
        """, "120 true false\n");

    [Fact]
    public Task Method_TakesDefaultsAndNamedArguments_InSourceOrder() => AssertRunsAsync("""
        func Trace(n: Int): Int { Print("eval $n"); return n }
        struct S(let X: Int) {
            func F(a: Int, b: Int = Trace(a + X), c: Int = Trace(b + 1)): String = "$X $a $b $c"
        }
        func Make(): S { Print("make"); return S(10) }
        func Main() {
            Print(Make().F(1))
            Print(Make().F(c: Trace(3), a: Trace(1)))
            Print(Make().F(c: Trace(3), b: Trace(2), a: Trace(1)))
        }
        """, "make\neval 11\neval 12\n10 1 11 12\nmake\neval 3\neval 1\neval 11\n10 1 11 3\nmake\neval 3\neval 2\neval 1\n10 1 2 3\n");

    [Fact]
    public Task MethodWithMoreThan32Defaults_FillsInEach()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 34).Select(static i => $"p{i}: Int = X"));
        var sum = string.Join(" + ", Enumerable.Range(0, 34).Select(static i => $"p{i}"));
        return AssertRunsAsync($$"""
            struct S(let X: Int) { func Sum({{parameters}}): Int = {{sum}} }
            func Main() { Print(S(1).Sum(p33: 100)) }
            """, "133\n");
    }

    [Fact]
    public Task DefaultValue_ReadsSelfAndItsMembers() => AssertRunsAsync($$"""
        {{Counter}}
        struct S(let X: Int) {
            func F(a: Int = self.X, b: Int = Twice(), c: S = self): Int = a + b + c.X
            func Twice(): Int = X * 2
        }
        func Main() {
            Print(Counter(2).Pad())
            Print(Counter(2).Pad(5))
            Print(S(1).F())
            Print(S(1).F(c: S(10)))
        }
        """, "4\n7\n4\n13\n");

    [Fact]
    public Task Overloads_AreChosenByTheirParameterTypes() => AssertRunsAsync("""
        struct S {
            func F(n: Int): String = "Int"
            func F(n: Double): String = "Double"
            func F(s: String): String = "String"
            func F(n: Int, m: Int): String = "two"
            func F(s: S): String = s.F(1) + F(1.5)
        }
        func Main() {
            let s = S()
            Print("${s.F(1)} ${s.F(2.5f)} ${s.F("")} ${s.F(1, 2)} ${s.F(s)} ${s.F(true ? 1 : 2.5)}")
        }
        """, "Int Double String two IntDouble Double\n");

    [Fact]
    public Task Self_IsTheWholeStruct() => AssertRunsAsync($$"""
        struct S(let X: Int) {
            func Get(): Int = X
            func Me(): S { return self }
            func Sum(): Int {
                let copy = self
                return self.X + self.Get() + XOf(self) + copy.X + Me().X + (true ? self : S(9)).X
            }
        }
        func XOf(s: S): Int = s.X
        func Main() { Print(S(2).Sum()) }
        """, "12\n");

    [Fact]
    public Task UnqualifiedName_IsALocal_ThenAMember_ThenATopLevelFunction_ThenABuiltIn() => AssertRunsAsync("""
        func Name(): String = "function"
        func Other(): String = "other"
        func Twice(s: String): String = s + s
        struct S(let Count: Int) {
            func Name(): String = "method"
            func Twice(n: Int): Int = n * 2
            func Print(value: Int) { Print("int $value") }
            func Parameter(Count: Int): Int = Count * 10 + self.Count
            func Local(): Int { let Count = 7; return Count * 10 + self.Count }
            func Levels() {
                let Name = 1
                Print(Name)
                Print(Name())
                Print(Other())
                Print(Twice(4))
                Print(Twice("a"))
            }
        }
        func Main() {
            let s = S(3)
            Print("${s.Parameter(5)} ${s.Local()}")
            s.Levels()
        }
        """, "53 73\nint 1\nmethod\nother\nint 8\naa\n");

    [Fact]
    public Task Property_HidesNoFunctionOfItsName() => AssertRunsAsync("""
        func Size(): Int = 5
        struct S(let Size: Int) { func Sum(): Int = Size + Size() }
        func Main() { Print(S(1).Sum()) }
        """, "6\n");

    [Fact]
    public Task Property_CanHaveTheNameOfAType_AndIsUsedThroughSelf() => AssertRunsAsync("""
        struct Point(let X: Int) { func Get(): Int = X }
        struct Line(let Point: Point, let String: Int) {
            func OfProperty(): Int = self.Point.X + Point(10).X + self.Point.Get() + self.String
            func OfParameter(point: Point): Int = point.X
            func OfLocal(): Int { let point = Point(5); return point.X }
            func OfType(): String = String.Concat("a", "b")
        }
        func Main() {
            let line = Line(Point(1), 100)
            Print("${line.OfProperty()} ${line.OfParameter(Point(2))} ${line.OfLocal()} ${line.OfType()}")
        }
        """, "112 2 5 ab\n");

    [Fact]
    public Task Calls_ChainOnResults_AndEvaluateTheReceiverOnceBeforeTheArguments() => AssertRunsAsync("""
        struct Point(let X: Int, let Y: Int) {
            func Moved(d: Int): Point { Print("move $d"); return Point(X + d, Y) }
        }
        func Make(): Point { Print("make"); return Point(1, 2) }
        func Trace(n: Int): Int { Print("eval $n"); return n }
        func Main() {
            Print(Make().Moved(Trace(1)).Moved(Trace(2)).X)
            Make().Moved(5)
        }
        """, "make\neval 1\nmove 1\neval 2\nmove 2\n4\nmake\nmove 5\n");

    [Fact]
    public Task StructsAndTheirMethods_CanBeUsedBeforeTheyAreDeclared()
    {
        // The two orders of the declarations are opposite.
        string[] declarations =
        [
            "func Main() { Print(Line(Point(1), Point(4)).Longer(Point(6)).Length()); Print(Shifted().X) }",
            "func Shifted(p: Point = Point(7).Moved(Point(1))) = p.Moved()",
            "struct Line(let A: Point, let B: Point) { func Length() = B.Minus(A)\nfunc Longer(end: Point): Line = Line(A, end) }",
            "struct Point(let X: Int) { func Moved(by: Point = Point(2)) = Point(X + by.X)\nfunc Minus(other: Point) = X - other.X }",
        ];
        return Task.WhenAll(
            AssertRunsAsync(string.Join('\n', declarations), "5\n10\n"),
            AssertRunsAsync(string.Join('\n', declarations.Reverse()), "5\n10\n"));
    }

    [Fact]
    public Task MethodNamedMain_IsNotTheEntryPoint() => AssertRunsAsync("""
        struct S { func Main() { Print("method") } }
        func Main() { Print("function"); S().Main() }
        """, "function\nmethod\n");

    [Fact]
    public Task MethodWithAnEscapedName_IsCalled() => AssertRunsAsync("""
        struct S { func `class`(): Int = 1 }
        func Main() { Print(S().class() + S().`class`()) }
        """, "2\n");

    [Fact]
    public Task CodeInAMethod_JumpsOutOfItsCalls() => AssertRunsAsync("""
        struct S(let X: Int) {
            func Add(a: Int, b: Int = X): Int = X + a + b
            func Find(limit: Int): Int {
                var i = 0
                while true {
                    i++
                    Add(1, if i < 3 { continue } else { 2 })
                    Add(if i == limit { return self.Add(i) } else { i })
                }
            }
        }
        func Main() { Print(S(100).Find(5)) }
        """, "205\n");

    private const string OwnOverloads = """
        struct M(let C: Int) {
            func ToString(digits: Int = 2): String = "mine $digits"
            func Equals(o: Any, strict: Bool = false): Bool = true
            func GetHashCode(seed: Int = 7): Int = seed
            func GetType(seed: Int = 7): Int = seed
            func ByName(): String = "${ToString()} ${Equals(5)} ${GetHashCode()} ${GetType()}"
            func OnSelf(): String = "${self.ToString()} ${self.Equals(5)} ${self.GetHashCode()} ${self.GetType()}"
        }
        """;

    [Theory]
    [InlineData("${m.ToString()} ${m.Equals(5)} ${m.GetHashCode()} ${m.GetType()}")]
    [InlineData("${m.ByName()}")]
    [InlineData("${m.OnSelf()}")]
    public Task OwnOverload_ComesBeforeTheMethodsOfAny(string calls) => AssertRunsAsync($$"""
        {{OwnOverloads}}
        func Main() {
            let m = M(1)
            Print("{{calls}}")
        }
        """, "mine 2 true 7 7\n");

    [Fact]
    public Task OwnOverload_IsUsedOnlyByCallsOnTheStruct() => AssertRunsAsync($$"""
        {{OwnOverloads}}
        func Main() {
            let m = M(1)
            let a: Any = m
            Print(m)
            Print("$m ${a.ToString()} ${a.Equals(5)} ${a.GetHashCode() == 7} ${a.GetType()}")
            Print("${m == M(1)} ${m == M(2)} ${m.Equals(M(2))}")
        }
        """, "M(C=1)\nM(C=1) M(C=1) false false M\ntrue false false\n");

    [Fact]
    public Task OwnOverload_ComesBeforeAnOverride_WhichTakesTheCallsItDoesNotFit() => AssertRunsAsync("""
        struct Defaults {
            override func ToString(): String = "override"
            override func GetHashCode(): Int = 1
            func ToString(digits: Int = 2): String = "own"
            func GetHashCode(seed: Int = 7): Int = seed
        }
        struct Required {
            func ToString(digits: Int): String = "own"
            override func ToString(): String = "override"
            func Equals(o: Int): Bool = true
            func ByName(): String = "${ToString()} ${ToString(1)} ${Equals(1)} ${Equals("")}"
        }
        func Main() {
            let d = Defaults()
            Print("$d ${d.ToString()} ${d.GetHashCode()}")
            let r = Required()
            Print("${r.ToString()} ${r.ToString(1)} ${r.Equals(1)} ${r.Equals("")}")
            Print(r.ByName())
        }
        """, "override own 7\noverride own true false\noverride own true false\n");

    [Fact]
    public Task OwnOverload_ThatFits_ComesBeforeABetterMatchOfAny() => AssertRunsAsync("""
        struct S {
            func Equals(o: Any, a: Int = 1): String = "own"
            func ByName(o: Any): String = Equals(o)
        }
        func Main() {
            let o: Any = 1
            Print("${S().Equals(o)} ${S().ByName(o)} ${S().Equals(obj: o)} ${S().Equals(S())}")
        }
        """, "own own false true\n");

    [Fact]
    public void DotNet_CallsTheMethods() => WithLoadedProgram("""
        struct Point(let X: Int) {
            func Plus(other: Point, times: Int = 1): Point = Point(X + other.X * times)
        }
        func Main() { }
        """, static program =>
    {
        var type = program.Assembly.GetType("Point", throwOnError: true)!;
        var plus = type.GetMethod("Plus")!;
        Assert.False(plus.IsStatic);
        Assert.Equal(["other", "times"], plus.GetParameters().Select(static parameter => parameter.Name));
        Assert.Equal([false, true], plus.GetParameters().Select(static parameter => parameter.IsOptional));

        var sum = plus.Invoke(Activator.CreateInstance(type, 1), [Activator.CreateInstance(type, 2), 10]);
        Assert.Equal(21, type.GetProperty("X")!.GetValue(sum));
    });
}
