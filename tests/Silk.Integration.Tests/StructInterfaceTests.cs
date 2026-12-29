using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Structs that implement interfaces: which copy a member runs on, and what of its changes is kept (rules 4.4.1.1, 4.4.1.2
/// and 6.4.1).
/// </summary>
public sealed class StructInterfaceTests
{
    private const string Steps =
        """
        interface Steps {
            func Step()
            func Twice() { Step(); Step() }
        }
        struct Counter(var N: Int) : Steps {
            override mutating func Step() { N += 1 }
        }

        """;

    /// <summary>
    /// A <c>mutating</c> method changes the struct that it is called on, or through the interface the object that the struct
    /// was copied into.
    /// </summary>
    [Fact]
    public Task MutatingImplementation_ChangesTheStructOrTheObject()
        => AssertRunsAsync(
            Steps +
            """
            func Main() {
                var c = Counter(0)
                c.Step()
                let s: Steps = c
                c.N = 10
                s.Step()
                s.Twice()
                Print("$c $s")
                let t = s
                t.Step()
                var copy = s as Counter
                copy.Step()
                Print("$c $s $copy")
                (c as Steps).Twice()
                Print("$c")
            }
            """,
            """
            Counter(N=10) Counter(N=4)
            Counter(N=10) Counter(N=5) Counter(N=6)
            Counter(N=10)

            """);

    /// <summary>
    /// A struct implements the members of several interfaces with a method, a computed property and a constructor property.
    /// </summary>
    [Fact]
    public Task SeveralInterfaces_AreImplementedByOneStruct()
        => AssertRunsAsync(
            """
            interface Named { let Name: String }
            interface Shape { func Area(): Int; let Side: Int }
            struct P(override let Name: String, let W: Int) : Named, Shape {
                override func Area(): Int = W * W
                override var Side: Int
                    get() = W
            }
            func Show(shape: Shape): String = "${shape.Side} ${shape.Area()}"
            func Pick(first: Bool, p: P): Shape = first ? p : P("other", 7)
            func Kind(value: Any): String = when value { is Shape -> "shape"; else -> "other" }
            func Main() {
                let p = P("p", 2)
                let named: Named = p
                Print("${named.Name} ${Show(p)} ${Show(named as Shape)} ${Show(Pick(false, p))}")
                Print("${named is P} ${Kind(p)} ${Kind(1)} ${(p as Shape) == p}")
                Print("${(p as Shape) === (p as Shape)} ${named === named}")
            }
            """,
            """
            p 2 4 2 4 7 49
            true shape other true
            false true

            """);

    /// <summary>
    /// A stored property, and one with accessors, implement an interface <c>var</c>. An assignment through the interface
    /// changes the object, also when a <c>let</c> holds it.
    /// </summary>
    [Fact]
    public Task PropertyWithASetter_ImplementsAVar()
        => AssertRunsAsync(
            """
            interface Movable { var Pos: Int }
            struct Stored(override var Pos: Int) : Movable
            struct Computed(var X: Int) : Movable {
                override var Pos: Int
                    get() = X * 2
                    mutating set(value) { X = value / 2 }
            }
            func Shift(m: Movable) { m.Pos = 10; m.Pos += 4 }
            func Main() {
                var stored = Stored(1)
                var computed = Computed(1)
                let first: Movable = stored
                let second: Movable = computed
                Shift(first)
                Shift(second)
                stored.Pos += 1
                computed.Pos += 2
                Print("$first $second $stored $computed")
            }
            """,
            """
            Stored(Pos=14) Computed(X=7) Stored(Pos=2) Computed(X=2)

            """);

    /// <summary>
    /// A call on the struct that leaves an argument out uses the default value of the interface and changes the struct
    /// itself (rule 4.9.3).
    /// </summary>
    [Fact]
    public Task DefaultValueOfTheInterface_IsUsedByACallThatChangesTheStruct()
        => AssertRunsAsync(
            """
            interface Steps { func Step(by: Int = 1); func Grow(by: Int = Size, twice: Int = by * 2): Int; let Size: Int }
            struct Counter(var N: Int) : Steps {
                override mutating func Step(by: Int) { N += by }
                override mutating func Grow(by: Int, twice: Int): Int { N += by + twice; return N }
                override var Size: Int
                    get() = N
                mutating func Both() { Step(); self.Step(2) }
            }
            class Holder(var Held: Counter)
            func Made(): Counter { Print("made"); return Counter(3) }
            func Main() {
                var c = Counter(0)
                c.Step()
                c.Both()
                Print("$c")
                Print("${c.Grow()} $c ${c.Grow(twice: 0)} ${c.Grow(1)} $c")
                let holder = Holder(c)
                holder.Held.Step()
                Print("${holder.Held} ${holder.Held.Grow(if holder.Held.N > 0 { 1 } else { 2 })}")
                let s: Steps = c
                s.Step()
                Print("$s $c")
            }
            """,
            """
            Counter(N=4)
            16 Counter(N=16) 32 35 Counter(N=35)
            Counter(N=36) 39
            Counter(N=36) Counter(N=35)

            """);

    private const string Numbered =
        """
        interface Numbered {
            func Next(): Int
            func Show(n: Int = Next(), by: Int = 1)
            func Reset() { }
            func Restart() { Reset() }
        }
        interface Rewinding : Numbered {
            func Rewind()
            override func Reset() { Rewind() }
        }
        struct Ticket(var N: Int) : Numbered {
            override mutating func Next(): Int { N += 1; return N }
            override func Show(n: Int, by: Int) { Print("$n $by $N") }
        }
        struct Tape(var N: Int) : Rewinding {
            override func Next(): Int = N + 1
            override func Show(n: Int, by: Int) { Print("$n $by $N") }
            override mutating func Rewind() { N = 0 }
        }

        """;

    /// <summary>
    /// A default value that calls a <c>mutating</c> implementation, and a default that reaches one through an override in
    /// another interface, cannot be used on the struct, because they would change a copy of it (rule 4.4.1.2).
    /// </summary>
    [Theory]
    [InlineData("var t = Ticket(0); t.Show(by: 2)", "SILK2290 21:22: The default value of 'n' may change a copy of 'Ticket', because 'Ticket.Next' is 'mutating'; pass an argument for it")]
    [InlineData("var t = Tape(5); t.Restart()", "SILK2285 21:20: Calling the default 'Numbered.Restart' would change a copy of 'Tape', because its 'Rewind' is 'mutating'; convert it to 'Numbered' first and use that value, as in 'let n: Numbered = t'")]
    public void ChangeOfACopy_IsAnError(string statements, string error)
        => AssertDiagnostics($"{Numbered}func Main() {{\n{statements} }}", error);

    /// <summary>
    /// What <see cref="ChangeOfACopy_IsAnError"/> forbids works with an argument, and through the interface. A default value
    /// that changes nothing works on the struct too.
    /// </summary>
    [Fact]
    public Task ChangeOfACopy_IsAvoidedWithAnArgumentOrTheInterface()
        => AssertRunsAsync(
            Numbered +
            """
            func Main() {
                var ticket = Ticket(0)
                ticket.Show(ticket.Next())
                let numbered: Numbered = ticket
                numbered.Show()
                numbered.Show()
                Print(ticket)
                var tape = Tape(5)
                tape.Show()
                let other: Numbered = tape
                other.Restart()
                Print("$tape $other")
            }
            """,
            """
            1 1 1
            2 1 2
            3 1 3
            Ticket(N=1)
            6 1 5
            Tape(N=5) Tape(N=0)

            """);

    private const string Casting =
        """
        interface Stepping { func Step(): Int; var Pace: Int }
        interface Sized { let Size: Int }
        interface Shown { func Show(n: Int = DEFAULT) }
        struct Walker(override var Pace: Int) : Stepping, Sized, Shown {
            override mutating func Step(): Int { Pace += 1; return Pace }
            override var Size: Int
                get() = Pace * 2
            override func Show(n: Int) { Print("$n $Pace") }
        }
        func Go(stepping: Stepping): Int = stepping.Step()
        func Measure(sized: Sized): Int = sized.Size
        func Zero(): Int = 0
        func Main() {
            var walker = Walker(1)
            walker.Show()
        }
        """;

    /// <summary>
    /// A default value that uses <c>self</c> as a value is an error on a struct with a <c>mutating</c> implementation, also for
    /// another interface (rule 4.4.1.2).
    /// </summary>
    [Theory]
    [InlineData("Go(self as Stepping)")]
    [InlineData("((if (Zero() == 0) { self } else { self }) as Stepping).Step()")]
    [InlineData("if (true) { var stepping: Any = 1; stepping = self; (stepping as Stepping).Step() } else { 1 }")]
    [InlineData("if (true) { (self as Stepping).Pace += 4; 1 } else { 1 }")]
    [InlineData("Measure(self as Sized)")]
    public void DefaultValueThatUsesSelfAsAValue_IsAnErrorOnAStructThatMayChange(string value)
        => AssertDiagnostics(
            Casting.Replace("DEFAULT", value, StringComparison.Ordinal),
            "SILK2290 15:12: The default value of 'n' may change a copy of 'Walker', because 'Walker.Pace' is 'mutating'; pass an argument for it");

    /// <summary>
    /// A struct without a <c>mutating</c> implementation can use every default value.
    /// </summary>
    [Fact]
    public Task DefaultValueThatUsesSelfAsAValue_RunsOnAStructThatNeverChanges()
        => AssertRunsAsync(
            """
            interface Sized { let Size: Int }
            interface Shown { func Show(n: Int = Measure(self as Sized), text: String = "${self}") }
            struct Box(override let Size: Int, var Label: String) : Sized, Shown {
                override func Show(n: Int, text: String) { Print("$n $text") }
                mutating func Rename() { Label = "b" }
            }
            func Measure(sized: Sized): Int = sized.Size
            func Main() {
                var box = Box(3, "a")
                box.Show()
                box.Rename()
                box.Show()
            }
            """,
            "3 Box(Size=3, Label=a)\n3 Box(Size=3, Label=b)\n");

    /// <summary>
    /// A struct without a <c>mutating</c> implementation can use the defaults of the interface, on a copy (rule 4.4.1.2).
    /// </summary>
    [Fact]
    public Task Default_IsCalledOnAStructWithoutMutatingImplementation()
        => AssertRunsAsync(
            """
            interface Named {
                let Name: String
                private func Mark(n: Int = 3): String = "$Name$n"
                func Show(prefix: String = Name, n: Int = Name.Length): String = prefix + Mark() + self.Mark(n)
                var Length: Int
                    get() = Name.Length
            }
            struct P(override let Name: String, let Other: Int) : Named {
                func Own(): String = Show() + " " + self.Show("x") + " $Length"
            }
            class Holder(var Held: P)
            func Made(name: String): P { Print("made"); return P(name, 1) }
            func Main() {
                let p = P("pp", 0)
                Print(p.Show())
                Print(p.Show(n: 9))
                Print(p.Own())
                Print("${Made("made").Show("-")} ${Made("m").Length}")
                let holder = Holder(p)
                Print(holder.Held.Show(if p.Other == 0 { "zero" } else { "one" }))
                Print((p as Named).Show())
            }
            """,
            """
            pppp3pp2
            pppp3pp9
            pppp3pp2 xpp3pp2 2
            made
            made
            -made3made4 1
            zeropp3pp2
            pppp3pp2

            """);

    /// <summary>
    /// A default that casts <c>self</c> to another interface can reach a <c>mutating</c> member that the compiler does not
    /// follow. It runs on a copy too, so its change is lost without an error.
    /// </summary>
    [Fact]
    public Task DefaultThatCastsSelfToAnotherInterface_LosesTheChange()
        => AssertRunsAsync(
            """
            interface Steps { func Step() }
            interface Walk { func Go() { (self as Steps).Step() } }
            struct Counter(var N: Int) : Walk, Steps {
                override mutating func Step() { N += 1; Print("step $N") }
            }
            func Main() {
                var c = Counter(0)
                c.Go()
                Print(c.N)
            }
            """,
            "step 1\n0\n");

    private const string Calculators =
        """
        class Log(var Last: Int)
        interface Calc {
            func Base(): Int
            func Add(a: Int, b: Int = 2): Int = a * 10 + b + Base()
            let Notes: Log
            var Saved: Int
                get() = Base() + Notes.Last
                set(value) { Notes.Last = value }
        }
        struct Calculator(var N: Int, override let Notes: Log) : Calc {
            override func Base(): Int = N
            mutating func Bump(): Int { N += 100; return 1 }
            mutating func OnSelf(): String
                = "${Add(Bump())} ${self.Add(Bump(), if N > 5 { 1 } else { 2 })} ${Add(b: Bump(), a: Bump())} ${Add(7, N)}"
            mutating func OnSuper(): String
                = "${super.Add(Bump())} ${super<Calc>.Add(Bump(), if N > 5 { 1 } else { 2 })} ${super.Add(b: Bump(), a: Bump())} ${super.Add(7, N)}"
            mutating func Save(): String {
                Saved = Bump()
                Saved += Bump()
                self.Saved += 1
                super.Saved = super.Saved + Bump()
                super.Saved += 2
                return "$Saved ${super.Saved} ${super<Calc>.Saved}"
            }
        }

        """;

    private const string CalculatorCalls =
        """
        func Main() {
            var c = Calculator(1, Log(0))
            Print("${c.Add(c.Bump())} ${c.Add(c.Bump(), if c.N > 5 { 1 } else { 2 })} ${c.Add(b: c.Bump(), a: c.Bump())}")
            c = Calculator(1, Log(0))
            Print(c.OnSelf())
            c = Calculator(1, Log(0))
            Print(c.OnSuper())
            c = Calculator(1, Log(0))
            Print(c.Save())
        }
        """;

    /// <summary>
    /// The copy that a default runs on is made after the arguments have run (rule 4.4.2.1), whether .NET optimizes the code
    /// or not: the JIT of .NET 10 orders the two differently (runtime semantics 10.3).
    /// </summary>
    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    public async Task ArgumentOfADefault_RunsBeforeTheStructIsCopied(string tieredCompilation)
    {
        var result = await ProcessRunner.RunAsync(
            Calculators + CalculatorCalls, new Dictionary<string, string> { ["DOTNET_TieredCompilation"] = tieredCompilation });

        Assert.Equal(
            (0, "113 212 412\n113 212 412 872\n113 212 412 872\n1111 1111 1111\n", ""), (result.ExitCode, result.Output, result.Error));
    }

    /// <summary>
    /// A setter with a body is one of the interface. Called on a struct, it can change the objects that the struct refers to.
    /// </summary>
    [Fact]
    public Task DefaultSetter_CanBeCalledOnAStruct()
        => AssertRunsAsync(
            Calculators +
            """
            func Main() {
                let fixed = Calculator(1, Log(0))
                fixed.Saved = 5
                fixed.Saved += 1
                Print("${fixed.Saved} ${fixed.Notes.Last}")
                var c = Calculator(1, Log(0))
                c.Saved = c.Bump()
                Print(c.Saved)
                c.Saved += c.Bump()
                Print(c.Saved)
                let calc: Calc = c
                calc.Saved = 0
                Print("${calc.Saved} ${c.Saved}")
            }
            """,
            """
            8 7
            102
            304
            201 201

            """);

    /// <summary>
    /// <c>super</c> runs a default of the interfaces that a struct or an interface has, and an override in the most specific
    /// one (rule 5.5.9).
    /// </summary>
    [Fact]
    public Task Super_RunsADefault_InAStructAndInAnInterface()
        => AssertRunsAsync(
            """
            interface A {
                func F(n: Int = 1): String = "A$n"
                var P: String
                    get() = "p"
            }
            interface B : A {
                override func F(n: Int): String = "B" + super.F(n) + super<A>.F()
                override var P: String
                    get() = super.P + "b"
                func Both(): String = super.F() + F()
            }
            interface C : A { override func F(n: Int): String = "C" + super.F(n + 1) }
            struct D(let X: Int) : B, C {
                override func F(n: Int): String = "D" + super<B>.F(n) + super<C>.F()
                override var P: String
                    get() = super.P + X
            }
            struct E : B { func All(): String = super.F(5) + super.P + super.Both() + super<B>.F() }
            func Main() {
                Print("${D(1).F()} ${(D(1) as A).F(3)} ${D(4).P} ${(D(5) as A).P} ${D(1).Both()}")
                Print("${E().All()} ${E().F()} ${(E() as A).F(2)} ${E().P}")
            }
            """,
            """
            DBA1A1CA2 DBA3A1CA2 pb4 pb5 A1DBA1A1CA2
            BA5A1pbA1BA1A1BA1A1 BA1A1 BA2A1 pb

            """);

    /// <summary>
    /// A struct in an overridden or interface property is changed with one call of the getter and one of the setter (rule
    /// 4.4.2.1).
    /// </summary>
    [Fact]
    public Task StructInAnInterfaceProperty_IsReadAndStoredOnce()
        => AssertRunsAsync(
            """
            struct Item(var Count: Int)
            interface Has { var Item: Item }
            struct InStruct(var K: Int) : Has {
                override var Item: Item = Item(1)
                    get() { Print("get"); return field }
                    mutating set(value) { Print("set"); field = value }
            }
            open class Base { open var Item: Item = Item(0) }
            class InClass : Base(), Has {
                override var Item: Item = Item(2)
                    get() { Print("class get"); return field }
                    set(value) { Print("class set"); field = value }
            }
            func Change(a: Has) { a.Item.Count = 5; a.Item.Count += 1 }
            func Main() {
                let has: Has = InStruct(0)
                Change(has)
                Print(has.Item.Count)
                let base: Base = InClass()
                base.Item.Count = 7
                Print(base.Item.Count)
                Change(InClass())
            }
            """,
            """
            get
            set
            get
            set
            get
            6
            class get
            class set
            class get
            7
            class get
            class set
            class get
            class set

            """);

    /// <summary>
    /// A member with a more specific type implements that of the interface, and still changes the object (runtime semantics
    /// 10.13).
    /// </summary>
    [Fact]
    public Task MoreSpecificType_ImplementsAnInterfaceMember()
        => AssertRunsAsync(
            """
            interface Source {
                func Next(): Any
                let Last: Any
                func Twice(): Any { Next(); return Next() }
            }
            struct Words(override let Last: String, var N: Int) : Source {
                override mutating func Next(): String { N += 1; return Last + N }
            }
            func Main() {
                var words = Words("w", 0)
                let source: Source = words
                Print("${source.Next()} ${source.Twice()} ${source.Last} ${(source as Words).N}")
                Print("${words.Next().Length} ${words.N}")
            }
            """,
            """
            w1 w3 w 3
            2 1

            """);

    /// <summary>
    /// A method that the compiler generates for the struct is one of its members, so it implements that of an interface
    /// (rule 4.10).
    /// </summary>
    [Fact]
    public Task GeneratedMethod_ImplementsAnInterfaceMember()
        => AssertRunsAsync(
            """
            interface Comparable { func Equals(other: E): Bool; func Same(other: E): Bool = Equals(other); func Copy(X: Int): E }
            struct E(let X: Int) : Comparable
            func Main() {
                let c: Comparable = E(1)
                Print("${c.Equals(E(1))} ${c.Same(E(2))} ${E(3).Same(E(3))} ${c.Copy(4)}")
            }
            """,
            "true false true E(X=4)\n");

    /// <summary>
    /// A generated method uses the default values of the interface, on the struct and through the interface (rule 4.9.3).
    /// </summary>
    [Fact]
    public Task GeneratedMethod_UsesTheDefaultValuesOfTheInterface()
        => AssertRunsAsync(
            """
            interface I { func Equals(other: E = Other()): Bool; func Other(): E }
            struct E(let X: Int) : I {
                override func Other(): E = E(1)
                func Own(): Bool = Equals()
            }
            func Main() {
                let i: I = E(1)
                Print("${i.Equals()} ${E(1).Equals()} ${E(2).Equals()} ${E(1).Own()} ${E(2).Own()} ${E(2).Equals(E(2))}")
            }
            """,
            "true true false true false true\n");

    /// <summary>
    /// An <c>Equals</c> with other parameters than the generated ones is an overload (rule 4.9.4), so it implements an
    /// interface member as in a class. <c>==</c> still compares the properties.
    /// </summary>
    [Fact]
    public Task OverloadOfEquals_ImplementsAnInterfaceMember()
        => AssertRunsAsync(
            """
            interface Matcher {
                func Equals(): Bool
                func Equals(x: Int): Bool
                func Equals(a: Int, b: Int): String
                func Equals(x: Matcher): Bool = false
            }
            struct S(let N: Int) : Matcher {
                override func Equals(): Bool = N == 0
                override func Equals(x: Int) = x == N
                override func Equals(a: Int, b: Int): String = "$a $b"
                override func Equals(x: Matcher): Bool = x.Equals(N) || super.Equals(x)
                func ByName(): String = "${Equals(1)} ${Equals(self)} ${Equals("a")}"
            }
            func Main() {
                let s = S(1)
                let m: Matcher = s
                Print("${s.Equals()} ${s.Equals(1)} ${s.Equals(1, 2)} ${s.Equals(m)}")
                Print("${m.Equals()} ${m.Equals(2)} ${m.Equals(3, 4)} ${m.Equals(S(2) as Matcher)}")
                Print("${s == S(1)} ${s == S(2)} ${s.Equals(S(1))} ${s.ByName()}")
                let a: Any = s
                Print("${a == S(1)} ${a.Equals(1)}")
            }
            """,
            """
            false true 1 2 true
            false false 3 4 false
            true false true true true false
            true false

            """);

    /// <summary>
    /// The same goes for a C# interface.
    /// </summary>
    [Fact]
    public Task OverloadOfEquals_ImplementsAMemberOfADotNetInterface()
        => AssertRunsAsync(
            """
            struct S(let N: Int) : IMatcher { override func Equals(number: Int): Bool = number == N }
            struct T(let N: Int) : IMatcher {
                override func Equals(number: Int): Bool = number != N
                override func Equals(text: String): Bool = text == "T"
            }
            func Main() {
                Print("${Clients.Match(S(1))} ${S(1).Equals(1)} ${S(1) == S(1)} ${S(1) == S(2)}")
                Print("${Clients.Match(T(1))} ${T(1).Equals("T")} ${T(1) == T(1)} ${T(1) == T(2)}")
            }
            """,
            """
            True True true true false
            False False true true false

            """,
            TestReferences.WithLibrary);

    /// <summary>
    /// No type can declare a method like one of <c>Any</c> that is not virtual (rules 4.9.4 and 4.9.6), also when an interface
    /// has one like it. A struct implements that one explicitly, as a class does.
    /// </summary>
    [Theory]
    [InlineData("struct")]
    [InlineData("class")]
    public Task MethodThatAnyDoesNotLetOverride_ImplementsAnInterfaceMemberOnlyExplicitly(string kind)
    {
        AssertDiagnostics(TestReferences.WithLibrary, Program(""),
            "SILK2196 2:15: Cannot override 'Any.Equals' because it is not virtual in .NET",
            "SILK2196 3:15: Cannot override 'Any.ReferenceEquals' because it is not virtual in .NET",
            "SILK2196 4:15: Cannot override 'Any.MemberwiseClone' because it is not virtual in .NET");
        Assert.Equal(
            ["Equals", "ReferenceEquals", "MemberwiseClone"],
            CompileWithErrors(Program(""), TestReferences.WithLibrary).Diagnostics.Select(static diagnostic =>
            {
                var note = Assert.Single(diagnostic.Notes).Message;
                var name = note.Split("'")[1].Replace("IIdentity.", "", StringComparison.Ordinal);
                Assert.Equal($"to implement 'IIdentity.{name}', write 'override func IIdentity.{name}(...)'", note);
                return name;
            }));
        return AssertRunsAsync(Program("IIdentity."), "true false 7\n", TestReferences.WithLibrary);

        string Program(string qualifier) => $$"""
            {{kind}} S(let N: Int) : IIdentity {
            override func {{qualifier}}Equals(first: Any, second: Any): Bool = true
            override func {{qualifier}}ReferenceEquals(first: Any, second: Any): Bool = false
            override func {{qualifier}}MemberwiseClone(): Any = N
            }
            func Main() {
                let i: IIdentity = S(7)
                Print("${i.Equals(1, 2)} ${i.ReferenceEquals(i, i)} ${i.MemberwiseClone()}")
            }
            """;
    }

    /// <summary>
    /// The interface can be less visible than the struct that lists it, and its defaults still run.
    /// </summary>
    [Fact]
    public Task HiddenInterface_CanBeImplemented()
        => AssertRunsAsync(
            """
            class Outer {
                private interface Hidden { func Deep(k: Int = 9): Int = k; func Shown(n: Int = 2): Int }
                struct Nested(let X: Int) : Hidden {
                    override func Shown(n: Int): Int = n * X
                    func Use(): Int = Deep() + super.Deep(1)
                }
            }
            func Main() { Print("${Outer.Nested(3).Shown()} ${Outer.Nested(3).Use()}") }
            """,
            "6 10\n");
}
