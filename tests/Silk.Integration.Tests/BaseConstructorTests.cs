using Silk.Compiler;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Constructors that call the one of the base class with <c>super(...)</c> or leave the call out (rule 4.7.2), the
/// order in which the parts of an object are constructed (rule 4.7.3), and the overrides that run meanwhile (rule 4.7.4).
/// </summary>
public sealed class BaseConstructorTests
{
    /// <summary>
    /// The example under "Calling the Base Constructor" in chapter 4 of the specification.
    /// </summary>
    [Fact]
    public Task SpecExample() => AssertRunsAsync(
        """
        open class Animal(let Name: String) {
            open func Speak(): String = "..."
        }
        class Cat : Animal {
            let Lives: Int

            init(name: String, lives: Int) : super(name) {
                Lives = lives
            }
        }
        func Main() {
            let cat = Cat("Tom", 9)
            Print("${cat.Name} ${cat.Lives} ${cat.Speak()}")
        }
        """,
        "Tom 9 ...\n");

    [Fact]
    public Task TwoConstructors_CallTheBaseClassAndEachOther() => AssertRunsAsync(
        """
        open class Animal(let Name: String, let Legs: Int = 4)
        class Dog : Animal {
            let Age: Int
            init(n: String) : super(n) { Age = 0; Print("Dog($n)") }
            init(n: String, age: Int) : super(Legs: 3, Name: n) { Age = age; Print("Dog($n, $age)") }
            init() : self("Rex") { Print("Dog()") }
            func Show() { Print("$Name $Legs $Age") }
        }
        func Main() { Dog("Ada").Show(); Dog("Bob", 2).Show(); Dog().Show() }
        """,
        "Dog(Ada)\nAda 4 0\nDog(Bob, 2)\nBob 3 2\nDog(Rex)\nDog()\nRex 4 0\n");

    /// <summary>
    /// The call that is left out is one of a constructor that needs no arguments, also one with only defaults or a
    /// <c>protected</c> one, and it runs before the initializers.
    /// </summary>
    [Fact]
    public Task OmittedCall_RunsAConstructorThatNeedsNoArguments() => AssertRunsAsync(
        """
        func Default(): Int { Print("default"); return 7 }
        open class Empty { init { Print("Empty") } }
        open class Defaults(let A: Int = Default(), let B: String = "b") { init { Print("Defaults $A $B") } }
        open class Guarded {
            init(n: Int) { Print("Guarded($n)") }
            protected init() { Print("Guarded()") }
        }
        class A : Empty { init(n: Int) { Print("A $n") } }
        class B : Defaults { let C: Int = A + 1; init { Print("B block") }; init(n: Int) { if n > 1 { return }; Print("B $n $C") } }
        class C : Guarded { init() { } }
        class D : Guarded { init() : super(3) { } }
        func Main() { A(1); B(1); B(2); C(); D() }
        """,
        "Empty\nA 1\ndefault\nDefaults 7 b\nB block\nB 1 8\ndefault\nDefaults 7 b\nB block\nGuarded()\nGuarded(3)\n");

    [Fact]
    public Task ArgumentsThatBranch_AreEvaluatedOnce() => AssertRunsAsync(
        """
        func T(n: Int): Int { Print("T$n"); return n }
        open class Base(let N: Int, let S: String)
        class C : Base {
            init(n: Int) : super(S: when T(n) { 1 -> "one"; else -> { let half = n / 2; "half $half" } }, N: if n > 1 { T(n + 1) } else { -n }) {
                Print("$N $S")
            }
        }
        func Main() { C(1); C(6) }
        """,
        "T1\n-1 one\nT6\nT7\n7 half 3\n");

    [Fact]
    public Task DotNetBaseClass_IsConstructed() => AssertRunsAsync(
        """
        class Failure : Exception {
            let Code: Int
            init(message: String, code: Int) : super("$message ($code)") { Code = code }
            init(code: Int) { Code = code }
        }
        class Car : Vehicle {
            init(speed: Int) : super(speed, true) { }
            init(name: String) : super(speed: 3, name: name) { Print("Car") }
            init() { }
        }
        func Main() {
            Print(Failure("lost", 4).Message)
            Print(Failure(5).Code)
            Print(Car(50).Describe())
            Print(Car("van").Describe())
            Print(Car().Describe())
        }
        """,
        """
        lost (4)
        5
        Vehicle: fast
        fast at 50 on 4
        Vehicle: van
        Car
        van at 3 on 4
        Vehicle: vehicle
        vehicle at 10 on 4

        """,
        WithLibrary);

    /// <summary>
    /// An omitted call of an obsolete constructor is reported at the constructor that makes it.
    /// </summary>
    [Fact]
    public void ObsoleteBaseConstructor_IsAWarning() => AssertDiagnostics(
        WithLibrary,
        "class A : Awkward { init() { } }\nclass B : Awkward { init() : super() { } }\nclass C : Awkward { init() : super(1) { } }\nfunc Main() { Missing() }",
        "SILK2076 1:21: 'Awkward' is obsolete: Pass a number.",
        "SILK2076 2:30: 'Awkward' is obsolete: Pass a number.",
        "SILK2002 4:15: The function 'Missing' does not exist");

    [Fact]
    public void VirtualIndexerOfADotNetBaseClass_IsAWarning() => AssertDiagnostics(
        WithLibrary,
        "open class A : Rows() { init { Print(self[1]); Print(self[1, 2]); self[2] += \"a\" } }\nclass B : Rows() { init { Print(self[1]) } }\nfunc Main() { Missing() }",
        "SILK2245 1:42: Using 'subscript' during construction runs a subclass's override before the subclass's own properties are assigned",
        "SILK2245 1:71: Using 'subscript' during construction runs a subclass's override before the subclass's own properties are assigned",
        "SILK2002 3:15: The function 'Missing' does not exist");

    /// <summary>
    /// The override runs before the other properties of its class are assigned, but after those of its primary
    /// constructor are. The first assignment of a property runs no override.
    /// </summary>
    [Fact]
    public async Task MemberThatCanBeOverridden_RunsTheOverrideDuringConstruction()
    {
        const string Source = """
            abstract class Shape {
                let First: Int = 1
                open var Level: Int
                abstract func Area(): Int
                open let Sides: Int = 0
                init { Level = 1; Print("block ${Area()} $Sides") }
                init(n: Int) { Level = n; Print("body ${self.Area()}") }
            }
            open class Square(let Side: Int) : Shape(5) {
                let Scale: Int = 10
                var Seen: Int = 3
                override let Sides: Int = 4
                override var Level: Int = 0
                    set(value) { Print("level $value with $Side $Scale $Seen"); field = value }
                final override func Area(): Int { Print("area with $Side $Scale $Seen"); return Side * Scale }
                init { Print("square ${Area()}") }
            }
            func Main() { Print(Square(2).Area()) }
            """;
        var text = SourceText.From(Source);
        var diagnostics = new Compilation(text, "program").Compile(new InMemoryAssemblyOutput());

        Assert.False(diagnostics.HasErrors);
        Assert.Equal(
            [("SILK2245", "Area", (6, 38)), ("SILK2245", "Sides", (6, 46)), ("SILK2245", "Level", (7, 20)), ("SILK2245", "Area", (7, 50))],
            diagnostics.Select(diagnostic => (
                diagnostic.Descriptor.Id, text.GetText(diagnostic.Span).TrimStart('$'), text.GetLineAndColumn(diagnostic.Span.Start))));
        await AssertRunsAsync(
            Source,
            """
            area with 2 0 0
            block 0 0
            level 5 with 2 0 0
            area with 2 0 0
            body 0
            area with 2 10 3
            square 20
            area with 2 10 3
            20

            """);
    }

    /// <summary>
    /// Using a property named <c>init</c> (rule 5.5.8) does not keep a constructor from doing its own work.
    /// </summary>
    [Fact]
    public Task PropertyNamedInit_LeavesTheConstructionAsItIs() => AssertRunsAsync("""
        open class Base {
            var `init`: Int = 7
            let Name: String
            init(name: String = "base") { Name = name }
        }
        class Derived : Base {
            let Own: Int = 3
            init(n: Int) { Print(super.init); self.init = n }
        }
        struct Point {
            var `init`: Int = 4
            let X: Int
            init(x: Int) { X = x; Print(self.init); self.init += x }
        }
        func Main() {
            let derived = Derived(9)
            Print("${derived.init} ${derived.Name} ${derived.Own}")
            let point = Point(2)
            Print("${point.init} ${point.X}")
        }
        """, "7\n9 base 3\n4\n6 2\n");

    /// <summary>
    /// <c>this</c> and <c>base</c> are ordinary names, and a constructor that calls a function of the name calls no other one.
    /// </summary>
    [Fact]
    public Task FunctionsNamedThisAndBase_AreCalledInAConstructor() => AssertRunsAsync("""
        open class Animal(let Name: String = "none") {
            func base(name: String) { Print("base $name") }
        }
        class Dog : Animal {
            let Age: Int
            init(name: String) { Age = 3; base(name); this(2) }
        }
        func this(n: Int) { Print("this $n") }
        func Main() {
            let this = Dog("Rex")
            let base = this
            Print("${this.Name} ${base.Age}")
        }
        """, "base Rex\nthis 2\nnone 3\n");

    /// <summary>
    /// A property named like a type may have that type if its own is not known (rule 6.26.3), so a static member of the type can
    /// be meant where there is no object yet.
    /// </summary>
    [Fact]
    public void PropertyOfAnUnknownTypeNamedLikeAType_LeavesTheTypeToTheArguments() => AssertDiagnostics("""
        import System.Version
        open class B(let N: Int)
        class C : B { let Version: Nope; init() : super(Version.Parse("8.1").Minor) { Version = Version.Parse("8.1") } }
        class D : B(Version.Parse("8.1").Minor) { let Version: Nope = 1 }
        struct S { let Version: Nope; init(n: Int = Version.Parse("8.1").Minor) { Version = 1 }; init(s: String) : self(Version.Parse(s).Minor) { } }
        class E : B { let Version = Other(); init() : super(Version.Parse("8.1").Minor) { } }
        class F : B { let Version: Nope; init() : super(Version.Minor) { Version = 1 } }
        class G : B { let Version: Int; init() : super(Version.Parse("8.1").Minor) { Version = 1 } }
        func Main() { }
        """,
        "SILK2014 3:28: The type 'Nope' could not be found",
        "SILK2014 4:56: The type 'Nope' could not be found",
        "SILK2014 5:25: The type 'Nope' could not be found",
        "SILK2002 6:29: The function 'Other' does not exist",
        "SILK2014 7:28: The type 'Nope' could not be found",
        "SILK2191 8:48: 'Version' cannot be used in the arguments of the base constructor, which run before the object exists");

    /// <summary>The type is meant also if it has been reported itself. Nothing is reported about the use of any property without a known type.</summary>
    [Fact]
    public void PropertyNamedLikeItsReportedType_LeavesTheTypeToTheArguments() => AssertDiagnostics("""
        import System.Versoin
        open class B(let N: Int)
        class C : B { let Versoin: Versoin; init() : super(Versoin.Parse("8.1").Minor) { } }
        class D : B { let Lost: Lost; init() : super(Lost.Parse("8.1").Minor) { } }
        struct S(let Twice: Twice) { init(n: Int = Twice.F()) : self(n) { } }
        class E : B { let Other: Lost; init() : super(Other.Parse("8.1").Minor) { } }
        class Twice; class Twice
        func Main() { }
        """,
        "SILK2079 1:15: Cannot import 'System.Versoin': 'System.Versoin' does not exist",
        "SILK2014 4:25: The type 'Lost' could not be found",
        "SILK2014 6:26: The type 'Lost' could not be found",
        "SILK2003 7:20: A symbol named 'Twice' is already defined in this scope");
}
