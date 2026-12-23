using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// How the objects of a class are created (rules 4.6.1 to 4.6.4): primary constructors, initializer
/// blocks and <c>init(...)</c> constructors, and the order in which they run.
/// </summary>
public sealed class ClassInitializationTests
{
    [Fact]
    public Task InitializersAndBlocks_RunTogetherInSourceOrder_OncePerObject() => AssertRunsAsync("""
        class A(let Start: Int = Trace(0)) {
            let First: Int = Trace(Start + 1)
            init { Trace(First + 1) }
            func Unused() { Trace(99) }
            let Second = Trace(Start + 3)
            init {
                Trace(Second + 1)
            }
        }
        func Trace(n: Int): Int { Print(n); return n }
        func Main() {
            A()
            A(10)
        }
        """, "0\n1\n2\n3\n4\n11\n12\n13\n14\n");

    [Fact]
    public Task PlainParameter_HidesTheProperty_AndTheNameOfALetOrVarParameterMeansTheProperty() => AssertRunsAsync("""
        class P(name: String) {
            let name: String
            init { self.name = name + "!" }
        }
        class A(var X: Int) { init { X += 1; self.X *= 2; X++ } }
        func Main() {
            Print(P("Ada").name)
            Print(A(1).X)
        }
        """, "Ada!\n5\n");

    [Fact]
    public Task PrimaryConstructor_TakesNamedArgumentsAndDefaults() => AssertRunsAsync("""
        class Person(let Name: String, let Age: Int = Trace("Age", 1), let Next: Int = Trace("Next", Age + 1)) {
            let Text: String
            init { Text = "$Name $Age $Next" }
        }
        func Trace(name: String, n: Int): Int { Print(name); return n }
        func Text(s: String): String { Print("text"); return s }
        func Main() {
            Print(Person(Age: Trace("given", 3), Name: Text("x")).Text)
            Print(Person("y").Text)
            Print(Person(Next: 7, Name: "z").Text)
        }
        """, "given\ntext\nNext\nx 3 4\nAge\nNext\ny 1 2\nAge\nz 1 7\n");

    [Fact]
    public Task ClassWithMoreThan32DefaultedParameters_IsCreated()
    {
        var parameters = string.Join(", ", Enumerable.Range(1, 33).Select(static i => $"let P{i}: Int = {i}"));
        var plain = string.Join(", ", Enumerable.Range(1, 33).Select(static i => $"p{i}: Int = {i}"));
        return AssertRunsAsync($$"""
            class A({{parameters}})
            class B {
                let Sum: Int
                init({{plain}}) { Sum = p1 + p32 * 100 + p33 }
            }
            func Main() {
                let a = A(P2: 0, P33: 5)
                Print("${a.P1} ${a.P2} ${a.P32} ${a.P33}")
                Print("${B().Sum} ${B(p33: 0).Sum}")
            }
            """, "1 0 32 5\n3234 3201\n");
    }

    [Fact]
    public Task Constructors_AreOverloads_WithDefaultsAndNamedArguments() => AssertRunsAsync("""
        class Money {
            let Cents: Long
            let Kind: String

            init() { Cents = 0; Kind = "none" }
            init(cents: Long) { Cents = cents; Kind = "cents" }
            init(text: String, scale: Int = 100, extra: Int = scale / 10) {
                Cents = Int.Parse(text) * scale + extra
                self.Kind = "text"
            }
            init(euros: Int, cents: Int) { Cents = euros * 100 + cents; Kind = "both" }
        }
        func Money(flag: Bool): Money = Money(flag ? 1 : 2, 0)
        func Show(m: Money) { Print("${m.Kind} ${m.Cents}") }
        func Main() {
            Show(Money())
            Show(Money(5))
            Show(Money("3"))
            Show(Money(extra: 1, text: "3"))
            Show(Money("3", 10))
            Show(Money(cents: 7, euros: 2))
            Show(Money(true))
        }
        """, "none 0\ncents 5\ntext 310\ntext 301\ntext 31\nboth 207\nboth 100\n");

    [Fact]
    public Task Initializers_RunBeforeTheBodyOfEveryConstructor() => AssertRunsAsync("""
        class A {
            let N: Int = Trace("initializer", 1)
            var Log: String
            init {
                var step = "block"
                for i in 1...2 { step += i }
                Log = step
            }
            init() { Log += ", empty" }
            init(name: String) {
                Trace("body", N)
                if name == "" { return }
                Log += ", " + name
            }
        }
        func Trace(name: String, n: Int): Int { Print(name); return n }
        func Main() {
            Print(A().Log)
            Print(A("x").Log)
            Print(A("").Log)
        }
        """, "initializer\nblock12, empty\ninitializer\nbody\nblock12, x\ninitializer\nbody\nblock12\n");

    [Fact]
    public Task ClassWithoutAnyConstructor_IsCreatedWithoutArguments() => AssertRunsAsync("""
        class A {
            let X: Int
            init { X = 1 }
            init { Print("second $X") }
        }
        class B { init { } }
        func Main() {
            A()
            Print(A().X)
            B()
        }
        """, "second 1\nsecond 1\n1\n");

    [Fact]
    public Task EveryPathThatAssigns_Counts() => AssertRunsAsync("""
        class A(n: Int) {
            let Sign: String
            let Size: String
            var Steps: Int
            let Half: Int
            init {
                if n < 0 { Sign = "minus" } else if n > 0 { Sign = "plus" } else { Sign = "zero" }
                when n {
                    0, 1 -> Size = "small"
                    in 2...9 -> { Size = "medium" }
                    else -> Size = "large"
                }
                var i = n
                do { Steps = i; i /= 2 } while i > 3
                while true {
                    if i > 1 { i--; continue }
                    Half = i
                    break
                }
            }
        }
        func Show(a: A) { Print("${a.Sign} ${a.Size} ${a.Steps} ${a.Half}") }
        func Main() { Show(A(0)); Show(A(5)); Show(A(40)) }
        """, "zero small 0 0\nplus medium 5 1\nplus large 5 1\n");

    [Fact]
    public Task Object_CanBeUsedOnceEveryPropertyIsAssigned() => AssertRunsAsync("""
        class Registry {
            var Count: Int = 0
            func Add(p: Page) { Count++; Print("added " + p.Slug) }
        }
        class Page(let Title: String, registry: Registry) {
            let Slug: String
            var Length: Int
                get() = Slug.Length
            init {
                Slug = Title.ToLower()
                Show()
                self.Show(Length, by: 2)
                registry.Add(self)
                let same = self
                Print(same === self)
            }
            func Show(n: Int = 0, by: Int = 1) { Print("$Title ($Slug) ${n * by}") }
        }
        func Main() {
            let r = Registry()
            Page("ABC", r)
            Print(r.Count)
        }
        """, "ABC (abc) 0\nABC (abc) 6\nadded abc\ntrue\n1\n");

    [Fact]
    public Task Assignment_RunsTheSetter_ButAnInitializerDoesNot() => AssertRunsAsync("""
        class A {
            var Level: Int = 1
                set(value) { Print("set $value"); field = value * 10 }
            let Name: String
            var Shown: Int
                get() = field + 1
            init {
                Name = "a"
                Shown = 4
                Level = 2
                Level += 3
                Print("$Level $Shown")
            }
            init(n: Int) { Level = n }
        }
        func Main() { Print(A(7).Level) }
        """, "set 2\nset 23\n230 5\nset 7\n70\n");

    [Fact]
    public Task StructInAProperty_ChangesDuringConstruction() => AssertRunsAsync("""
        struct Item(var Count: Int) { mutating func Add(n: Int) { Count += n } }
        class Box(var First: Item) {
            var Second: Item
            let Name: String
            init {
                First.Count = 5
                Second = First
                Second.Count += 1
                Second.Add(First.Count)
                Name = "box"
            }
        }
        func Main() {
            let b = Box(Item(1))
            Print("${b.First.Count} ${b.Second.Count}")
        }
        """, "5 11\n");

    [Fact]
    public Task NestedClasses_AreCreatedByTheirNamesInBlocksAndConstructors() => AssertRunsAsync("""
        class Tree {
            let Root: Node
            var Count: Int = 0
            init { Root = Node("root"); Count = Root.Size }
            init(extra: Node, kind: Node.Kind = Node.Kind(7), by: Int = Node("abc").Size) {
                extra.Show(kind)
                let copy: Node.Kind = kind
                Count += copy.N + by
            }
            init() { }
            class Node {
                let Name: String
                let Size: Int
                let Of: Kind
                init { Of = Kind(1) }
                init(name: String) { Name = name; Size = name.Length }
                init(size: Int) { Name = "sized"; Size = size }
                func Show(k: Kind) { Print("$Name $Size ${k.N} ${Of.N}") }
                struct Kind(let N: Int)
            }
        }
        func Main() {
            Print(Tree().Count)
            Print(Tree(Tree.Node(5)).Count)
        }
        """, "4\nsized 5 7 1\n14\n");

    /// <summary>
    /// The arguments before one that branches are stored, but <c>self</c> need not be.
    /// </summary>
    [Fact]
    public Task ValueThatBranches_IsUsedInConstruction() => AssertRunsAsync("""
        class A(let N: Int) {
            let R: Int = if N > 1 { let half = N / 2; half } else { 0 }
            var S: Int
            init {
                S = N > 1 ? R : 3
                S += if N > 2 { 5 } else { N }
                Show(b: G(S), a: N + (if N > 0 { G(1) } else { 2 }))
            }
            init { self.Show(if S > 4 { 1 } else { 2 }) }
            func Show(a: Int, b: Int = N) { Print("$a $b") }
            func G(n: Int): Int { Print("G$n"); return n }
        }
        class B {
            var X: Int = 3
            let Sign: String
            init(n: Int = 2, m: Int = if n > 1 { n * 2 } else { 1 }) {
                Sign = if m > 9 { "big" } else { "small" }
                Print("${X++} ${++X} $m $Sign")
            }
        }
        func Main() { A(1); A(4); B(); B(1) }
        """, "G4\nG1\n2 4\n2 1\nG7\nG1\n5 7\n1 4\n3 5 4 small\n3 5 1 small\n");

    [Theory]
    [InlineData("init { Print(\"block\"); N = Int.Parse(text) }", "block\n")]
    [InlineData("init { N = 1; Print(\"block\") }\nlet M: Int = Int.Parse(text)", "block\n")]
    public async Task ExceptionInAnInitializer_ReachesTheCaller_AndTheRestDoesNotRun(string members, string output)
    {
        var result = await RunAsync($$"""
            class A(text: String) {
                let N: Int
                {{members}}
                init { Print("later") }
            }
            func Main() { A("x"); Print("after") }
            """);

        Assert.IsType<FormatException>(result.Exception);
        Assert.Equal(output, result.Output);
    }

    [Fact]
    public async Task ExceptionInAConstructor_ReachesTheCaller_AndTheRestDoesNotRun()
    {
        var result = await RunAsync("""
            class A {
                let N: Int
                init { Print("block") }
                init(text: String) { Print("body"); N = Int.Parse(text); Print("later") }
            }
            func Main() { A("x"); Print("after") }
            """);

        Assert.IsType<FormatException>(result.Exception);
        Assert.Equal("block\nbody\n", result.Output);
    }

    /// <summary>
    /// The example of section 4.3. The initializers run only in the constructor that does not delegate.
    /// </summary>
    [Fact]
    public Task Delegation_RunsTheInitializersOnce_AndThenTheBody() => AssertRunsAsync("""
        class Person {
            let Name: String
            let Age: Int
            let Id: Int = Trace(7)

            init(name: String) {
                self.init(name: name, age: 0)
                Print("body of $Name")
            }

            init(name: String, age: Int) {
                self.Name = name
                self.Age = age
                Print("assigned")
            }
        }
        func Trace(n: Int): Int { Print("initializer $n"); return n }
        func Main() {
            let p = Person("Ann")
            Print("${p.Name} ${p.Age} ${p.Id}")
        }
        """, "initializer 7\nassigned\nbody of Ann\nAnn 0 7\n");

    [Fact]
    public Task Delegation_RunsThePrimaryConstructorOnce_ThroughOthers() => AssertRunsAsync("""
        class Money(let Cents: Long, unit: String = "cents") {
            let Text: String = "$Cents $unit"
            init { Print("created $Text") }
            init(euros: Long, cents: Long) { self.init(euros * 100 + cents); Print("from euros") }
            init(euros: Int) {
                self.init(euros, cents: 0)
                if euros == 0 { return }
                Print("${Same(self)} ${Next()}")
            }
            init() { self.init(unit: "units", Cents: 5) }
            func Next(): Long = Cents + 1
            func Same(m: Money): Bool = m === self
        }
        func Main() {
            Money(2, 50)
            Money(euros: 3)
            Money(euros: 0)
            Print(Money().Text)
        }
        """, "created 250 cents\nfrom euros\ncreated 300 cents\nfrom euros\ntrue 301\ncreated 0 cents\nfrom euros\ncreated 5 units\n5 units\n");

    /// <summary>
    /// The arguments run in source order, then the omitted defaults, then the other constructor.
    /// </summary>
    [Fact]
    public Task ArgumentsOfADelegation_FollowTheRulesOfACall() => AssertRunsAsync("""
        class A {
            var Text: String
            init { Print("initializer") }
            init(a: Int, b: Int = Trace("b", a + 1), c: Int = Trace("c", b + 1)) { Text = "$a $b $c" }
            init(s: String) { self.init(c: Trace("given c", 9), a: Trace("given a", s.Length)); Text += "!" }
            init(x: Bool) { self.init(1) }
            init(x: Char) { self.init(1, 2, 3) }
        }
        func Trace(name: String, n: Int): Int { Print(name); return n }
        func Main() {
            Print(A("four").Text)
            Print(A(true).Text)
            Print(A('c').Text)
        }
        """, "given c\ngiven a\nb\ninitializer\n4 5 9!\nb\nc\ninitializer\n1 2 3\ninitializer\n1 2 3\n");

    [Fact]
    public Task ArgumentsOfAConstructor_MayBranch_AlsoInADelegation() => AssertRunsAsync("""
        class Person(let Name: String, let Age: Int, let Rank: Int = Age > 9 ? 2 : 1) {
            init(age: Int) { self.init(age > 17 ? "adult" : "child", age) }
            init(name: String) {
                self.init(Rank: if name == "" { 0 } else { let n = name.Length; n * 2 }, Name: name, Age: when name.Length { 1 -> 1; in 2...5 -> 5; else -> 9 })
            }
            init(limit: Long) {
                self.init("loop", if limit > 0 {
                    var sum = 0
                    var i = 0
                    while true {
                        i++
                        if i == 2 { continue }
                        if i > limit { break }
                        sum += i
                    }
                    for k in 1...2 { sum += k }
                    sum
                } else { 0 })
            }
            func Show() { Print("$Name $Age $Rank") }
        }
        func Make(c: Bool) {
            Person("a", if c { 1 } else { return }).Show()
            for i in 1...3 { Person(when i { 1 -> continue; 2 -> "two"; else -> break }, i, i).Show() }
            Print("end")
        }
        func Main() {
            Person(18).Show()
            Person(2).Show()
            Person("").Show()
            Person("abc").Show()
            Person(4L).Show()
            Person(0L).Show()
            Make(true)
            Make(false)
        }
        """, "adult 18 2\nchild 2 1\n 9 0\nabc 5 6\nloop 11 2\nloop 0 1\na 1 1\ntwo 2 2\nend\n");

    private const string ConstructorsWithDefaults = """
        class P {
            let Sum: Int
            init(a: Int, b: Int = 1) { Sum = a + b }
            init(a: Int, b: Int, c: Int) { self.init(a + b, c * 100) }
        }
        class Q(let A: Int = 5) { init() { self.init(6) } }
        class R(let A: Int = 7) { init(s: String) { self.init() } }
        func Main() {
            Print("${P(1).Sum} ${P(1, 2).Sum} ${P(1, 2, 3).Sum}")
            Print("${Q().A} ${Q(1).A} ${R().A} ${R("").A}")
        }
        """;

    [Fact]
    public Task ConstructorsWithAndWithoutDefaults_DoNotClash() => AssertRunsAsync(ConstructorsWithDefaults, "2 3 303\n6 1 7 7\n");

    /// <summary>
    /// The defaults add no constructor, except the one without parameters beside a primary one that
    /// needs no arguments. It is not added to a class that declares its own (rule 10.5.3).
    /// </summary>
    [Fact]
    public void DotNet_SeesTheDeclaredConstructors() => WithLoadedProgram(ConstructorsWithDefaults, static program =>
    {
        Assert.Equal(["a, b", "a, b, c"], ParametersOf("P"));
        Assert.Equal(["", "A"], ParametersOf("Q"));
        Assert.Equal(["", "A", "s"], ParametersOf("R"));
        Assert.Equal(6, ValueOfNew("Q"));
        Assert.Equal(7, ValueOfNew("R"));

        Type TypeOf(string name) => program.Assembly.GetType(name, throwOnError: true)!;

        IEnumerable<string> ParametersOf(string name) => TypeOf(name).GetConstructors()
            .Select(static constructor => string.Join(", ", constructor.GetParameters().Select(static parameter => parameter.Name)))
            .Order(StringComparer.Ordinal);

        object? ValueOfNew(string name) => TypeOf(name).GetProperty("A")!.GetValue(Activator.CreateInstance(TypeOf(name)));
    });

    /// <summary>
    /// An <c>init</c> cannot have the parameter types of the primary constructor, and only the first
    /// statement of an <c>init</c> can delegate (section 4.3).
    /// </summary>
    [Fact]
    public void ConstructorLikeThePrimaryOne_AndDelegationInABranchOrAMethod_AreErrors() => AssertDiagnostics("""
        class C(let A: Int) {
            init(b: Int) { self.init(b) }
            init(s: String) { if s == "" { self.init(1) } }
            func F() { self.init(1) }
        }
        func Main() { }
        """,
        "SILK2054 2:5: Function 'C(Int)' is already declared; overloads must differ in parameter types",
        "SILK2150 3:41: 'self.init(...)' must be the first statement of an 'init(...)' constructor",
        "SILK2150 4:21: 'self.init(...)' must be the first statement of an 'init(...)' constructor");

    [Fact]
    public void CustomSetter_CannotRunBeforeEveryPropertyIsAssigned() => AssertDiagnostics("""
        class A {
            var Level: Int = 1
                set(value) { field = value }
            let Name: String
            init {
                Level = 2
                Name = "a"
            }
        }
        func Main() { }
        """, "SILK2144 6:9: 'Level' cannot be used until property 'Name' is assigned");

    [Fact]
    public void LetProperty_AssignedInALoopOrAfterItsInitializer_IsAnError() => AssertDiagnostics("""
        class A {
            let X: Int
            let Y: Int = 1
            init {
                do { X = 1 } while Y > 1
                Y = 2
            }
        }
        func Main() { }
        """,
        "SILK2031 5:14: Cannot assign to 'X' because it is declared with 'let' and may already have been assigned",
        "SILK2031 6:9: Cannot assign to 'Y' because it is declared with 'let' and may already have been assigned");

    [Theory]
    [InlineData("class C {\n    init\n}", "SILK1001 3:1: Expected '(', got '}'")]
    [InlineData("class C { init(x Int) { } }", "SILK1012 1:18: Expected ':' after parameter name")]
    public void MalformedConstructor_IsAnError(string declaration, string error)
        => AssertDiagnostics($"{declaration}\nfunc Main() {{ }}", error);
}
