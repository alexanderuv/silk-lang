using Silk.Compiler;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Methods that a subclass overrides, and which one a call runs (rules 4.8 to 4.9.6 and 4.24).
/// </summary>
public sealed class MethodOverrideTests
{
    /// <summary>
    /// The class of the object decides, not the static type, also where an inherited method makes the call.
    /// </summary>
    [Fact]
    public Task Call_RunsTheOverrideOfTheObjectsOwnClass()
        => AssertRunsAsync(
            """
            class Puppy : Dog("Bit") { override func Speak(): String = "Yip!" }
            open class Dog(name: String) : Animal(name) { override func Speak(): String = "Woof!" }
            open class Animal(let Name: String) {
                open func Speak(): String = "..."
                func Describe(): String = "$Name says ${Speak()} ${self.Speak()}"
            }
            func Show(a: Animal) { Print("${a.Speak()} ${a.Describe()}") }
            func Main() {
                Show(Animal("It"))
                Show(Dog("Buddy"))
                Show(Puppy())
                Print("${Dog("Rex").Describe()} ${Puppy().Speak()}")
            }
            """,
            "... It says ... ...\nWoof! Buddy says Woof! Woof!\nYip! Bit says Yip! Yip!\nRex says Woof! Woof! Yip!\n");

    /// <summary>
    /// The other overload stays callable, and a class in the middle that overrides nothing changes nothing.
    /// </summary>
    [Fact]
    public Task OverrideOfOneOverload_LeavesTheOtherOne()
        => AssertRunsAsync(
            """
            open class A {
                open func F(n: Int): String = "A Int"
                open func F(s: String): String = "A String"
            }
            open class B : A()
            class C : B() {
                override func F(s: String): String = "C String"
                func Use(): String = "${F(1)}, ${F("")}, ${self.F(1)}, ${self.F("")}"
            }
            func Main() {
                let c = C()
                let a: A = c
                Print("${c.F(1)}, ${c.F("")}, ${a.F("")}, ${c.Use()}")
                Print("${B().F(1)}, ${B().F("")}")
            }
            """,
            "A Int, C String, C String, A Int, C String, A Int, C String\nA Int, A String\n");

    /// <summary>
    /// The runtime knows a method by its whole signature, so each more specific return type is a method of its own,
    /// and a call through every one of the base classes still runs the last override (rule 4.9.1).
    /// </summary>
    [Fact]
    public Task OverrideWithAMoreSpecificReturnType_RunsThroughEveryBaseClass()
        => AssertRunsAsync(
            """
            abstract class Source {
                abstract func Make(): Any
                func Show(): String = "made ${Make()}"
            }
            open class Text : Source() { override func Make(): String = "text" }
            open class Upper : Text() { override func Make() = "UPPER" }
            abstract class Shape : Source() { abstract override func Make(): Source }
            open class Box : Shape() { override func Make(): Text = Text() }
            class Crate : Box() { final override func Make(): Upper = Upper() }
            func Main() {
                Print("${Text().Show()}, ${Upper().Show()}, ${Upper().Make().Length}")
                let crate = Crate()
                let box: Box = crate
                let shape: Shape = crate
                let source: Source = crate
                Print("${crate.Make().Show()}, ${box.Make().Show()}, ${shape.Make().Show()}, ${source.Make().ToString()}")
            }
            """,
            "made text, made UPPER, 5\nmade UPPER, made UPPER, made UPPER, Upper\n");

    /// <summary>
    /// Silk and .NET code see the overrides of <c>ToString</c> and <c>GetHashCode</c>, also when a .NET base class has
    /// overridden the method before.
    /// </summary>
    [Fact]
    public Task OverridesOfAny_AreUsedByPrintTextAndDotNet()
        => AssertRunsAsync(
            """
            open class Point(let X: Int) {
                override func ToString(): String = "P$X"
                override func GetHashCode(): Int = X * 31
            }
            open class Five : Point(5)
            class Loud : Five() { override func ToString() = "LOUD" }
            class Writer : System.IO.StringWriter() { override func ToString(): String = "writer" }
            func Main() {
                let p = Point(2)
                let any: Any = Loud()
                Print(p)
                Print("$p ${p.ToString()} $any ${any.ToString()} " + p)
                Print(System.String.Concat(p, Five()))
                Print("${any.GetHashCode()} ${Five().GetHashCode()}")
                let writer: System.IO.TextWriter = Writer()
                Print("$writer ${writer.ToString()} ${Writer().ToString()}")
            }
            """,
            "P2\nP2 P2 LOUD LOUD P2\nP2P5\n155 155\nwriter writer writer\n");

    /// <summary>
    /// The runtime has both methods as virtual and final, but only one was virtual in C#.
    /// </summary>
    [Fact]
    public void DotNetMethodThatIsFinal_CannotBeOverridden()
        => AssertDiagnostics(
            TestReferences.WithLibrary,
            """
            class Statue : System.Monument() {
                override func ToString(): String = "statue"
                override func CompareTo(other: Any): Int = 1
            }
            func Main() { Print(Statue()) }
            """,
            "SILK2196 2:19: Cannot override 'Monument.ToString' because it is marked 'final'",
            "SILK2196 3:19: Cannot override 'Monument.CompareTo' because it is not virtual in .NET");

    /// <summary>
    /// The reason is about the modifiers of the member in a Silk library, too, not about what it is in .NET.
    /// </summary>
    [Theory]
    [InlineData("class C : L() { override func F() = 2 }", "1:31: Cannot override 'L.F' because it is not 'open'")]
    [InlineData("class C : L() { protected override func G() = 2 }", "1:41: Cannot override 'L.G' because it is not 'open'")]
    [InlineData("class C : L() { override let P: Int = 2 }", "1:30: Cannot override 'L.P' because it is not 'open'")]
    [InlineData("class C : L() { override var V: Int = 2 }", "1:30: Cannot override 'L.V' because it is not 'open'")]
    [InlineData("class C : L() { protected override let Q: Int = 2 }", "1:40: Cannot override 'L.Q' because it is not 'open'")]
    [InlineData("class C : M() { override func F() = 2 }", "1:31: Cannot override 'L.F' because it is not 'open'")]
    [InlineData("open class D : L(); class C : D() { override func F() = 2 }", "1:51: Cannot override 'L.F' because it is not 'open'")]
    // An override that only implements a member of an interface is no override in .NET.
    [InlineData("class C : M() { override func H() = 3 }", "1:31: Cannot override 'M.H' because it is marked 'final'")]
    [InlineData("class C : M() { override var R: Int = 3 }", "1:30: Cannot override 'M.R' because it is marked 'final'")]
    [InlineData("class C : M() { override func ToString() = \"c\" }", "1:31: Cannot override 'M.ToString' because it is marked 'final'")]
    // This one is not of the library.
    [InlineData("class C : L() { override func GetLifetimeService(): Any = 1 }", "1:31: Cannot override 'MarshalByRefObject.GetLifetimeService' because it is not virtual in .NET")]
    public void MemberOfALibraryThatIsNotOpen_CannotBeOverridden(string program, string error)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(CompilationOptions.Default, NotOpen, program, $"SILK2196 {error}");

    /// <summary>
    /// A <c>final</c> that is the default anyway is not in the assembly, so the reason is the one without it.
    /// </summary>
    [Theory]
    [InlineData("func K() = 2", "1:31: Cannot override 'L.K'")]
    [InlineData("let S: Int = 2", "1:30: Cannot override 'L.S'")]
    public void MemberOfALibraryWithARedundantFinal_CannotBeOverridden(string member, string error)
    {
        var program = $"class C : L() {{ override {member} }}; func Main() {{ }}";
        AssertDiagnostics($"{program}\n{NotOpen}", $"SILK2196 {error} because it is marked 'final'");
        using var library = new SilkLibrary("Lib", $"{NotOpen}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, program, $"SILK2196 {error} because it is not 'open'");
    }

    /// <summary>
    /// A class of another language has no <c>open</c>.
    /// </summary>
    [Theory]
    [InlineData("override func F() = 2", "2:31: Cannot override 'L.F' because it is not virtual in .NET")]
    [InlineData("override let P: Int = 2", "2:30: Cannot override 'L.P' because it is not virtual in .NET")]
    public void MemberOfAnotherLanguageThatIsNotVirtual_CannotBeOverridden(string member, string error)
    {
        using var library = SilkLibrary.OfAnotherLanguage("Lib", $"{NotOpen}\nfunc Main() {{ }}");
        AssertDiagnostics(library.Options, $"\nclass C : L() {{ {member} }}; func Main() {{ }}", $"SILK2196 {error}");
    }

    private const string NotOpen = """
        public interface I { func H(): Int; let R: Int }
        public open class L : System.MarshalByRefObject() {
            func F() = 1
            protected func G() = 1
            let P: Int = 1
            var V: Int = 1
            protected let Q: Int = 1
            final func K() = 1
            final let S: Int = 1
        }
        public open class M : L(), I {
            final override func H() = 2
            final override var R: Int get() = 2
            final override func ToString() = "m"
        }
        """;

    /// <summary>
    /// The method of <c>Any</c> is another one, which is not overridden.
    /// </summary>
    [Fact]
    public Task DotNetMethodThatHidesOneOfAny_IsOverridden()
        => AssertRunsAsync(
            """
            import System
            class Arrow : Signpost() { override func ToString(): String = "arrow to " + super.ToString() }
            func Main() {
                let signpost: Signpost = Arrow()
                let any: Any = signpost
                Print("${signpost.ToString()}, ${any.ToString()}")
            }
            """,
            "arrow to Signpost, Arrow\n",
            TestReferences.WithLibrary);

    /// <summary>
    /// The <c>$default</c> method that fills in an argument, and an <c>internal</c> method, which .NET code cannot override.
    /// </summary>
    [Fact]
    public Task OpenMethodWithDefaultsOrLessVisibility_CanBeCalled()
        => AssertRunsAsync(
            """
            open class A(let Step: Int) {
                open func Next(n: Int = Step): Int = n + 1
                internal open func Inner(): String = "A"
            }
            class B : A(5) { override func Inner(): String = "B" }
            func Main() {
                let a: A = B()
                Print("${a.Next()} ${a.Next(1)} ${a.Inner()}")
            }
            """,
            "6 2 B\n");

    /// <summary>
    /// The defaults are those of the first declaration, whatever the static type is, and the override runs (rule 4.9.3).
    /// The receiver and the arguments are evaluated once, in source order, before the defaults.
    /// </summary>
    [Fact]
    public Task OmittedArgument_TakesTheDefaultOfTheOverriddenMethod()
        => AssertRunsAsync(
            """
            func T(name: String, n: Int): Int { Print(name); return n }
            abstract class Shape(let Size: Int) {
                open func Unit(): Int = 1
                open func Scale(by: Int = Size * Unit(), times: Int = by + 1, name: String = "shape"): String = "Shape $by $times $name"
                abstract func Draw(depth: Int = T("default", 7)): String
                protected open func Hidden(n: Int = 5): Int = n
                func All(): String = "${Scale()} ${self.Scale(2)} ${Draw()} ${Hidden()}"
            }
            open class Rect(size: Int) : Shape(size) {
                override func Unit(): Int = 10
                override func Scale(factor: Int, count: Int, label: String): String = "Rect $factor $count $label"
                override func Draw(d: Int): String = "Rect at $d"
                override func Hidden(n: Int): Int = n * 100
                func Own(): String = "${Scale(count: 4)} ${self.Draw()} ${Hidden()}"
            }
            class Square : Rect(3) {
                final override func Scale(a: Int, b: Int, c: String): String = "Square $a $b $c"
            }
            func Make(): Square { Print("receiver"); return Square() }
            func Main() {
                let square = Square()
                let rect: Rect = square
                let shape: Shape = square
                Print("${square.Scale()}, ${rect.Scale(4)}, ${shape.Scale(name: "named")}")
                Print(shape.All())
                Print(square.Own())
                Print(Rect(2).Scale())
                Print(Make().Scale(c: "${T("c", 1)}", b: T("b", 2)))
                Print(Make().Draw())
                Print(square.Scale(square.Scale().Length, c: true ? "yes" : "no"))
            }
            """,
            """
            Square 30 31 shape, Square 4 5 shape, Square 30 31 named
            default
            Square 30 31 shape Square 2 3 shape Rect at 7 500
            default
            Square 30 4 shape Rect at 7 500
            Rect 20 21 shape
            receiver
            c
            b
            Square 30 2 1
            receiver
            default
            Rect at 7
            Square 18 19 yes

            """);

    /// <summary>
    /// The caller has the object and the arguments in locals, so an override with a more specific return type, a struct
    /// as an argument, a mask for each 32 parameters and an argument that leaves the function all work.
    /// </summary>
    [Fact]
    public Task OmittedArgumentOfAnOverride_WorksWithEveryKindOfArgument()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 34).Select(static i => $"p{i}: Int = {i}"));
        var overriding = string.Join(", ", Enumerable.Range(0, 34).Select(static i => $"q{i}: Int"));
        return AssertRunsAsync(
            $$"""
            struct Point(var X: Int, let Y: Int)
            open class A {
                open func Move(p: Point = Point(1, 2), q: Point = p): A { Print("A $p $q"); return self }
                open func Many({{parameters}}): Int = 0
                open func Text(s: String = "a", c: Char = 'c', d: Double = 1.5, b: Bool = true): String = ""
            }
            class B : A() {
                override func Move(p: Point, q: Point): B { Print("B $p $q"); return self }
                override func Many({{overriding}}): Int = q0 + q32 * 100 + q33 * 10000
                override func Text(s: String, c: Char, d: Double, b: Bool): String = "$s $c $d $b"
                func Leave(stop: Bool): Int {
                    Many(q1: 5, q33: stop ? 1 : return -1)
                    return 1
                }
            }
            func Main() {
                let b = B()
                b.Move().Move(q: Point(3, 4)).Move(Point(5, 6))
                let a: A = b
                a.Move()
                Print("${b.Many()} ${b.Many(q33: 1)} ${a.Many(p0: 7, p32: 2)}")
                Print("${a.Text()} ${b.Text(d: 2.5, s: "b")}")
                Print("${b.Leave(true)} ${b.Leave(false)}")
            }
            """,
            "B Point(X=1, Y=2) Point(X=1, Y=2)\nB Point(X=1, Y=2) Point(X=3, Y=4)\nB Point(X=5, Y=6) Point(X=5, Y=6)\nB Point(X=1, Y=2) Point(X=1, Y=2)\n"
                + "333200 13200 330207\na c 1.5 true b c 2.5 true\n1 -1\n");
    }

    /// <summary>
    /// A member that the subclass does not see is another one, so the code of each class uses its own (rule 4.9.4).
    /// </summary>
    [Fact]
    public Task MemberWithTheNameOfOneThatIsNotAccessible_IsAnotherMember()
        => AssertRunsAsync(
            """
            open class A {
                private let Name: String = "A.Name"
                private func F(n: Int = 1): String = "A.F $n"
                private func G(): String = "A.G"
                private let H: Int = 5
                func Show(): String = "$Name ${F()} ${self.F(2)} ${G()} $H"
                func Show(other: A): String = "${other.Name} ${other.F()}"
            }
            open class B : A() {
                let Name: String = "B.Name"
                open func F(n: Int): String = "B.F $n"
                let G: Int = 7
                func H(): String = "B.H"
                func Own(): String = "$Name ${F(3)} $G ${H()} ${Show()}"
            }
            class C : B() { override func F(m: Int): String = "C.F $m" }
            open class Safe(let Code: String) : Vault() {
                let Lock: Int = 9
                func Key(): Int = 8
                open func Turn(times: Int): String = "Safe.Turn $times"
                func Hide() { Print("Safe.Hide") }
            }
            func Main() {
                let c = C()
                let a: A = c
                Print(c.Own())
                Print("${c.Name} ${c.F(4)} ${c.G} ${c.H()}")
                Print("${a.Show()}, ${a.Show(c)}")
                let safe = Safe("code")
                Print("${safe.Code} ${safe.Lock} ${safe.Key()} ${safe.Turn(1)}")
                safe.Hide()
                Print(safe.Open())
            }
            """,
            """
            B.Name C.F 3 7 B.H A.Name A.F 1 A.F 2 A.G 5
            B.Name C.F 4 7 B.H
            A.Name A.F 1 A.F 2 A.G 5, A.Name A.F 1
            code 9 8 Safe.Turn 1
            Safe.Hide
            1 Vault.Lock Vault.Key Vault.Turn 2 Vault.Hide

            """,
            TestReferences.WithLibrary);

    /// <summary>
    /// <c>Int</c> and <c>Int?</c> are different parameter types (rule 4.17.1).
    /// </summary>
    [Fact]
    public Task MethodBesideOneThatTakesNull_IsAnOverload()
        => AssertRunsAsync(
            """
            class Knob : Dial() {
                func Turn(steps: Int): String = "Knob.Turn $steps"
                func Read(unit: Int): String = "Knob.Read $unit"
            }
            func Main() { let knob = Knob(); Print("${knob.Turn(1)} ${knob.Read(2)}") }
            """,
            "Knob.Turn 1 Knob.Read 2\n",
            TestReferences.WithLibrary);

    [Fact]
    public void OverrideThatMatchesNoMethodThatTakesNull_ShowsNoSignatureOfThat()
        => AssertDiagnostics(
            TestReferences.WithLibrary,
            """
            class Knob : Dial() {
                override func Turn(): String = ""
                override func Turn(steps: Int): String = ""
                override func Turn(steps: String): String = ""
                override func Read(unit: Int): String = ""
                override func Sum(steps: Int): Int = 1
            }
            func Main() { }
            """,
            "SILK2201 2:19: 'Turn()' overrides nothing; 'Dial' declares 'Turn' with other parameters",
            "SILK2196 3:19: Cannot override 'Dial.Turn' because its signature has a nullable type, which is not yet supported",
            "SILK2196 4:19: Cannot override 'Dial.Turn' because its signature has a nullable type, which is not yet supported",
            "SILK2201 5:19: 'Read(Int)' overrides nothing; 'Dial' declares 'Read' with other parameters",
            "SILK2196 6:19: Cannot override 'Dial.Sum' because Silk cannot declare 'params' parameters yet");

    [Theory]
    [InlineData("func Opened() { }", "2:6: 'Opened' would hide the inherited event 'Vault.Opened'")]
    [InlineData("class Opened", "2:7: 'Opened' would hide the inherited event 'Vault.Opened'")]
    [InlineData("let Open: Int = 1", "2:5: 'Open' would hide the inherited method 'Vault.Open'")]
    public void MemberWithTheNameOfADotNetOneThatIsAccessible_IsReported(string member, string error)
        => AssertDiagnostics(TestReferences.WithLibrary, $"class C : Vault() {{\n{member} }}\nfunc Main() {{ }}", $"SILK2129 {error}");

    /// <summary>
    /// The other kinds of member of a .NET class, of which some are only for subclasses.
    /// </summary>
    [Theory]
    [InlineData("Vehicle", "let Wheels: Int = 1", "2:5: 'Wheels' would hide the inherited field 'Vehicle.Wheels'")]
    [InlineData("Vehicle", "func Created() { }", "2:6: 'Created' would hide the inherited field 'Vehicle.Created'")]
    [InlineData("Truck", "let MaxWheels: Int = 1", "2:5: 'MaxWheels' would hide the inherited constant 'Vehicle.MaxWheels'")]
    [InlineData("Truck", "let Hidden: Int = 1", "2:5: 'Hidden' would hide the inherited property 'Vehicle.Hidden'")]
    [InlineData("Vehicle", "func Wheel() { }", "2:6: 'Wheel' would hide the inherited type 'Vehicle.Wheel'")]
    [InlineData("Vehicle", "let Engine: Int = 1", "2:5: 'Engine' would hide the inherited type 'Vehicle.Engine'")]
    [InlineData("Vehicle", "func Kind(): String = \"\"", "2:6: 'Kind' would hide the inherited method 'Vehicle.Kind'")]
    [InlineData("Vehicle", "func Secret(): String = \"\"", "2:6: 'Secret' would hide the inherited method 'Vehicle.Secret'")]
    [InlineData("Awkward", "func Changed() { }", "2:6: 'Changed' would hide the inherited event 'Awkward.Changed'")]
    [InlineData("Awkward", "let Generic: Int = 1", "2:5: 'Generic' would hide the inherited type 'Awkward.Generic'")]
    public void MemberThatHidesOneOfADotNetClass_IsReportedWithItsKind(string baseClass, string member, string error)
        => AssertDiagnostics(
            TestReferences.WithLibrary,
            $"class C : {baseClass}({(baseClass == "Awkward" ? "1" : "\"\"")}) {{\n{member} }}\nfunc Main() {{ }}",
            $"SILK2129 {error}");

    /// <summary>
    /// A call takes the first class from the receiver's out that has a method it fits, and an override counts where the
    /// method was first declared (rule 4.17.6).
    /// </summary>
    [Fact]
    public Task Call_TriesTheOverloadsOfTheDerivedClassFirst()
        => AssertRunsAsync(
            """
            open class Base {
                open func F(x: Int): String = "Base Int"
                func F(s: String): String = "Base String"
                func F(x: Int, y: Int = 2): String = "Base Int Int"
            }
            open class Plain : Base() {
                func F(x: Int64): String = "Plain Long"
                func Own(): String = "${F(1)}, ${self.F(1)}, ${F("a")}, ${F(1, 2)}"
            }
            class Overriding : Base() {
                func F(x: Int64): String = "Overriding Long"
                override func F(x: Int): String = "Overriding Int"
                func Own(): String = "${F(1)}, ${self.F(1)}, ${F("a")}, ${F(1, 2)}"
            }
            class Only : Plain() { override func F(x: Int): String = "Only Int" }
            func Main() {
                let plain = Plain()
                let overriding = Overriding()
                Print("${plain.F(1)}, ${plain.F("a")}, ${plain.F(1, 2)}, ${plain.Own()}")
                Print("${overriding.F(1)}, ${overriding.F("a")}, ${overriding.F(1, 2)}, ${overriding.Own()}")
                let base: Base = overriding
                Print("${base.F(1)}, ${Only().F(1)}")
            }
            """,
            """
            Plain Long, Base String, Base Int Int, Plain Long, Plain Long, Base String, Base Int Int
            Overriding Long, Base String, Base Int Int, Overriding Long, Overriding Long, Base String, Base Int Int
            Overriding Int, Plain Long

            """);

    [Fact]
    public Task Call_ChoosesAnOverloadByTheStaticTypeOfAnArgument()
        => AssertRunsAsync(
            """
            open class Animal
            open class Dog : Animal()
            class Puppy : Dog()
            func Show(a: Animal): String = "Animal"
            func Show(d: Dog): String = "Dog"
            class Vet {
                func Treat(a: Animal): String = "treats an animal"
                func Treat(d: Dog): String = "treats a dog"
            }
            func Main() {
                let a: Animal = Dog()
                let d = Dog()
                Print("${Show(a)} ${Show(d)} ${Show(Puppy())} ${Show(true ? d : a)}")
                Print("${Vet().Treat(a)}, ${Vet().Treat(d)}")
            }
            """,
            "Animal Dog Dog Animal\ntreats an animal, treats a dog\n");

    /// <summary>
    /// A named argument uses the names of the closest declaration in the static type of the receiver (rule 4.9.3).
    /// </summary>
    [Fact]
    public Task NamedArgument_UsesTheNamesOfTheStaticType()
        => AssertRunsAsync(
            """
            open class Base {
                open func F(x: Int, y: Int = 10): String = "Base $x $y"
                func Own(): String = F(y: 1, x: 2)
            }
            open class Derived : Base() {
                override func F(y: Int, x: Int): String = "Derived $y $x"
                func Self(): String = "${F(y: 1, x: 2)} ${self.F(y: 3)}"
            }
            class Last : Derived()
            func Main() {
                let last = Last()
                let base: Base = last
                Print("${last.F(y: 1)}, ${last.F(x: 5, y: 6)}, ${base.F(x: 1)}, ${base.F(y: 5, x: 6)}, ${last.Own()}, ${last.Self()}")
            }
            """,
            "Derived 1 10, Derived 6 5, Derived 1 10, Derived 6 5, Derived 2 1, Derived 1 2 Derived 3 10\n");

    /// <summary>
    /// A default reads the property of the object's own class, and stays out of the way of a property that is a parameter.
    /// </summary>
    [Fact]
    public Task DefaultOfAnOpenMethod_UsesTheOverrideOfAProperty()
        => AssertRunsAsync(
            """
            open class Shape(open let Size: Int) {
                open var Scale: Int = 1
                private let Kind: String = "shape"
                open func Grow(by: Int = Size * Scale, kind: String = Kind): String = "$kind by $by"
            }
            class Square(override let Size: Int, scale: Int) : Shape(100) {
                override var Scale: Int = scale
                    set(value) { field = value * 2 }
                let Kind: String = "square"
                override func Grow(amount: Int, what: String): String = "$Kind: $what grows by $amount"
            }
            func Main() {
                let square = Square(3, 2)
                let shape: Shape = square
                Print("${square.Grow()}, ${shape.Grow()}")
                shape.Scale = 5
                Print("${shape.Grow()}, ${shape.Grow(kind: "it")}, ${square.Grow(amount: 1)}")
                Print(Shape(4).Grow())
            }
            """,
            """
            square: shape grows by 6, square: shape grows by 6
            square: shape grows by 30, square: it grows by 30, square: shape grows by 1
            shape by 4

            """);

    /// <summary>
    /// The error shows that the .NET method is generic if the override has other parameters too.
    /// </summary>
    [Fact]
    public void OverrideOfAGenericDotNetMethod_ShowsItsTypeParameters()
        => AssertDiagnostics(
            TestReferences.WithLibrary,
            "class Knob : Dial() { override func Set(steps: Int) { }; override func Set() { } }\nfunc Main() { }",
            "SILK2196 1:37: Cannot override 'Dial.Set' because Silk cannot declare generic methods yet",
            "SILK2125 1:72: 'Set()' overrides nothing; 'Dial' declares 'Set<TUnit, TScale>(Int)'");
}
