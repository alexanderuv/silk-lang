using System.Reflection;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes that extend another class, of the program or of .NET: the members they inherit, the call of the
/// base constructor, and the conversion to the base class.
/// </summary>
public sealed class ClassInheritanceTests
{
    private const string Animal = "open class Animal(let Name: String) { func Speak(): String = \"$Name makes a sound\" }";
    private const string Dog = "open class Dog(name: String, let Breed: String) : Animal(name) { func Describe(): String = \"$Name, ${self.Name}, $Breed: ${Speak()}, ${self.Speak()}\" }";
    private const string Puppy = "class Puppy(name: String, let Weeks: Int) : Dog(name, \"mixed\") { func Show(): String = \"${Describe()}; ${self.Breed} $Breed; $Name is $Weeks weeks; ${Speak()}\" }";

    private const string UseOfPuppy = """
        func Main() {
            let puppy = Puppy("Rex", 8)
            Print(puppy.Show())
            Print("${puppy.Name} ${puppy.Breed} ${puppy.Weeks} ${puppy.Speak()} ${puppy.Describe()}")
        }
        """;

    /// <summary>
    /// The compiler resolves each base class before the members, so the order of the declarations does not matter.
    /// </summary>
    [Theory]
    [InlineData(Animal, Dog, Puppy)]
    [InlineData(Animal, Puppy, Dog)]
    [InlineData(Dog, Animal, Puppy)]
    [InlineData(Dog, Puppy, Animal)]
    [InlineData(Puppy, Animal, Dog)]
    [InlineData(Puppy, Dog, Animal)]
    public Task ChainOfThreeClasses_HasTheMembersOfAllInEveryOrder(string first, string second, string third)
        => AssertRunsAsync(
            $"{first}\n{second}\n{third}\n{UseOfPuppy}",
            """
            Rex, Rex, mixed: Rex makes a sound, Rex makes a sound; mixed mixed; Rex is 8 weeks; Rex makes a sound
            Rex mixed 8 Rex makes a sound Rex, Rex, mixed: Rex makes a sound, Rex makes a sound

            """);

    /// <summary>
    /// A name means a local, then a member of the class, then an inherited one, then a top-level function, then a
    /// built-in one, and a call skips the levels without a function that fits.
    /// </summary>
    [Fact]
    public Task NameInAClass_IsLookedUpInLevels()
        => AssertRunsAsync(
            """
            open class Base {
                let Top: String = "inherited"
                func Print(value: Int) { Print("base prints $value") }
                func Name(): String = "Base.Name"
                func Both(n: Int): String = "base int"
                func Wide(n: Int64): String = "base long"
            }
            open class Middle : Base() { func Wide(n: Int): String = "middle int" }
            class Sub : Middle() {
                func Both(s: String): String = "sub string"
                func Wide(s: String): String = "sub string"
                func Go(Local: String) {
                    let Name = "local"
                    Print("built-in")
                    Print(5)
                    Print("$Name ${Name()} $Top $Local")
                    Print("${Both(1)}, ${Both("x")}, ${self.Both(1)}")
                    Print("${Wide(1)}, ${Wide(3000000000)}, ${Wide("x")}, ${self.Wide(3000000000)}")
                    Print("${Outside(1)} ${OwnOrTop()}")
                }
                func OwnOrTop(): String = "own"
            }
            let Top = "top"
            func Name(): String = "top-level Name"
            func OwnOrTop(): String = "top-level"
            func Outside(n: Int): String = "outside"
            func Main() { Sub().Go("parameter"); Print(Top) }
            """,
            """
            built-in
            base prints 5
            local Base.Name inherited parameter
            base int, sub string, base int
            middle int, base long, sub string, base long
            outside own
            top

            """);

    /// <summary>
    /// The arguments run first, then the parameters of the class are stored, then the base constructor and its
    /// initializers run, and then those of the class.
    /// </summary>
    [Fact]
    public Task BaseConstructor_RunsAfterItsArgumentsAndBeforeTheInitializers()
        => AssertRunsAsync(
            """
            func T(name: String, n: Int): Int { Print("$name=$n"); return n }
            open class A(let F: Int, let S: Int = T("default of S", 20)) {
                let Own: Int = T("A.Own", F)
                init { Print("A $F $S") }
                init(text: String, b: Bool) : self(T("delegated", 1)) { Print("A(...) $text $b") }
            }
            class B(let Q: Int, n: Int = Q + 1) : A(S: T("second", n), F: T("first", Q)) {
                let Mine: Int = T("B.Mine", F + S)
                init { Print("B $Q $Own ${self.Own}") }
                init(text: String) : self(T("B(...)", 7)) { Print("$text $S") }
            }
            class C(b: Bool) : A(b ? "t${T("inside", 1)}" : "f", b && T("and", 1) == 1)
            class D : A(when T("when", 1) { 1 -> T("one", 1); else -> 2 }, if T("if", 2) > 1 { T("yes", 3) } else { 4 })
            func Main() { B(5); B("again"); C(true); D(); Print(D().S) }
            """,
            """
            second=6
            first=5
            A.Own=5
            A 5 6
            B.Mine=11
            B 5 5 5
            B(...)=7
            second=8
            first=7
            A.Own=7
            A 7 8
            B.Mine=15
            B 7 7 7
            again 8
            inside=1
            and=1
            delegated=1
            default of S=20
            A.Own=1
            A 1 20
            A(...) t1 true
            when=1
            one=1
            if=2
            yes=3
            A.Own=1
            A 1 3
            when=1
            one=1
            if=2
            yes=3
            A.Own=1
            A 1 3
            3

            """);

    /// <summary>
    /// An object converts to each class it extends wherever a value is converted, and stays the same object.
    /// </summary>
    [Fact]
    public Task Object_ConvertsToItsBaseClasses()
        => AssertRunsAsync(
            """
            open class Animal(var Name: String)
            open class Dog(name: String) : Animal(name)
            class Puppy(name: String) : Dog(name)
            class Cage(var Inside: Animal = Puppy("default")) { let Second: Animal = Dog("second") }
            let Shared: Animal = Puppy("shared")
            func Name(a: Animal, b: Animal = Puppy("omitted")): String = "${a.Name} ${b.Name}"
            func Return(p: Puppy): Animal { return p }
            func Body(p: Puppy): Dog = p
            func Main() {
                let puppy = Puppy("Rex")
                var animal: Animal = puppy
                Print("${animal === puppy} ${puppy === animal} ${animal == puppy} ${Return(puppy) === Body(puppy)}")
                animal.Name = "Max"
                Print(puppy.Name)
                animal = Dog("assigned")
                Print("${animal.Name} ${animal === puppy}")
                Print(Name(puppy))
                let cage = Cage()
                Print("${cage.Inside.Name} ${cage.Second.Name} ${Shared.Name}")
                cage.Inside = puppy
                Print(cage.Inside.Name)
                let either: Animal = if animal == puppy { puppy } else { Dog("branch") }
                Print("${either.Name} ${(true ? puppy : animal).Name}")
                let any: Any = puppy
                Print(any)
            }
            """,
            "true true true true\nMax\nassigned false\nMax omitted\ndefault second shared\nMax\nbranch Max\nPuppy\n");

    /// <summary>
    /// Inherited properties can be read and changed like those of the class, also before those of the class have
    /// their values, because the base constructor has run.
    /// </summary>
    [Fact]
    public Task InheritedProperty_CanBeUsedInInitializers()
        => AssertRunsAsync(
            """
            struct Point(var X: Int, let Y: Int)
            open class Base(let Size: Int, var Level: Int = 1, var Corner: Point = Point(1, 2)) {
                var Twice: Int get() = Level * 2 set(value) { Print("set $value"); Level = value / 2 }
            }
            class Sub(n: Int) : Base(n) {
                let Copy: Int = Size + self.Size
                let Late: Int
                init { Level = 5; self.Level += 1; Level++; Corner.X = Size; Late = Level + Twice; Twice += 2 }
            }
            func Main() {
                let s = Sub(3)
                Print("${s.Copy} ${s.Late} ${s.Level} ${s.Corner}")
                s.Corner.X += 1
                s.Twice = 40
                Print("${s.Level} ${s.Corner}")
            }
            """,
            "set 16\n6 21 8 Point(X=3, Y=2)\nset 40\n20 Point(X=4, Y=2)\n");

    /// <summary>
    /// The nested types that a class inherits are named as its own, also in an import.
    /// </summary>
    [Fact]
    public Task InheritedNestedType_IsNamedAsAnOwnOne()
        => AssertRunsAsync(
            """
            namespace Shop
            import Shop.Derived.Node
            import Shop.Derived.Node.Deep as Down
            class Uses(let N: Node, let D: Down)
            class Derived : Base() {
                let Own: Node = Node(4)
                class Inner { func Size(): Int = Node(77).Size }
                class FromInherited : Node(5)
            }
            open class Base { open class Node(let Size: Int) { class Deep(let D: Int) } }
            func Main() {
                Print("${Derived().Own.Size} ${Derived.Inner().Size()} ${Derived.FromInherited().Size}")
                let n: Derived.Node = Derived.Node(6)
                let u = Uses(n, Down(8))
                Print("${u.N.Size} ${u.D.D} ${u.N === n}")
            }
            """,
            "4 77 5\n6 8 true\n");

    /// <summary>
    /// A nested type with the name of an inherited one is another type. Each class means its own, and a class
    /// without one the inherited type.
    /// </summary>
    [Fact]
    public Task NestedTypeWithTheNameOfAnInheritedOne_IsATypeOfItsOwn()
        => AssertRunsAsync(
            """
            open class Animal {
                open class Builder { func Build(): String = "animal" }
                func Make(): String = Builder().Build()
            }
            class Dog : Animal() {
                class Builder(let Name: String) { func Build(): String = "dog $Name" }
                func MakeOwn(): String = Builder("Rex").Build()
            }
            class Cat : Animal()
            func Main() {
                Print("${Animal.Builder().Build()}, ${Dog.Builder("Ace").Build()}, ${Cat.Builder().Build()}")
                Print("${Dog().Make()}, ${Dog().MakeOwn()}")
                let builder: Any = Dog.Builder("Ace")
                Print("${builder is Dog.Builder} ${builder is Animal.Builder}")
            }
            """,
            "animal, dog Ace, animal\nanimal, dog Rex\ntrue false\n");

    /// <summary>
    /// A class of .NET can be extended with any constructor that a subclass can call, and its public members
    /// belong to the class.
    /// </summary>
    [Fact]
    public Task DotNetClass_CanBeExtended()
        => AssertRunsAsync(
            """
            class Car : Vehicle("car") {
                let Start: Int = Speed + Wheels
                init { Speed = 20; self.Speed += 1; Wheels++; Target = 30; Speed++ }
                func Show(): String = "${Describe()}, ${Describe(2)}, ${self.Describe()}, $Name, ${self.Name}, $MaxWheels, ${Kind()}, $Start"
                func Spare(): Wheel = Wheel()
            }
            class Default : Vehicle()
            class Fast(speed: Int) : Vehicle(isFast: speed > 5, speed: speed)
            open class Lorry(name: String) : Truck(name) {
                func Describe(flag: Bool): String = "flag $flag"
                func Show(): String = "${Describe()}; ${Describe(1)}; ${Describe("t")}; ${Describe(true)}; ${self.Describe("u")}; $Load"
            }
            class BigLorry : Lorry("big") { init { Load *= 3; Created = 100 } }
            class Greeter : Complete()
            class Square : FullForm()
            func Name(v: Vehicle): String = v.Name
            func Main() {
                Print(Car().Show())
                Print(Car().Spare().Size)
                Print(Default().Describe())
                Print(Fast(9).Describe())
                Print(Fast(1).Describe())
                let big = BigLorry()
                Print(big.Show())
                Print(big.Describe("outside"))
                Print(Name(big))
                Print(Car.MaxWheels)
                Print(BigLorry.Kind() + Vehicle.Created)
                let truck: Truck = big
                Print(truck === big)
                Print(Greeter().Greet())
                let shape: Form = Square()
                Print(shape.Area())
            }
            """,
            """
            Vehicle: car
            car at 31 on 5, number 2, car at 31 on 5, car, car, 18, kind, 14
            Vehicle: car
            16
            Vehicle: vehicle
            vehicle at 10 on 4
            Vehicle: fast
            fast at 9 on 4
            Vehicle: slow
            slow at 1 on 4
            Vehicle: big
            big at 5 on 4; number 1; text t; flag true; text u; 300
            text outside
            big
            18
            kind100
            true
            hello from Greeter
            1

            """,
            WithLibrary);

    /// <summary>
    /// A class of another Silk assembly is a .NET class here, and an <c>open</c> or <c>abstract</c> one can be extended.
    /// </summary>
    [Fact]
    public async Task ClassOfASilkLibrary_CanBeExtended()
    {
        using var library = new SilkLibrary("Zoo", """
            namespace Zoo
            public open class Animal(public let Name: String, public var Age: Int = 3) { public func Speak(): String = "$Name is $Age" }
            public abstract class Pet(name: String) : Animal(name, 1)
            public class Closed
            func Main() { }
            """);
        await AssertRunsAsync(
            "import Zoo\nclass Dog : Pet(\"Rex\") { init { Age += 1 } }\nfunc Main() { let a: Animal = Dog(); Print(a.Speak()) }",
            "Rex is 2\n",
            library.Options);
        AssertDiagnostics(
            library.Options,
            "import Zoo\nclass Dog : Closed()\nfunc Main() { Pet(\"a\") }",
            "SILK2187 2:13: Cannot extend 'Closed' because it is not 'open'",
            "SILK2075 3:15: Cannot create 'Pet' because it is an abstract class");
    }

    /// <summary>
    /// A class that is neither <c>open</c> nor <c>abstract</c> is sealed in .NET, so C# cannot extend it either.
    /// </summary>
    [Fact]
    public void ModifiersOfAClass_AreThoseOfTheDotNetClass()
        => WithLoadedProgram(
            "public open class Open\npublic abstract class Abstract : Open()\npublic final class Final : Abstract()\npublic class Default : System.IO.StringWriter()\nfunc Main() { }",
            static program =>
            {
                var types = program.Assembly.GetTypes().ToDictionary(static type => type.Name);
                Assert.Equal((false, false, typeof(object)), Describe(types["Open"]));
                Assert.Equal((true, false, types["Open"]), Describe(types["Abstract"]));
                Assert.Equal((false, true, types["Abstract"]), Describe(types["Final"]));
                Assert.Equal((false, true, typeof(StringWriter)), Describe(types["Default"]));

                static (bool, bool, Type?) Describe(Type type) => (type.IsAbstract, type.IsSealed, type.BaseType);
            });

    /// <summary>
    /// A type that no class can extend is an error with the reason.
    /// </summary>
    [Theory]
    [InlineData("Unconstructible()", "Unconstructible", "it has no accessible constructor")]
    [InlineData("Closed()", "Closed", "its abstract member 'Implement' is not accessible")]
    [InlineData("HalfClosed()", "HalfClosed", "its abstract member 'Value' is not accessible")]
    [InlineData("Unconstructible", "Unconstructible", "it has no accessible constructor")]
    public void DotNetClassThatNoClassCanExtend_IsAnErrorWithTheReason(string header, string name, string reason)
        => AssertDiagnostics(
            WithLibrary,
            $"abstract class C : {header} {{ func F() {{ Missing(); self.Missing }} }}\nfunc Main() {{ }}",
            $"SILK2187 1:20: Cannot extend '{name}' because {reason}");

    /// <summary>
    /// An abstract C# record requires a member that only another record can have, so no class can extend it. That is the only
    /// error, also for an <c>abstract</c> class, for those below it and for other abstract members that are left out.
    /// </summary>
    [Theory]
    [InlineData("class C : Emblem(\"a\")", "1:11: Cannot extend 'Emblem'")]
    [InlineData("class C : Emblem(\"a\") { override func Points(): Int = Name.Length + self.Name.Length }", "1:11: Cannot extend 'Emblem'")]
    [InlineData("abstract class B : Emblem(\"a\"); open class C : B(); class D : C()", "1:20: Cannot extend 'Emblem'")]
    [InlineData("class C : Crest(\"a\")", "1:11: Cannot extend 'Crest'")]
    [InlineData("class C : Plaque(\"a\")", "1:11: Cannot extend 'Plaque'")]
    [InlineData("class C : NumberEmblem(1)", "1:11: Cannot extend 'NumberEmblem'")]
    public void AbstractDotNetRecord_CannotBeExtended(string classes, string error)
        => AssertDiagnostics(
            WithLibrary,
            $"{classes}; func Main() {{ let c = C(); Print(c) }}",
            $"SILK2187 {error} because it is an abstract C# record, which requires a member that only another C# record can have");

    [Fact]
    public void OtherDotNetRecordThatNoClassCanExtend_IsAnErrorWithItsOwnReason()
        => AssertDiagnostics(
            WithLibrary,
            "class C : SealedMedal(\"a\")\nclass D : EmblemOf<Int>(1)\nfunc Main() { }",
            "SILK2187 1:11: Cannot extend 'SealedMedal' because it is a sealed .NET class",
            "SILK2015 2:11: A generic type is not yet supported by the compiler");

    /// <summary>
    /// A record that is not abstract is extended like any other .NET class, also below an abstract one.
    /// </summary>
    [Fact]
    public Task DotNetRecordThatIsNotAbstract_CanBeExtended()
        => AssertRunsAsync(
            """
            class Gold : Medal("gold") { func Shine(): String = "${Describe()} $Name" }
            abstract class Rare : Medal("rare")
            class Silver : Rare() { override func Points(): Int = 5 }
            func Main() { Print(Gold().Shine()); Print(Silver().Describe()); let crest: Crest = Silver(); Print(crest.Points()) }
            """,
            "gold 1 Gold gold\nrare 5 Silver\n5\n",
            WithLibrary);

    [Fact]
    public void DotNetClassWithAbstractMembers_IsExtendedOnlyByAnAbstractClass_WithoutThem()
        => AssertDiagnostics(
            WithLibrary,
            "class C : Form()\nabstract class D : PartialForm()\nclass E : D()\nfunc Main() { C() }",
            "SILK2198 1:7: 'C' does not implement 'Form.Area(): Double' and 'Form.Corners: Int'",
            "SILK2198 3:7: 'E' does not implement 'Form.Corners: Int'");

    /// <summary>
    /// A subclass can use the <c>protected</c> members of its base class on its own objects. Any other code
    /// cannot.
    /// </summary>
    [Fact]
    public void ProtectedMemberOfABaseClass_IsUsedOnlyOnObjectsOfTheSubclass()
        => AssertDiagnostics(
            WithLibrary,
            """
            class Car(let Other: Vehicle) : Vehicle("car") {
                func F(c: Car, e: Engine) {
                    Hidden; self.Hidden = 1; Secret(); c.Secret(); Other.Secret()
                }
            }
            func Main() { Car(Vehicle()).Hidden }
            """,
            "SILK2160 2:23: 'F' is 'public' but shows the type 'Engine', which is 'protected'",
            "SILK2255 3:62: 'Vehicle.Secret' is protected; in 'Car' it needs a receiver of type 'Car'",
            "SILK2066 6:30: 'Hidden' is protected and cannot be used here");

    /// <summary>
    /// A <c>protected</c> member that hides a <c>public</c> one, or that fits a call better, is the one that a subclass
    /// means, so the <c>public</c> one is not used instead. Other code uses the <c>public</c> one.
    /// </summary>
    [Fact]
    public Task ProtectedMemberThatComesBeforeAPublicOne_IsNotSkipped()
        => AssertRunsAsync(
            """
            class A : Guarded() {
                func F(): Int = Pick(5)
                func G(): String = "$Level ${self.Level} ${Step()} ${self.Step()} ${Pick("a")} ${Shared()} ${A.Shared()} ${Guarded.Shared()}"
                func H(other: Guarded): String = "${other.Level} ${other.Step()} ${other.Pick("a")}"
            }
            func Main() { let a = A(); Print("${a.Level} ${a.Step()} ${a.Pick("a")} ${A.Shared()} ${a.F()}, ${a.G()}, ${a.H(a)}") }
            """,
            "1 1 1 1 1, 2 2 2 2 2 2 2 2, 1 1 1\n",
            WithLibrary);

    [Fact]
    public void ProtectedMemberOfAClassOfTheProgram_IsUsedOnlyInSubclasses()
        => AssertDiagnostics(
            """
            open class Base {
                protected class Nested(let N: Int)
                protected func Two(s: String): Int = 1
                func Two(a: Any): Int = 2
                private let Private: Int = 1
            }
            class D : Base() {
                func F(a: Base.Nested) { Base.Nested(1); D.Nested(1); Two("a"); self.Two("a"); Two(1); Base().Two("a") }
                class In { func G(d: D) { Private; d.Private } }
            }
            func Main() { D().Two("a"); Base.Nested(1) }
            """,
            "SILK2160 8:15: 'F' is 'public' but shows the type 'Nested', which is 'protected'",
            "SILK2066 9:31: 'Private' is private and cannot be used here",
            "SILK2066 9:42: 'Private' is private and cannot be used here",
            "SILK2066 11:34: 'Nested' is protected and cannot be used here");

    /// <summary>
    /// The <c>protected</c> indexers and accessors of a .NET base class are for its subclasses too. They are not skipped for a
    /// <c>public</c> indexer that fits less well, and other code cannot use them.
    /// </summary>
    [Fact]
    public void ProtectedIndexerOrAccessorOfADotNetBaseClass_IsUsedOnlyOnObjectsOfTheSubclass()
        => AssertDiagnostics(
            WithLibrary,
            """
            class A : Partly() {
                func F(other: Partly, g: Many, h: A.Many, i: Partly.Many) {
                    self[1]
                    self[1] = 2
                    self["a"]
                    Written = 3
                    self.Written++
                    Print(Read)
                    Read += 1
                    Place.X = 5
                    self.Place.X = 5
                    other.Written = 1
                    other.Place.X = 1
                    Print(other.Read)
                    Print(other[1])
                }
            }
            class B : PartlyHiding() { func F() { self["a"] = 1; self["a"] } }
            func Main() { A().Written = 1; Print(A().Read) }
            """,
            "SILK2015 2:30: A generic type is not yet supported by the compiler",
            "SILK2015 2:39: A generic type is not yet supported by the compiler",
            "SILK2015 2:50: A generic type is not yet supported by the compiler",
            "SILK2085 4:13: Cannot assign to 'Partly.subscript' because it has no setter",
            "SILK2085 12:15: Cannot assign to 'Partly.Written' because its setter is protected; in 'A' it needs a receiver of type 'A'",
            "SILK2087 13:21: Cannot change 'X' because the setter of property 'Place' is protected; in 'A' it needs a receiver of type 'A'",
            "SILK2086 14:21: Cannot read 'Partly.Read' because its getter is protected; in 'A' it needs a receiver of type 'A'",
            "SILK2086 18:58: Cannot read 'PartlyHiding.subscript' because it has no getter",
            "SILK2085 19:19: Cannot assign to 'Partly.Written' because its setter is protected",
            "SILK2086 19:42: Cannot read 'Partly.Read' because its getter is protected");

    [Fact]
    public void ProtectedMemberOrSetterOfABaseClass_IsReportedByWhatTheCodeCanUse()
        => AssertDiagnostics(
            """
            open class Base { protected let P: Int = 1
              protected var Q: Int = 1
              protected func M() { }
              var X: Int = 1 protected set
              class In0 }
            class D : Base() { 
              class In { func F(d: D) { P; M(); Q = 1 } } 
              func T() { X = 3; self.X++; P(); self.P(); Base().X = 1 }
              class Deep { func G(d: D) { d.X = 1 } } }
            func Main() { D().X = 1 }
            """,
            "SILK2067 7:29: 'D.P' is not static; use it through a value of type 'D'",
            "SILK2067 7:32: 'D.M' is not static; use it through a value of type 'D'",
            "SILK2067 7:37: 'D.Q' is not static; use it through a value of type 'D'",
            "SILK2058 8:31: 'P' is a property of type 'Int' and cannot be called",
            "SILK2058 8:41: 'P' is a property of type 'Int' and cannot be called",
            "SILK2085 8:53: Cannot assign to 'Base.X' because its setter is protected; in 'D' it needs a receiver of type 'D'",
            "SILK2085 10:19: Cannot assign to 'Base.X' because its setter is protected");

    /// <summary>
    /// A property hides no function of its name, also when it is <c>protected</c>.
    /// </summary>
    [Fact]
    public Task ProtectedPropertyOfABaseClass_HidesNoFunction()
        => AssertRunsAsync(
            """
            open class S { let Pub: Int = 1
             protected let Prot: Int = 1 }
            func Pub(): String = "top"
            func Prot(): String = "top prot"
            func Taken(): String = "top taken"
            class A : S() { func T(): String = Pub() + Prot() }
            class B : Partly() { func T(): String = Taken() + self["a"] + self["b"] }
            func Main() { Print(A().T() + B().T()); Print(PartlyHiding()["a"]); Print(Partly()[1]) }
            """,
            "toptop prottop taken11\n1\n1\n",
            WithLibrary);

    /// <summary>
    /// A function that a call fits is used where the type of its name is not further in, whatever the type's visibility is.
    /// </summary>
    [Theory]
    [InlineData("protected")]
    [InlineData("public")]
    public Task ConstructorOfANestedType_IsNotSkippedForATypeFurtherOut(string visibility)
        => AssertRunsAsync(
            $$"""
            open class B { {{visibility}} class T { func Name(): String = "nested" } }
            class T { func Name(): String = "top" }
            open class M { {{visibility}} class F(let Text: String); {{visibility}} class P }
            func F(n: Int): String = "function"
            let P: Int = 5
            class C : B() { func Use(): String = T().Name() }
            class D : M() { func Use(): String = "${F("type").Text} ${F(1)} $P" }
            func Main() { Print(C().Use()); Print(D().Use()) }
            """,
            "nested\ntype function 5\n");

    /// <summary>
    /// A <c>protected</c> nested type of a base class hides the types of its name further out, so none of
    /// those is used instead, although it has the members that the code names.
    /// </summary>
    [Fact]
    public void ProtectedNestedTypeOfABaseClass_IsNotSkippedForOneFurtherOut()
        => AssertDiagnostics(
            WithLibrary,
            """
            open class B { protected open class T(let A: Int = 1) }
            open class T(let Z: String = "top")
            func Tf() { }
            class C : B() {
              func F(t: T): String { let u: T = t; T; T.X; T<Int>(); T(); let w: Array<T> = 1; return u.Z }
              class In { func G(): String { T; T.X; return T().Z } }
              class Sub : T()
            }
            func Main() { Print(C().F(T())); Print(C.In().G()); Print(C.Sub().Z) }
            """,
            "SILK2160 5:13: 'F' is 'public' but shows the type 'T', which is 'protected'",
            "SILK2064 5:40: 'T' is a type and cannot be used as a value",
            "SILK2065 5:45: The type 'T' has no member named 'X'",
            "SILK2015 5:48: A generic type is not yet supported by the compiler",
            "SILK2015 5:70: A generic type is not yet supported by the compiler",
            "SILK2065 5:93: The type 'T' has no member named 'Z'",
            "SILK2064 6:33: 'T' is a type and cannot be used as a value",
            "SILK2065 6:38: The type 'T' has no member named 'X'",
            "SILK2065 6:52: The type 'T' has no member named 'Z'",
            "SILK2187 7:15: Cannot extend 'T' because it is less visible than 'Sub'",
            "SILK2065 9:67: The type 'Sub' has no member named 'Z'");

    [Fact]
    public void ProtectedNestedTypeOfABaseClass_HidesThePublicOneThatItsBaseClassHas()
        => AssertDiagnostics(
            WithLibrary,
            """
            open class B0 { open class T(let Q: Int = 1) }
            open class B : B0() { protected class T(let A: Int = 1) }
            class C : B() { func F(t: T, u: C.T, v: B.T, w: B0.T) { T(); C.T(); B0.T(); C.T; B0.T().Q } }
            func Main() { Print(C.T().Q); Print(B.T().Q) }
            """,
            "SILK2160 3:27: 'F' is 'public' but shows the type 'T', which is 'protected'",
            "SILK2160 3:33: 'F' is 'public' but shows the type 'T', which is 'protected'",
            "SILK2160 3:41: 'F' is 'public' but shows the type 'T', which is 'protected'",
            "SILK2064 3:77: 'C.T' is a type and cannot be used as a value");

    [Fact]
    public void ProtectedNestedTypeOfADotNetBaseClass_IsNotSkippedForOneFurtherOut()
        => AssertDiagnostics(
            WithLibrary,
            """
            class Engine(let Z: Int = 1)
            class V : Vehicle() { func F(e: Engine): Int = Engine().Z
             class S : Engine() }
            func Main() { }
            """,
            "SILK2160 2:33: 'F' is 'public' but shows the type 'Engine', which is 'protected'",
            "SILK2065 2:57: The type 'Engine' has no member named 'Z'",
            "SILK2187 3:12: Cannot extend 'Engine' because it is less visible than 'S'");

    /// <summary>
    /// A nested class can name the types that the class around it inherits, so one that it cannot use is reported as such
    /// in expressions and in type annotations.
    /// </summary>
    [Fact]
    public void InheritedNestedTypeThatANestedClassCannotUse_IsReportedAsSuch()
        => AssertDiagnostics(
            WithLibrary,
            """
            open class B { protected class T(let A: Int = 1)
             private class Pr }
            class Pr2
            class C : B() {
             class In { func G() { T(); T; let x: T = 1; Pr(); Pr; Pr.X; let y: Pr = 1 } }
            }
            func Main() { C.T(); let c: C.T = 1 }
            """,
            "SILK2064 5:29: 'T' is a type and cannot be used as a value",
            "SILK2009 5:43: Cannot convert type 'Int' to 'T'",
            "SILK2066 5:46: 'Pr' is private and cannot be used here",
            "SILK2066 5:52: 'Pr' is private and cannot be used here",
            "SILK2066 5:56: 'Pr' is private and cannot be used here",
            "SILK2066 5:69: 'Pr' is private and cannot be used here",
            "SILK2066 7:17: 'T' is protected and cannot be used here",
            "SILK2066 7:31: 'T' is protected and cannot be used here");

    [Fact]
    public void InheritedDotNetTypeThatANestedClassCannotUse_IsReportedAsSuch()
        => AssertDiagnostics(
            WithLibrary,
            """
            class V : Vehicle() { class Engine2 
              class In { func G(e: Engine, w: Wheel) { Engine(); Engine; Engine.X; Wheel() } } }
            class A : Awkward(1) { class In { func G() { Generic(); Generic; let g: Generic = 1; Changed; Maybe } } }
            class Wheel
            func Main() { }
            """,
            "SILK2160 2:24: 'G' is 'public' but shows the type 'Engine', which is 'protected'",
            "SILK2064 2:54: 'Engine' is a type and cannot be used as a value",
            "SILK2065 2:69: The type 'Engine' has no member named 'X'",
            "SILK2068 3:46: 'Awkward.Generic' needs generic types, which is not yet supported by the compiler",
            "SILK2068 3:57: 'Awkward.Generic' needs generic types, which is not yet supported by the compiler",
            "SILK2015 3:73: A generic type is not yet supported by the compiler",
            "SILK2068 3:86: 'Awkward.Changed' needs events, which is not yet supported by the compiler",
            "SILK2067 3:95: 'A.Maybe' is not static; use it through a value of type 'A'");

    /// <summary>
    /// The error names what the method needs, whether or not its parameters take the arguments, and is the
    /// same with and without a receiver.
    /// </summary>
    [Theory]
    [InlineData("AddClaims()", "SILK2068", "'ClaimsIdentity.AddClaims' needs generic types, which is not yet supported by the compiler")]
    [InlineData("AddClaims(1, 2)", "SILK2068", "'ClaimsIdentity.AddClaims' needs generic types, which is not yet supported by the compiler")]
    [InlineData("AddClaims(other: 1)", "SILK2068", "'ClaimsIdentity.AddClaims' needs generic types, which is not yet supported by the compiler")]
    [InlineData("AddClaims(true ? .A : 1, .B)", "SILK2068", "'ClaimsIdentity.AddClaims' needs generic types, which is not yet supported by the compiler")]
    [InlineData("Fill(1)", "SILK2069", "'Abacus.Fill' cannot be used from Silk because it uses an array with more than one dimension")]
    [InlineData("Shift()", "SILK2068", "'Abacus.Shift' needs generic types, which is not yet supported by the compiler")]
    [InlineData("Shift(1)", "SILK2069", "'Abacus.Shift' cannot be used from Silk because it uses an array with more than one dimension")]
    [InlineData("Reckon(1)", "SILK2068", "'ICounts.Reckon' needs generic types, which is not yet supported by the compiler")]
    public void InheritedDotNetMethodThatAProgramCannotUse_IsReportedAsSuch(string call, string code, string message)
    {
        var baseClass = call.StartsWith("AddClaims", StringComparison.Ordinal) ? "System.Security.Claims.ClaimsIdentity" : "Abacus";
        AssertDiagnostics(
            WithLibrary,
            $"class C : {baseClass}(), ICounts {{\nfunc F() {{\n{call}\nself.{call}\n}}\n}}\nfunc Main() {{ }}",
            $"{code} 3:1: {message}",
            $"{code} 4:6: {message}");
    }

    [Fact]
    public void InheritedStaticDotNetMethodThatAProgramCannotUse_IsReportedAsSuch()
        => AssertDiagnostics(
            WithLibrary,
            "class C : Abacus() { func F() { Total(); Abacus.Total() } }\nfunc Main() { }",
            "SILK2068 1:33: 'Abacus.Total' needs generic types, which is not yet supported by the compiler",
            "SILK2068 1:49: 'Abacus.Total' needs generic types, which is not yet supported by the compiler");

    /// <summary>It is reported also where the type must choose between two bodies of the property.</summary>
    [Fact]
    public void InheritedDotNetPropertyThatAProgramCannotUse_IsReportedAsSuch()
        => AssertDiagnostics(
            WithLibrary,
            "abstract class C : ILeftArchive, IRightArchive { func F() { let a = Books; let b = self.Books } }\nfunc Main() { }",
            "SILK2226 1:34: 'C' cannot implement 'IArchive.Books' because its signature has a generic type, which is not yet supported",
            "SILK2068 1:69: 'IArchive.Books' needs generic types, which is not yet supported by the compiler",
            "SILK2068 1:89: 'IArchive.Books' needs generic types, which is not yet supported by the compiler");

    /// <summary>
    /// A type of the header that is not known may be an interface with a default of the name, which the call then means.
    /// </summary>
    [Theory]
    [InlineData("AddClaims()")]
    [InlineData("self.AddClaims()")]
    [InlineData("super.AddClaims()")]
    [InlineData("C().AddClaims()")]
    public void DotNetMethodThatAProgramCannotUse_OnAClassWithAnUnknownSupertype_IsNotReported(string call)
        => AssertDiagnostics(
            $"import System.Security.Claims.ClaimsIdentity\nclass C : ClaimsIdentity(), Missing {{ func F() {{ {call} }} }}\nfunc Main() {{ }}",
            "SILK2014 2:29: The type 'Missing' could not be found");

    /// <summary>An interface gives a class no static method, so its call means the one of the base class.</summary>
    [Fact]
    public void StaticDotNetMethodThatAProgramCannotUse_OnAClassWithAnUnknownSupertype_IsReported()
        => AssertDiagnostics(
            WithLibrary,
            "class C : Abacus(), Missing\nfunc Main() { C.Total() }",
            "SILK2014 1:21: The type 'Missing' could not be found",
            "SILK2068 2:17: 'Abacus.Total' needs generic types, which is not yet supported by the compiler");

    /// <summary>Where the name before the dot is also a value, the call may mean a default that runs on it.</summary>
    [Fact]
    public void StaticDotNetMethodThatAProgramCannotUse_OnANameThatIsAlsoAValue_IsNotReported()
        => AssertDiagnostics(
            WithLibrary,
            "class Bead : Abacus(), Missing\nclass H { let Bead: Bead = Bead(); func F() { Bead.Total() } }\nfunc Main() { }",
            "SILK2014 1:24: The type 'Missing' could not be found");

    /// <summary>The errors of the arguments do not depend on which method the call means.</summary>
    [Fact]
    public void ArgumentsOfACallThatMayMeanAnUnknownMethod_AreChecked()
        => AssertDiagnostics(
            WithLibrary,
            "class C : Abacus(), Missing\nstruct S : ICounts, Missing\nfunc Main() { C().Shift(1 + true); S().Reckon(1 + true) }",
            "SILK2014 1:21: The type 'Missing' could not be found",
            "SILK2014 2:21: The type 'Missing' could not be found",
            "SILK2020 3:27: Operator '+' cannot be applied to operands of type 'Int' and 'Bool'",
            "SILK2020 3:49: Operator '+' cannot be applied to operands of type 'Int' and 'Bool'");

    /// <summary>A default of the name runs, though the base class has a method of it that no program can use.</summary>
    [Fact]
    public Task DefaultBesideADotNetMethodThatAProgramCannotUse_Runs()
        => AssertRunsAsync(
            """
            import System.Security.Claims.ClaimsIdentity
            interface Claimed { func AddClaims() { Print("default") } }
            class C : ClaimsIdentity(), Claimed { func F() { AddClaims(); self.AddClaims(); super.AddClaims() } }
            func Main() { C().F(); C().AddClaims() }
            """,
            "default\ndefault\ndefault\ndefault\n");

    /// <summary>
    /// What is known of the name cannot be called, but a type of the header that is not known may be an interface with a
    /// default that can: a call looks for a candidate at every level.
    /// </summary>
    [Theory]
    [InlineData("NewLine()")]
    [InlineData("self.NewLine()")]
    [InlineData("super.NewLine()")]
    [InlineData("C().NewLine()")]
    [InlineData("self.Changed()")]
    [InlineData("super.Changed()")]
    [InlineData("C().Changed()")]
    [InlineData("self.Generic()")]
    [InlineData("self.Synchronized(self)")]
    [InlineData("super.Synchronized(self)")]
    [InlineData("C().Synchronized(self)")]
    [InlineData("Level()")]
    [InlineData("self.Level()")]
    [InlineData("super.Level()")]
    [InlineData("self.Part()")]
    [InlineData("super.Part()")]
    [InlineData("argument()")]
    [InlineData("here()")]
    [InlineData("Bare(1)")]
    [InlineData("Shape()")]
    [InlineData("Math()")]
    public void CallOfANameThatAnUnknownSupertypeMayHave_IsNotReported(string call)
    {
        var baseClass = call.Contains("Changed", StringComparison.Ordinal) || call.Contains("Generic", StringComparison.Ordinal) ? "Awkward(1)" : "System.IO.StringWriter()";
        AssertDiagnostics(
            WithLibrary,
            $$"""
            open class Base : {{baseClass}} { let Level: Int = 1; class Part }
            class Bare
            abstract class Shape
            class C : Base(), Missing { func F(argument: Int) { let here = 1; {{call}} } }
            func Main() { }
            """,
            "SILK2014 4:19: The type 'Missing' could not be found");
    }

    /// <summary>The defaults that <see cref="CallOfANameThatAnUnknownSupertypeMayHave_IsNotReported"/> is about.</summary>
    [Fact]
    public Task DefaultBesideOtherThingsOfItsName_Runs()
        => AssertRunsAsync(
            """
            open class Base : System.IO.StringWriter() { let Level: Int = 1; class Part }
            class Bare
            abstract class Shape
            interface Named {
                func NewLine() { Print("NewLine") }
                func Synchronized(c: C) { Print("Synchronized") }
                func Level() { Print("Level") }
                func Part() { Print("Part") }
                func argument() { Print("argument") }
                func here() { Print("here") }
                func Bare(n: Int) { Print("Bare") }
                func Shape() { Print("Shape") }
                func Math() { Print("Math") }
            }
            class C : Base(), Named {
                func F(argument: Int) {
                    let here = 1
                    NewLine(); self.NewLine(); super.NewLine(); C().NewLine()
                    self.Synchronized(self); super.Synchronized(self); C().Synchronized(self)
                    Level(); self.Level(); super.Level(); self.Part(); super.Part()
                    argument(); here(); Bare(1); Shape(); Math()
                }
            }
            func Main() { C().F(1) }
            """,
            "NewLine\nNewLine\nNewLine\nNewLine\nSynchronized\nSynchronized\nSynchronized\nLevel\nLevel\nLevel\nPart\nPart\nargument\nhere\nBare\nShape\nMath\n");

    /// <summary>
    /// A class does not inherit the static members of an interface, and its base class is known, so the call
    /// gets the same error as without the type that is not known. In the class, <c>C</c> may be a member that is not known either.
    /// </summary>
    [Theory]
    [InlineData("C.Flush()", "SILK2067 5:3: 'C.Flush' is not static; use it through a value of type 'C'")]
    [InlineData("C.F()", "SILK2067 5:3: 'C.F' is not static; use it through a value of type 'C'")]
    [InlineData("C.NewLine()", "SILK2058 5:3: 'NewLine' is a property of type 'String' and cannot be called")]
    [InlineData("C.Synchronized()", "SILK2050 5:16: No argument for parameter 'writer' of 'TextWriter.Synchronized'")]
    [InlineData("C.Equals(1)", "SILK2050 5:11: No argument for parameter 'objB' of 'Any.Equals'")]
    [InlineData("C.Own()", "SILK2058 5:3: 'Own' is a property of type 'Int' and cannot be called")]
    [InlineData("let c: C = .Synchronized(C())", "SILK2009 5:13: Cannot convert type 'TextWriter' to 'C'")]
    [InlineData("let c: C = .Flush()", "SILK2067 5:13: 'C.Flush' is not static; use it through a value of type 'C'")]
    public void StaticCallOnAClassWithAnUnknownInterface_IsReported(string call, string error)
        => AssertDiagnostics(
            $"class C : System.IO.StringWriter(), Missing {{\nlet Own: Int = 1; func F() {{ }}\n}}\nfunc Main() {{\n{call}\n}}",
            "SILK2014 1:37: The type 'Missing' could not be found",
            error);

    /// <summary>Code in a nested class has no object of the class around it, so it calls none of its methods by name.</summary>
    [Fact]
    public void CallInAClassNestedInOneWithAnUnknownInterface_IsReported()
        => AssertDiagnostics(
            """
            func Top() { }
            class C : System.IO.StringWriter(), Missing { class In { func F(argument: Int) { argument(); Top(1) } } }
            func Main() { }
            """,
            "SILK2014 2:37: The type 'Missing' could not be found",
            "SILK2058 2:82: 'argument' is a parameter of type 'Int' and cannot be called",
            "SILK2006 2:98: Too many arguments for 'Top': it takes 0");

    /// <summary>
    /// A base class that is not known may have a static method of the name, or a nested type that the call creates.
    /// </summary>
    [Theory]
    [InlineData("C.F()")]
    [InlineData("C.Equals(1)")]
    [InlineData("C.Other()")]
    [InlineData("argument()")]
    [InlineData("Main(1)")]
    public void CallInAClassWithAnUnknownBaseClass_IsNotReported(string call)
        => AssertDiagnostics(
            $"class C : Missing {{ func F(argument: Int) {{ {call} }}; class In {{ func F(argument: Int) {{ {call} }} }} }}\nfunc Main() {{ }}",
            "SILK2014 1:11: The type 'Missing' could not be found");

    /// <summary>
    /// A method of the name of a property would be an error if the type of the property inherited it.
    /// </summary>
    [Theory]
    [InlineData("class", "Own()")]
    [InlineData("class", "self.Own()")]
    [InlineData("struct", "Own()")]
    [InlineData("struct", "self.Own()")]
    [InlineData("interface", "self.Own()")]
    public void CallOfAPropertyOfTheTypeWithTheUnknownSupertype_IsReported(string kind, string call)
        => AssertDiagnostics(
            $"{kind} T : Missing {{\nvar Own: Int get() = 1\nfunc F() {{\n{call}\n}} }}\nfunc Main() {{ }}",
            $"SILK2014 1:{kind.Length + 6}: The type 'Missing' could not be found",
            $"SILK2058 4:{call.IndexOf("Own", StringComparison.Ordinal) + 1}: 'Own' is a property of type 'Int' and cannot be called");

    /// <summary>A nested type hides a method as a property does. It is static, and a call of its name creates it.</summary>
    [Theory]
    [InlineData("Part(1)", "SILK2006 4:6: Too many arguments for 'Part': it takes 0")]
    [InlineData("Shape()", "SILK2075 4:1: Cannot create 'Shape' because it is an abstract class")]
    [InlineData("self.Part()", "SILK2072 4:6: 'C.Part' is static; use it through the type 'C'")]
    [InlineData("C().Part()", "SILK2072 4:5: 'C.Part' is static; use it through the type 'C'")]
    public void CallOfANestedTypeOfTheClassWithTheUnknownSupertype_IsReported(string call, string error)
        => AssertDiagnostics(
            $"class C : Missing {{\nclass Part; abstract class Shape\nfunc F() {{\n{call}\n}} }}\nfunc Main() {{ }}",
            "SILK2014 1:11: The type 'Missing' could not be found",
            error);

    /// <summary>
    /// What a base type declares hides only what that type inherits, not the default of an interface that a class further down
    /// lists.
    /// </summary>
    [Theory]
    [InlineData("Own()")]
    [InlineData("self.Own()")]
    [InlineData("super.Own()")]
    [InlineData("D().Own()")]
    [InlineData("Part(1)")]
    [InlineData("self.Part()")]
    [InlineData("Size()")]
    [InlineData("self.Size()")]
    public void CallOnAClassThatListsAnotherUnknownInterface_IsNotReported(string call)
        => AssertDiagnostics(
            $$"""
            open class C : Missing { let Own: Int = 1; class Part }
            interface Sized : Missing { var Size: Int get() = 1 }
            class D : C(), Sized, Other { func F() { {{call}} } }
            func Main() { }
            """,
            "SILK2014 1:16: The type 'Missing' could not be found",
            "SILK2014 2:19: The type 'Missing' could not be found",
            "SILK2014 3:23: The type 'Other' could not be found");

    [Fact]
    public Task DefaultOfAnInterfaceListedBelowOtherThingsOfItsName_Runs()
        => AssertRunsAsync(
            """
            open class C { open let Own: Int = 1; class Part }
            interface Other { func Own() { Print("Own") }; func Part(n: Int) { Print("Part") } }
            class D : C(), Other { func F() { Own(); self.Own(); super.Own(); Part(1); self.Part(1) } }
            class E : C(), Other { override let Own: Int = 2; func F() { Own(); self.Own(); super.Own() } }
            func Main() { D().F(); E().F() }
            """,
            "Own\nOwn\nOwn\nPart\nPart\nOwn\nOwn\nOwn\n");

    [Theory]
    [InlineData("Own()")]
    [InlineData("self.Own()")]
    [InlineData("super.Own()")]
    [InlineData("C().Own()")]
    public void CallOfAPropertyThatOverridesOneOfABaseClass_BesideAnUnknownInterface_IsNotReported(string call)
        => AssertDiagnostics(
            $"open class B {{ open let Own: Int = 1 }}\nclass C : B(), Missing {{ override let Own: Int = 2; func F() {{ {call} }} }}\nfunc Main() {{ }}",
            "SILK2014 2:16: The type 'Missing' could not be found");

    [Theory]
    [InlineData("interface T : P, Missing { override var Own: Int get() = 1; func F() { CALL } }", "Own()")]
    [InlineData("interface T : P, Missing { override var Own: Int get() = 1; func F() { CALL } }", "self.Own()")]
    [InlineData("interface T : P, Missing { override var Own: Int get() = 1 }; class D : T { func F() { CALL } }", "Own()")]
    [InlineData("interface T : P, Missing { override var Own: Int get() = 1 }; struct S : T { func F() { CALL } }", "self.Own()")]
    [InlineData("class C : Missing(), P { override let Own: Int = 1; func F() { CALL } }", "Own()")]
    [InlineData("class C : Missing(), P { override let Own: Int = 1; func F() { CALL } }", "self.Own()")]
    [InlineData("open class A : Missing(); class C : A() { override let Own: Int = 1; func F() { CALL } }", "Own()")]
    public void CallOfAPropertyWhoseOverrideHidesNoMethod_BesideAnUnknownSupertype_IsNotReported(string declaration, string call)
    {
        var source = $"interface P {{ var Own: Int get() = 0 }}; func Own(text: String) {{ }}; {declaration.Replace("CALL", call, StringComparison.Ordinal)}\nfunc Main() {{ }}";
        AssertDiagnostics(source, $"SILK2014 1:{source.IndexOf("Missing", StringComparison.Ordinal) + 1}: The type 'Missing' could not be found");
    }

    [Fact]
    public Task DefaultBesideAPropertyWhoseOverrideHidesNoMethod_Runs()
        => AssertRunsAsync(
            """
            interface P { var Own: Int get() = 0 }
            interface Other { func Own() { Print("Own") } }
            open class B { open let Own: Int = 0 }
            interface T : P, Other { override var Own: Int get() = 1; func F() { Own(); self.Own() } }
            class D : T { func G() { Own() } }
            class C : B(), Other { override let Own: Int = 1; func F() { Own(); self.Own() } }
            func Main() { D().F(); D().G(); C().F() }
            """,
            "Own\nOwn\nOwn\nOwn\nOwn\n");

    /// <summary>
    /// The <c>override</c> of only an interface's property hides a method, in a struct and in a class whose base classes are
    /// known.
    /// </summary>
    [Theory]
    [InlineData("struct T : P")]
    [InlineData("class T : B(), P")]
    public void CallOfAPropertyThatOverridesOneOfAnInterface_BesideAnUnknownInterface_IsReported(string header)
        => AssertDiagnostics(
            $"open class B; interface P {{ var Own: Int get() = 0 }}\n{header}, Missing {{ override var Own: Int get() = 1\nfunc F() {{\nself.Own()\n}} }}\nfunc Main() {{ }}",
            $"SILK2014 2:{header.Length + 3}: The type 'Missing' could not be found",
            "SILK2058 4:6: 'Own' is a property of type 'Int' and cannot be called");

    /// <summary>Which member of the name is meant is not known after an error about them, whatever a base class lists.</summary>
    [Theory]
    [InlineData("Own()")]
    [InlineData("self.Own()")]
    [InlineData("D.Own()")]
    public void CallOfAMemberThatWasReported_BelowAClassWithAnUnknownSupertype_IsNotReported(string call)
        => AssertDiagnostics(
            $"open class A : Missing {{ let Own: Int = 1 }}\nopen class B : A() {{ func Own(n: Int) {{ }} }}\nclass D : B() {{ func F() {{ {call} }} }}\nfunc Main() {{ }}",
            "SILK2014 1:16: The type 'Missing' could not be found");

    /// <summary>An interface has the static members of the .NET interfaces that it extends.</summary>
    [Fact]
    public void StaticMemberOfAnInterfaceThatExtendsAnUnknownOne_IsNotReported()
        => AssertDiagnostics(
            "interface I : Missing { func Known() }\nfunc Main() { I.Other(); I.Other; I.Known(1) }",
            "SILK2014 1:15: The type 'Missing' could not be found");

    /// <summary>
    /// A private member of a base class is not what the name means in a nested class if the class around it inherits another.
    /// </summary>
    [Fact]
    public void PrivateMemberInAClassNestedInOneWithAnUnknownInterface_IsNotReported()
        => AssertDiagnostics(
            """
            open class B { private let P: Int = 1; private func Q() { } }
            class C : B(), Missing { class In { func F() { P(); Q(); P } } }
            func Main() { }
            """,
            "SILK2014 2:16: The type 'Missing' could not be found");

    /// <summary>What no function takes, and what no call can have yet, is reported whatever the call means.</summary>
    [Fact]
    public void CallThatNoUnknownMethodAccepts_IsReported()
        => AssertDiagnostics(
            """
            class C : System.IO.StringWriter(), Missing { func F(argument: Int) {
            self.Other(Main())
            argument(Main())
            self.NewLine() { }
            argument() { }
            } }
            func Main() { }
            """,
            "SILK2014 1:37: The type 'Missing' could not be found",
            "SILK2016 2:12: An expression of type 'Unit' does not produce a value",
            "SILK2016 3:10: An expression of type 'Unit' does not produce a value",
            "SILK2015 4:16: A trailing lambda is not yet supported by the compiler",
            "SILK2015 5:12: A trailing lambda is not yet supported by the compiler");

    /// <summary>A struct inherits the defaults of its interfaces too, whose method a call finds beside a property.</summary>
    [Theory]
    [InlineData("Size()")]
    [InlineData("self.Size()")]
    [InlineData("super.Size()")]
    [InlineData("argument()")]
    public void CallInAStructWithAnUnknownInterface_IsNotReported(string call)
        => AssertDiagnostics(
            $"interface Sized {{ var Size: Int get() = 1 }}\nstruct S : Sized, Missing {{ func F(argument: Int) {{ {call} }} }}\nfunc Main() {{ }}",
            "SILK2014 2:19: The type 'Missing' could not be found");

    /// <summary>
    /// A nested class has no object of the class around it, whose .NET members it can use only through a value
    /// or, when they are static, through the class.
    /// </summary>
    [Fact]
    public void InheritedDotNetMemberOfTheClassAround_NeedsAValueOrTheClass()
        => AssertDiagnostics(
            WithLibrary,
            """
            class V : Vehicle() {
              class In { func G() { Speed; Wheels; Describe(); Kind(); Created; Hidden; Secret(); Print(MaxWheels); Speed = 1; ToString(); Speed.Foo; Kind; Missing(); MemberwiseClone() } }
            }
            class A : Awkward(1) { class In { func G() { Maybe; Changed } } }
            abstract class B : ICountedPile, IShortReel { class In { func G() { Count; Spin(1) } } }
            class C : Crank() { class In { func G() { Turn() } } }
            func Main() { }
            """,
            "SILK2067 2:25: 'V.Speed' is not static; use it through a value of type 'V'",
            "SILK2067 2:32: 'V.Wheels' is not static; use it through a value of type 'V'",
            "SILK2067 2:40: 'V.Describe' is not static; use it through a value of type 'V'",
            "SILK2072 2:52: 'V.Kind' is static; use it through the type 'V'",
            "SILK2072 2:60: 'V.Created' is static; use it through the type 'V'",
            "SILK2067 2:69: 'V.Hidden' is not static; use it through a value of type 'V'",
            "SILK2067 2:77: 'V.Secret' is not static; use it through a value of type 'V'",
            "SILK2072 2:93: 'V.MaxWheels' is static; use it through the type 'V'",
            "SILK2067 2:105: 'V.Speed' is not static; use it through a value of type 'V'",
            "SILK2067 2:128: 'V.Speed' is not static; use it through a value of type 'V'",
            "SILK2072 2:139: 'V.Kind' is static; use it through the type 'V'",
            "SILK2002 2:145: The function 'Missing' does not exist",
            "SILK2066 2:156: 'MemberwiseClone' is protected and cannot be used here",
            "SILK2067 4:46: 'A.Maybe' is not static; use it through a value of type 'A'",
            "SILK2068 4:53: 'Awkward.Changed' needs events, which is not yet supported by the compiler",
            "SILK2067 5:69: 'B.Count' is not static; use it through a value of type 'B'",
            "SILK2067 5:76: 'B.Spin' is not static; use it through a value of type 'B'",
            "SILK2067 6:43: 'C.Turn' is not static; use it through a value of type 'C'");

    /// <summary>
    /// A <c>private</c> nested type of a base class hides nothing, and neither does a type hide an inherited method
    /// that a call fits.
    /// </summary>
    [Fact]
    public Task PrivateNestedTypeOfABaseClass_IsSkipped()
        => AssertRunsAsync(
            """
            open class B { private class T }
            class T(let Z: Int = 5)
            class C : B() { func F(t: T): Int = T().Z + t.Z
              class In { func G(): Int = T().Z } }
            open class M { func T(n: Int): Int = n }
            class N : M() { class In { func F(): Int = T().Z } 
             func K(): Int = T(4) + T().Z }
            func Main() { Print(C().F(T())); Print(C.In().G() + N().K() + N.In().F()) }
            """,
            "10\n19\n");

    /// <summary>
    /// The parameter of the base constructor that an argument fills gives the type of a member with a leading dot,
    /// also where it decides between several constructors.
    /// </summary>
    [Fact]
    public Task BaseConstructorArgument_CanBeAMemberOfTheExpectedType()
        => AssertRunsAsync(
            """
            class A : Depot(.Monday)
            class B(day: DayOfWeek) : Depot(if day == .Friday { .Saturday } else { day })
            class C : Depot(.Parse("4"))
            open class Base(let Day: DayOfWeek, let Text: String = .Empty) {
                init(number: Int) : self(.Thursday, "number $number") { }
            }
            class D : Base(.Wednesday)
            class E : Base(.Parse("7"))
            class F : Depot(1) {
                func Use(): DayOfWeek {
                    let made: Depot = .Make(5)
                    return made.Day
                }
                func Shared(): DayOfWeek {
                    let shared: Depot = .Central
                    return shared.Day
                }
            }
            func Main() {
                Print(A().Day)
                Print(B(.Friday).Day)
                Print(C().Day)
                Print(D().Day)
                Print("${E().Day} ${E().Text}")
                Print(F().Use())
                Print(F().Shared())
            }
            """,
            "Monday\nSaturday\nThursday\nWednesday\nThursday number 7\nFriday\nTuesday\n",
            WithLibrary);

    /// <summary>
    /// A subclass can use a <c>protected</c> static member of the expected type, also where it decides between overloads.
    /// Elsewhere it cannot be used.
    /// </summary>
    [Fact]
    public void ProtectedMemberOfTheExpectedType_IsUsedOnlyInSubclasses()
        => AssertDiagnostics(
            WithLibrary,
            """
            func Take(depot: Depot): Int = 1
            func Take(number: Int): Int = 2
            func Take(text: String): Int = 3
            class V : Depot(1) {
                func F() {
                    let a: Depot = .Make()
                    let b: Depot = .Build()
                    let c: Depot = .Spare
                    Take(.Build())
                    Take(.Spare)
                    Take(.Make())
                    let d: Depot = .Bay
                    let e: Depot = .Bay()
                    let f: V = .Make(1)
                    let g: V = .Central
                    let h: V = .Spare
                }
            }
            func Main() {
                let a: Depot = .Build()
                let b: Depot = .Spare
                let c: Depot = .Bay
                let d: Depot = .Bay()
                let e: Depot = .Make()
                Take(.Spare)
            }
            """,
            "SILK2064 12:25: 'Depot.Bay' is a type and cannot be used as a value",
            "SILK2009 13:25: Cannot convert type 'Bay' to 'Depot'",
            "SILK2009 14:21: Cannot convert type 'Depot' to 'V'",
            "SILK2009 15:21: Cannot convert type 'Depot' to 'V'",
            "SILK2009 16:21: Cannot convert type 'Depot' to 'V'",
            "SILK2066 20:21: 'Build' is protected and cannot be used here",
            "SILK2066 21:21: 'Spare' is protected and cannot be used here",
            "SILK2066 22:21: 'Bay' is protected and cannot be used here",
            "SILK2066 23:21: 'Bay' is protected and cannot be used here",
            "SILK2050 24:26: No argument for parameter 'number' of 'Depot.Make'",
            "SILK2055 25:5: No overload of 'Take' accepts these arguments");

    /// <summary>
    /// A class whose base class is not known may have any member, so nothing more is reported.
    /// </summary>
    [Fact]
    public void MemberOfAnExpectedTypeWithAnUnknownBaseClass_IsNotReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            class V : Unknown()
            class W : V(1)
            class X : Unknown(.Monday)
            class Y : Depot(.Nothing2)
            class Z : Depot(.Make)
            func Take(v: V): Int = 1
            func Take(n: Int): Int = 2
            func Main() {
                let a: V = .Name
                let b: V = .Name()
                let c: V = .Equals(1, 2)
                Take(.Name)
                Take(.Name())
            }
            """,
            "SILK2014 1:11: The type 'Unknown' could not be found",
            "SILK2186 2:11: Class 'V' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2014 3:11: The type 'Unknown' could not be found",
            "SILK2055 4:11: No overload of 'Depot' accepts these arguments",
            "SILK2055 5:11: No overload of 'Depot' accepts these arguments");

    /// <summary>
    /// An inherited .NET member that is used by its name alone gets the errors and warnings of one after a dot.
    /// </summary>
    [Fact]
    public void InheritedDotNetMember_ThatIsNotYetSupported_IsReportedAtItsName()
        => AssertDiagnostics(
            WithLibrary,
            """
            class A : Awkward(1) {
                func F(g: Generic, h: A.Generic) {
                    Print(Maybe)
                    Print(MaybeToo)
                    Maybe = "x"
                    Changed
                    Generic()
                }
                func AboutNull() {
                    Maybe.Length
                    Maybe += "x"
                }
            }
            class V : Vehicle() { func F() { Int.TryParse("1", &Speed); Int.TryParse("1", &Wheels) } }
            open class Open
            class Final : Open()
            func G(d: IDisposable, o: Open, f: Final) { o === d; d !== o; f === d }
            func Main() { }
            """,
            "SILK2015 2:15: A generic type is not yet supported by the compiler",
            "SILK2015 2:27: A generic type is not yet supported by the compiler",
            "SILK2068 6:9: 'Awkward.Changed' needs events, which is not yet supported by the compiler",
            "SILK2068 7:9: 'Awkward.Generic' needs generic types, which is not yet supported by the compiler",
            "SILK2351 10:15: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy",
            "SILK2020 11:15: Operator '+=' cannot be applied to operands of type 'String?' and 'String'",
            "SILK2093 14:53: '&' needs a variable, and a property is not one",
            "SILK2020 17:65: Operator '===' cannot be applied to operands of type 'Final' and 'IDisposable'");

    /// <summary>
    /// The base class and its constructor are used in the header, and an obsolete one is reported there.
    /// </summary>
    [Fact]
    public void ObsoleteBaseClassOrConstructor_IsAWarning()
        => AssertDiagnostics(
            WithLibrary,
            "class A : Awkward()\nclass B : Awkward.Old.Inner()\nfunc Main() { Missing() }",
            "SILK2076 1:11: 'Awkward' is obsolete: Pass a number.",
            "SILK2076 2:19: 'Old' is obsolete: Use another one.",
            "SILK2002 3:15: The function 'Missing' does not exist");

    /// <summary>
    /// What a class inherits from a .NET class is checked like its own members.
    /// </summary>
    [Fact]
    public void WrongUseOfAnInheritedDotNetMember_IsAnError()
        => AssertDiagnostics(
            WithLibrary,
            """
            class Car(let Late: Int) : Vehicle("car") {
                let First: Int
                init { Name = "x"; Speed = "x"; Describe(); First = 1; Target; Wheels(); Missing; Describe(1, 2) }
                func F() { Name = "x"; MaxWheels = 1 }
            }
            class Default(let N: Int = Wheels) : Vehicle(Name)
            func Main() { Car(1).Missing; Car(1).Kind(); Car.Speed }
            """,
            "SILK2085 3:12: Cannot assign to 'Vehicle.Name' because it has no setter",
            "SILK2009 3:32: Cannot convert type 'String' to 'Int'",
            "SILK2086 3:60: Cannot read 'Vehicle.Target' because it has no getter",
            "SILK2058 3:68: 'Wheels' is a field of type 'Int' and cannot be called",
            "SILK2001 3:78: The name 'Missing' does not exist in the current context",
            "SILK2055 3:87: No overload of 'Vehicle.Describe' accepts these arguments",
            "SILK2085 4:16: Cannot assign to 'Vehicle.Name' because it has no setter",
            "SILK2085 4:28: Cannot assign to 'Vehicle.MaxWheels' because it is a constant",
            "SILK2120 6:28: The default value of constructor parameter 'N' cannot use 'self'",
            "SILK2191 6:46: 'Name' cannot be used in the arguments of the base constructor, which run before the object exists",
            "SILK2065 7:22: The type 'Car' has no member named 'Missing'",
            "SILK2072 7:38: 'Car.Kind' is static; use it through the type 'Car'",
            "SILK2067 7:50: 'Car.Speed' is not static; use it through a value of type 'Car'");

    /// <summary>
    /// A class has the indexers, the operators and the text of the .NET class that it extends. The operators
    /// come with a later feature.
    /// </summary>
    [Fact]
    public async Task DotNetBaseClass_GivesItsIndexersAndItsText()
    {
        await AssertRunsAsync(
            """
            class Cells : Grid() { func Set(n: Int): Int { self[0, 1] = n; self[0, 1] += 1; return self[0, 1] } }
            class Shown : Formatted()
            class Named : FormattedLabel()
            class Quiet : Silent()
            func Main() {
                let cells = Cells()
                Print(cells.Set(4))
                cells[1, 0]++
                Print("${cells[1, 0]} ${cells[true]}")
                Print(Shown())
                Print("${Shown()} ${Named()}")
                let label: Label = Named()
                Print(label)
                Print("[" + Quiet() + "]")
            }
            """,
            """
            set 0,1 = 4
            get 0,1
            set 0,1 = 2
            get 0,1
            1
            get 1,0
            set 1,0 = 11
            get 1,0
            10 250
            format none, culture ''
            format none, culture '' formatted label
            formatted label
            []

            """,
            WithLibrary);
        AssertDiagnostics(
            WithLibrary,
            "class S : Sum() { func F() { self + self; -self; self + 1 } }\nclass R : RequiringBox()\nclass T : RequiringBox(\"t\")\nfunc Main() { S()[0] }",
            "SILK2015 1:35: An operator of a .NET type is not yet supported by the compiler",
            "SILK2015 1:43: An operator of a .NET type is not yet supported by the compiler",
            "SILK2020 1:55: Operator '+' cannot be applied to operands of type 'S' and 'Int'",
            "SILK2075 2:11: Cannot create 'RequiringBox' because it has 'required' members",
            "SILK2090 4:18: A value of type 'S' cannot be indexed");
    }
}
