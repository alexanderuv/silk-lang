using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Interfaces of the program and the classes that implement them (rules 4.7.1, 4.9 to 4.10.3).
/// </summary>
public sealed class InterfaceTests
{
    /// <summary>
    /// A call through an interface runs the member of the object's own class. One member can implement those of two
    /// interfaces.
    /// </summary>
    [Fact]
    public Task CallThroughAnInterface_RunsTheMemberOfTheClass()
        => AssertRunsAsync(
            """
            interface Shape { func Area(): Double; func Name(): String }
            interface Named { func Name(): String }
            class Square(let Side: Double) : Shape, Named {
                override func Area(): Double = Side * Side
                override func Name(): String = "square"
            }
            func Main() {
                let square = Square(2.0)
                let shape: Shape = square
                let named: Named = square
                Print("${shape.Name()} ${shape.Area()} ${named.Name()} ${square.Name()}")
            }
            """,
            "square 4 square square\n");

    /// <summary>
    /// An object is the same object after a conversion to an interface: in an initializer, an assignment, an argument, a return
    /// value, a default value and a property value.
    /// </summary>
    [Fact]
    public Task ObjectConvertedToAnInterface_StaysTheSame()
        => AssertRunsAsync(
            """
            interface Named { let Name: String }
            class Cat(override let Name: String) : Named
            class Box(var Item: Named) { let Kept: Named = Item }
            func Same(a: Named, b: Named): Bool = a === b
            func Return(cat: Cat): Named = cat
            func NameOf(named: Named = Cat("default")): String = named.Name
            func Main() {
                let cat = Cat("Tom")
                let first: Named = cat
                var second: Named = Cat("other")
                Print(Same(first, second))
                second = cat
                let box = Box(Cat("boxed"))
                let kept = box.Kept
                box.Item = cat
                Print("${first === second} ${Same(cat, first)} ${Return(cat) === cat} ${box.Item === cat} ${kept === cat}")
                Print("${NameOf()} ${NameOf(cat)} ${kept.Name}")
                let chosen: Named = if NameOf() == "" { cat } else { Cat("chosen") }
                Print(chosen.Name)
            }
            """,
            "false\ntrue true true true false\ndefault Tom boxed\nchosen\n");

    /// <summary>
    /// A value of an interface has the members of <c>Any</c>, and its text is that of the object.
    /// </summary>
    [Fact]
    public Task ValueOfAnInterface_HasTheMembersOfAny()
        => AssertRunsAsync(
            """
            interface Shape
            class Square : Shape { override func ToString(): String = "a square" }
            class Circle : Shape
            func Main() {
                let square = Square()
                let shape: Shape = square
                let circle: Shape = Circle()
                Print(shape)
                Print("$shape, $circle, ${shape.ToString()}, ${circle.GetType()}")
                Print("${shape.GetHashCode() == square.GetHashCode()} ${shape == circle} ${shape == square}")
            }
            """,
            "a square\na square, Circle, a square, Circle\ntrue false true\n");

    /// <summary>
    /// Every form of a property can implement one of an interface, and an assignment through the interface runs the setter.
    /// </summary>
    [Fact]
    public Task Property_ImplementsOneOfAnInterface()
        => AssertRunsAsync(
            """
            interface Labelled { let Label: String }
            interface Counted { var Count: Int }
            class A(override let Label: String, override var Count: Int) : Labelled, Counted
            class B : Labelled, Counted {
                override let Label: String = "stored let"
                override var Count: Int = 1
                    get() = field
                    set(value) { field = value * 10 }
            }
            class C : Labelled, Counted {
                override var Label: String = "stored var"
                    private set
                var Total: Int = 0
                override var Count: Int
                    get() = Total
                    set(value) { Label = "set $value"; Total = value }
            }
            class D : Labelled { override var Label: String get() = "computed" }
            func Show(labelled: Labelled, counted: Counted) {
                counted.Count += 2
                Print("${labelled.Label} ${counted.Count}")
            }
            func Main() {
                let a = A("parameter", 1)
                let b = B()
                let c = C()
                Show(a, a)
                Show(b, b)
                Show(c, c)
                let d: Labelled = D()
                Print(d.Label)
            }
            """,
            "parameter 3\nstored let 30\nset 2 2\ncomputed\n");

    /// <summary>
    /// A member that the class inherits implements one of an interface, whether it is <c>open</c> or not, and also one of a .NET
    /// class.
    /// </summary>
    [Fact]
    public Task InheritedMember_ImplementsOneOfAnInterface()
        => AssertRunsAsync(
            """
            interface Reader { func Read(): Any; let Name: Any; var Count: Int }
            open class Plain { func Read(): String = "plain"; let Name = "p"; var Count: Int = 1 }
            class FromPlain : Plain(), Reader
            open class Open { open func Read(): Any = "open"; open let Name: Any = "o"; open var Count: Int = 2 }
            open class FromOpen : Open(), Reader
            class Further : FromOpen() { override func Read(): String = "further" }
            interface Failure { let Message: String; func GetBaseException(): Exception }
            class Problem : Exception("boom"), Failure
            func Show(reader: Reader) {
                reader.Count += 1
                Print("${reader.Read()} ${reader.Name} ${reader.Count}")
            }
            func Main() {
                Show(FromPlain())
                Show(FromOpen())
                Show(Further())
                let failure: Failure = Problem()
                Print("${failure.Message} ${failure.GetBaseException() === failure}")
            }
            """,
            "plain p 2\nopen o 3\nfurther o 3\nboom true\n");

    /// <summary>
    /// The methods of an abstract class can call the interface members that it leaves to its subclasses.
    /// </summary>
    [Fact]
    public Task AbstractClass_CallsTheMembersThatItLeavesOut()
        => AssertRunsAsync(
            """
            interface Shape { func Area(): Int; let Name: String; var Scale: Int }
            abstract class Base : Shape {
                func Describe(): String { Scale *= 2; return "$Name ${Area()} ${self.Area() * self.Scale}" }
            }
            abstract class Middle : Base() { override func Area(): Int = 3 }
            class Leaf(override let Name: String) : Middle() { override var Scale: Int = 5 }
            func Main() {
                Print(Leaf("leaf").Describe())
                let base: Base = Leaf("base")
                Print("${base.Area()} ${base.Name}")
                let shape: Shape = base
                Print("${shape.Area()} ${shape.Name} ${shape.Scale}")
            }
            """,
            "leaf 3 30\n3 base\n3 base 5\n");

    /// <summary>
    /// One member with a more specific type implements those of two interfaces with different types, and a value of an interface
    /// that extends both has the more specific one.
    /// </summary>
    [Fact]
    public Task MemberWithAMoreSpecificType_ImplementsSeveral()
        => AssertRunsAsync(
            """
            interface A { func Make(): Any; let Item: Any; func Self(): A }
            interface B { func Make(): String; let Item: String; func Self(): B }
            interface Both : A, B
            class C : A, B {
                override func Make(): String = "made"
                override let Item: String = "item"
                override func Self(): C = self
            }
            class D : Both {
                override func Make(): String = "D made"
                override let Item: String = "D item"
                override func Self(): D = self
            }
            func Show(a: A, b: B) {
                Print("${a.Make()} ${b.Make()} ${a.Item} ${b.Item} ${a.Self() === b.Self()}")
            }
            func Main() {
                let c = C()
                Show(c, c)
                let both: Both = D()
                Show(both, both)
                Print("${both.Make().Length} ${both.Item.Length}")
            }
            """,
            "made made item item true\nD made D made D item D item true\n6 6\n");

    /// <summary>
    /// The implementer of an interface that extends two others supplies the members of all three, and its objects convert to each.
    /// </summary>
    [Fact]
    public Task InterfaceThatExtendsOthers_HasAllTheirMembers()
        => AssertRunsAsync(
            """
            interface Top { func T(count: Int): Int }
            interface Left : Top { func L(): String }
            interface Right : Top { let R: Int; func T(text: String): Int }
            interface All : Left, Right { func Own(): String }
            class Impl : All {
                override func T(n: Int): Int = n
                override func T(s: String): Int = s.Length
                override func L(): String = "left"
                override let R: Int = 7
                override func Own(): String = "own"
            }
            func UseTop(top: Top): Int = top.T(count: 1)
            func Main() {
                let all: All = Impl()
                Print("${all.T(count: 2)} ${all.T(text: "abc")} ${all.L()} ${all.R} ${all.Own()} ${UseTop(all)}")
                let right: Right = all
                let left: Left = all
                Print("${right.T("four")} ${left.L()} ${right === all}")
            }
            """,
            "2 3 left 7 own 1\n4 left true\n");

    /// <summary>
    /// An override further down is the one that a call through the interface runs, whichever class lists the interface.
    /// </summary>
    [Fact]
    public Task OverrideInASubclass_IsCalledThroughTheInterface()
        => AssertRunsAsync(
            """
            interface Speaker { func Speak(): Any; let Volume: Any }
            open class Animal : Speaker { override func Speak(): Any = "..."; override let Volume: Any = 0 }
            open class Dog : Animal() { override func Speak(): String = "Woof"; override let Volume: String = "loud" }
            class Puppy : Dog() { override func Speak(): String = "Yip" }
            class Loud : Dog(), Speaker
            interface Named { let Name: String }
            open class Titled { let Name: String = "title" }
            open class WithMethod : Titled() { open func get_Name(): String = "method" }
            class Mixed : WithMethod(), Named
            func Show(speaker: Speaker) { Print("${speaker.Speak()} ${speaker.Volume}") }
            func Main() {
                Show(Animal()); Show(Dog()); Show(Puppy()); Show(Loud())
                let named: Named = Mixed()
                Print(named.Name)
            }
            """,
            "... 0\nWoof loud\nYip loud\nWoof loud\ntitle\n");

    /// <summary>
    /// An interface can be nested in a class, also in the one that implements it, and one of the same name can be further out.
    /// </summary>
    [Fact]
    public Task NestedInterface_IsImplemented()
        => AssertRunsAsync(
            """
            interface Part { func F(): Any }
            class Outer {
                interface Part { func F(): Any }
                private interface Hidden { func H(): Int }
                class Both : Part, Hidden { override func F(): String = "inner"; override func H(): Int = 1 }
                func Run(): Int { let hidden: Hidden = Both(); return hidden.H() }
            }
            class Two : Part, Outer.Part { override func F(): String = "two" }
            class Holder : Holder.Item { interface Item { func I(): String }
                override func I(): String = "holder" }
            func Main() {
                let inner: Outer.Part = Outer.Both()
                let two = Two()
                let first: Part = two
                let second: Outer.Part = two
                let item: Holder.Item = Holder()
                Print("${inner.F()} ${Outer().Run()} ${first.F()} ${second.F()} ${item.I()}")
            }
            """,
            "inner 1 two two holder\n");

    /// <summary>
    /// A call of a class tries its own methods and those of its base classes first. An argument that is left out takes the default
    /// of the class, which the interface does not have.
    /// </summary>
    [Fact]
    public Task CallOfAnImplementation_UsesTheDeclarationOfTheClass()
        => AssertRunsAsync(
            """
            interface Writer { func Write(text: String, times: Int) }
            open class Base { func Write(content: String, count: Int = 2) { Print("$content x$count") } }
            class Printer : Base(), Writer
            func Main() {
                let printer = Printer()
                printer.Write("a")
                printer.Write(count: 3, content: "b")
                let writer: Writer = printer
                writer.Write(times: 4, text: "c")
            }
            """,
            "a x2\nb x3\nc x4\n");

    /// <summary>
    /// The branches of a conditional can be objects of different classes when the interface that both have is expected.
    /// </summary>
    [Fact]
    public Task ConditionalOfAnInterfaceType_HasBranchesOfDifferentClasses()
        => AssertRunsAsync(
            """
            interface Named { let Name: String }
            class Cat(override let Name: String) : Named
            class Dog(override let Name: String) : Named
            func Choose(isCat: Bool): Named = isCat ? Cat("cat") : Dog("dog")
            func ChooseAgain(isCat: Bool): Named = if isCat { Cat("cat 2") } else { Dog("dog 2") }
            func Main() {
                Print("${Choose(true).Name} ${Choose(false).Name} ${ChooseAgain(true).Name} ${ChooseAgain(false).Name}")
            }
            """,
            "cat dog cat 2 dog 2\n");

    /// <summary>
    /// A call on <c>super</c> runs the member of the base class, whether the class or its base class implements the
    /// interface, while one through the interface runs that of the object's class.
    /// </summary>
    [Fact]
    public Task SuperInAnImplementation_RunsTheMemberOfTheBaseClass()
        => AssertRunsAsync(
            """
            interface Shape { func Area(): Int; var Scale: Int; let Name: String }
            interface Named { let Name: String }
            open class Plain {
                func Area(): Int = 7
                var Scale: Int = 1
                let Name: String = "plain"
            }
            class Wrapped : Plain(), Shape, Named {
                func Twice(): Int = super.Area() * 2 + super<Plain>.Scale
            }
            open class Square(let Side: Int) : Shape {
                override func Area(): Int = Side * Side
                override var Scale: Int = 1
                override let Name: String = "square"
            }
            class Tall : Shape, Square(3), Named {
                override func Area(): Int = super.Area() * 10 + super<Square>.Area()
                override var Scale: Int
                    get() = super.Scale + 100
                    set(value) { super.Scale = value * 2 }
                override var Name: String get() = "tall " + super.Name
                func Both(shape: Shape): String = "${shape.Area()} ${super.Area()}"
            }
            func Main() {
                let wrapped = Wrapped()
                let shape: Shape = wrapped
                shape.Scale = 5
                Print("${wrapped.Twice()} ${shape.Area()} ${shape.Name}")
                let tall = Tall()
                let tallShape: Shape = tall
                let named: Named = tall
                tallShape.Scale = 4
                Print("${tallShape.Area()} ${tallShape.Scale} ${named.Name} ${tall.Both(tall)}")
            }
            """,
            "19 7 plain\n99 108 tall square 99 9\n");

    /// <summary>
    /// An override with the <c>internal</c> or <c>protected</c> setter of its base class implements an interface property
    /// that has only a getter, and the setter runs through the base class.
    /// </summary>
    [Fact]
    public Task OverrideWithALessVisibleSetter_ImplementsAPropertyWithoutASetter()
        => AssertRunsAsync(
            """
            interface Counted { let Count: Int; let Limit: Int }
            open class Counter {
                open var Count: Int = 0
                    internal set
                open var Limit: Int = 1
                    protected set
                func Raise() { Count += 1; Limit = 9 }
            }
            class Doubled : Counter(), Counted {
                override var Count: Int = 0
                    internal set
                override var Limit: Int = 2
            }
            func Main() {
                let doubled = Doubled()
                doubled.Raise()
                doubled.Count += 1
                let counted: Counted = doubled
                Print("${counted.Count} ${counted.Limit}")
            }
            """,
            "2 9\n");

    /// <summary>
    /// An interface can extend two whose members no one member implements, and a value of it converts to each. The two
    /// members that a use cannot tell apart run through the interface that the value is converted to.
    /// </summary>
    [Fact]
    public Task InterfaceWithTwoMembersOfOneName_GivesTheOneThatIsMeant()
        => AssertRunsAsync(
            """
            interface Named { let Name: String }
            interface Aged { let Age: Int }
            class Person(override let Name: String, override let Age: Int) : Named, Aged
            interface NameSource { func Get(): Named; let Current: Named }
            interface AgeSource { func Get(): Aged; let Current: Aged }
            interface Source : NameSource, AgeSource
            class People : Source {
                override func Get(): Person = Person("Ann", 40)
                override let Current: Person = Person("Bob", 50)
            }

            interface Counter { func Count(): Int; func Next(): Int }
            interface Counted { let Count: String; func Next(): String }
            interface Both : Counter, Counted
            func Describe(both: Both): String {
                let counter: Counter = both
                let counted: Counted = both
                return "${both.Count()} ${both.Count} ${counter.Next()} ${counted.Next()}"
            }

            func Main() {
                let source: Source = People()
                let names: NameSource = source
                let ages: AgeSource = source
                Print("${names.Get().Name} ${ages.Get().Age} ${names.Current.Name} ${ages.Current.Age}")
            }
            """,
            "Ann 40 Bob 50\n");

    /// <summary>
    /// A class that lists a base class and interfaces, in any order, can have only <c>init(...)</c> constructors.
    /// </summary>
    [Fact]
    public Task ClassWithInitConstructors_CallsTheBaseClassAndImplementsItsInterfaces()
        => AssertRunsAsync(
            """
            interface Named { let Name: String; func Describe(): String }
            open class Animal(let Legs: Int) { init() : self(4) { } }
            class Dog : Named, Animal {
                override let Name: String
                init(name: String, legs: Int) : super(legs) { Name = name }
                init(name: String) : super(5) { Name = name }
                init() : self("Rex") { }
                override func Describe(): String = "$Name has $Legs legs"
            }
            class Cat : Animal, Named {
                override let Name: String = "Tom"
                init(isLoud: Bool) { Print(isLoud) }
                override func Describe(): String = "$Name has $Legs legs"
            }
            func Tell(named: Named) { Print(named.Describe()) }
            func Main() {
                Tell(Dog("Ann", 3))
                Tell(Dog())
                Tell(Cat(true))
            }
            """,
            "Ann has 3 legs\nRex has 5 legs\ntrue\nTom has 4 legs\n");

    /// <summary>
    /// A property of an interface can have the name of its own type or of another one (rule 6.26.3).
    /// </summary>
    [Fact]
    public Task PropertyWithTheNameOfAType_IsUsedBesideTheType()
        => AssertRunsAsync(
            """
            interface HasDay { var DayOfWeek: System.DayOfWeek; let Random: Int }
            interface Event : HasDay { func Name(): String }
            abstract class Base : Event {
                func IsMonday(): Bool = DayOfWeek == DayOfWeek.Monday
                func Move() { DayOfWeek = DayOfWeek.Friday }
                func Number(): String = Random.ToString()
            }
            class Meeting(override var DayOfWeek: System.DayOfWeek, override let Random: Int) : Base() {
                override func Name(): String {
                    let random: Random = Random()
                    return "$DayOfWeek ${random.Next(1)}"
                }
            }
            func Main() {
                let meeting = Meeting(DayOfWeek.Monday, 4)
                Print(meeting.IsMonday())
                meeting.Move()
                Print(meeting.Name())
                Print(meeting.Number())
                let event: Event = meeting
                event.DayOfWeek = DayOfWeek.Sunday
                Print(event.DayOfWeek)
            }
            """,
            "true\nFriday 0\n4\nSunday\n");

    /// <summary>
    /// A method that several interfaces declare is one method, whose parameters a call names as any of them does, in
    /// whatever order they are listed (rule 4.17.6).
    /// </summary>
    [Theory]
    [InlineData("A, B")]
    [InlineData("B, A")]
    public Task MethodOfSeveralInterfaces_IsCalledWithTheParameterNamesOfEach(string interfaces)
        => AssertRunsAsync(
            $$"""
            interface A { func F(x: Int, by: Int): Int }
            interface B { func F(y: Int, times: Int): Int }
            interface C : {{interfaces}}
            abstract class Partial : {{interfaces}} { func Calls(): String = "${F(by: 2, x: 1)} ${self.F(times: 2, y: 1)}" }
            class K : Partial(), C { override func F(n: Int, m: Int): Int = n * 10 + m }
            func Main() {
                let c: C = K()
                let yes = true
                Print("${c.F(x: 1, by: 2)} ${c.F(y: 3, times: 4)} ${c.F(times: 6, y: 5)} ${c.F(7, times: 8)}")
                Print("${c.F(times: yes ? 1 : 2, y: 9)} ${K().Calls()}")
            }
            """,
            "12 34 56 78\n91 12 12\n");

    /// <summary>
    /// A call that names a parameter is one of the first declaration that has the name and whose type fits all the others, which
    /// shows where a class implements each explicitly (rules 4.10.6 and 4.17.6).
    /// </summary>
    [Fact]
    public Task ParameterName_ChoosesTheDeclarationThatHasIt()
        => AssertRunsAsync(
            """
            open class Animal(let Name: String)
            class Dog(name: String) : Animal(name) { func Bark(): String = "$Name!" }
            interface General { func F(p: Int): Animal }
            interface First { func F(x: Int): Dog }
            interface Second { func F(y: Int): Dog }
            interface Third { func F(y: Int): Dog }
            interface All : General, First, Second, Third
            class K : All {
                override func General.F(n: Int): Animal = Animal("general")
                override func First.F(n: Int): Dog = Dog("first")
                override func Second.F(n: Int): Dog = Dog("second")
                override func Third.F(n: Int): Dog = Dog("third")
            }
            func Main() {
                let all: All = K()
                Print("${all.F(1).Bark()} ${all.F(x: 1).Bark()} ${all.F(y: 1).Bark()} ${all.F(p: 1).Bark()}")
            }
            """,
            "first! first! second! first!\n");

    /// <summary>
    /// The names also choose between two overrides that share a default value and a declaration without one. An omitted argument
    /// has the default value whichever names the call uses (rules 4.9.3 and 4.17.6).
    /// </summary>
    [Fact]
    public Task ParameterName_ChoosesBesideDeclarationsWithADefaultValue()
        => AssertRunsAsync(
            """
            interface Top { func F(a: Int, b: Int = 7): String }
            interface Left : Top { override func F(c: Int, d: Int): String }
            interface Right : Top { override func F(e: Int, f: Int): String }
            interface Other { func F(g: Int, h: Int): String }
            interface All : Left, Right, Other
            class K : All {
                override func Top.F(n: Int, m: Int): String = "top $n $m"
                override func Other.F(n: Int, m: Int): String = "other $n $m"
            }
            func Main() {
                let all: All = K()
                Print("${all.F(1)}, ${all.F(c: 1)}, ${all.F(e: 1)}, ${all.F(g: 1)}")
                Print("${all.F(1, 2)}, ${all.F(d: 1, c: 2)}, ${all.F(f: 1, e: 2)}, ${all.F(h: 1, g: 2)}")
            }
            """,
            "top 1 7, top 1 7, top 1 7, top 1 7\ntop 1 2, top 2 1, top 2 1, other 2 1\n");

    /// <summary>
    /// A call that gives every argument is one of the first declaration that has the names, also when that one has default values
    /// that the others lack (rule 4.17.6).
    /// </summary>
    [Theory]
    [InlineData("Dog")]
    [InlineData("Animal")]
    public Task ParameterName_ChoosesADeclarationWithADefaultValue(string typeOfLast)
        => AssertRunsAsync(
            $$"""
            open class Animal(let Name: String)
            class Dog(name: String) : Animal(name)
            interface X { func F(x: Int, n: Int): Dog }
            interface Y { func F(y: Int, n: Int = 5): Dog }
            interface Z { func F(y: Int, n: Int): {{typeOfLast}} }
            interface All : X, Y, Z
            class K : All {
                override func X.F(a: Int, b: Int): Dog = Dog("x $a $b")
                override func Y.F(a: Int, b: Int): Dog = Dog("y $a $b")
                override func Z.F(a: Int, b: Int): {{typeOfLast}} = {{typeOfLast}}("z $a $b")
            }
            func Main() {
                let all: All = K()
                Print("${all.F(1, 2).Name}, ${all.F(y: 1, n: 2).Name}, ${all.F(n: 1, y: 2).Name}")
                Print("${all.F(1).Name}, ${all.F(y: 1).Name}, ${all.F(x: 1).Name}")
            }
            """,
            "x 1 2, y 1 2, y 2 1\ny 1 5, y 1 5, y 1 5\n");

    /// <summary>
    /// A call has the most specific type of the method also when another declaration gives the default value that it uses
    /// (rules 4.9.1, 4.9.3 and 4.17.6).
    /// </summary>
    [Theory]
    [InlineData("A, B, C")]
    [InlineData("C, B, A")]
    public Task DefaultValueOfALessSpecificDeclaration_KeepsTheType(string interfaces)
        => AssertRunsAsync(
            $$"""
            open class Animal(let Name: String)
            class Dog(name: String) : Animal(name) { func Bark(): String = "$Name!" }
            interface A { func F(x: Int, y: Int = x + 1): Animal }
            interface B { func F(a: Int, b: Int): Dog }
            interface C { func F(p: Int, q: Int): Animal }
            interface All : {{interfaces}}
            abstract class Partial : All { func Calls(): String = "${F(3).Bark()} ${self.F(a: 4).Bark()}" }
            class K : Partial(), All {
                override func A.F(n: Int, m: Int): Animal = Animal("a $n $m")
                override func B.F(n: Int, m: Int): Dog = Dog("b $n $m")
                override func C.F(n: Int, m: Int): Animal = Animal("c $n $m")
            }
            func Main() {
                let all: All = K()
                Print("${all.F(1).Bark()} ${all.F(x: 1).Bark()} ${all.F(a: 1).Bark()} ${all.F(p: 1).Bark()} ${all.F(1, 2).Bark()}")
                Print(K().Calls())
            }
            """,
            "b 1 2! b 1 2! b 1 2! b 1 2! b 1 2!\nb 3 4! b 4 5!\n");
}
