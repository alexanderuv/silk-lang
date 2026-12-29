using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Interface members with a body, which implementers inherit, and the default values of interface methods (rules 4.9.3 and
/// 4.10.1 to 4.11).
/// </summary>
public sealed class DefaultMemberTests
{
    /// <summary>
    /// A default runs for a call on the object, by its name alone in the class and through the interface, and calls the
    /// members of the object. After an override all three run the override.
    /// </summary>
    [Fact]
    public Task Default_IsInheritedAndOverridden()
        => AssertRunsAsync(
            """
            interface Greeter {
                let Name: String
                func Greet(): String = "Hello, ${Name}${Mark()}"
                func Mark() = "!"
            }
            class Plain(override let Name: String) : Greeter {
                func Twice(): String = Greet() + " " + self.Greet()
            }
            class Loud(override let Name: String) : Greeter {
                override func Mark() = "!!!"
            }
            class Rude(override let Name: String) : Greeter {
                override func Greet(): String = "Go away, $Name"
                func Twice(): String = Greet() + " " + self.Greet()
            }
            func Main() {
                let plain = Plain("Ann")
                let rude = Rude("Bob")
                let greeters: Greeter = rude
                Print(plain.Greet())
                Print(plain.Twice())
                Print((Through(plain)))
                Print(Through(Loud("Cy")))
                Print("${rude.Greet()}, ${rude.Twice()}, ${greeters.Greet()}")
            }
            func Through(greeter: Greeter): String = greeter.Greet()
            """,
            """
            Hello, Ann!
            Hello, Ann! Hello, Ann!
            Hello, Ann!
            Hello, Cy!!!
            Go away, Bob, Go away, Bob Go away, Bob, Go away, Bob

            """);

    /// <summary>
    /// A computed property with accessor bodies is a default one. Its accessors and the methods can use every other member of
    /// the interface, and assign the ones with a setter.
    /// </summary>
    [Fact]
    public Task DefaultProperty_IsInheritedAndOverridden()
        => AssertRunsAsync(
            """
            interface Meter {
                var Raw: Int
                var Level: Int
                    get() = Raw * 10
                    set(value) { Raw = value / 10 }
                var Label: String get() = "<$Level>"
                func Bump() { Level += 10; self.Raw++ }
                func Copy(into: Meter) { into.Take(self) }
                func Take(other: Meter) { Raw = other.Raw }
            }
            class Plain : Meter { override var Raw: Int = 1 }
            class Fixed : Meter {
                override var Raw: Int = 1
                override var Level: Int = 5
                override let Label: String = "fixed"
            }
            func Main() {
                let plain = Plain()
                plain.Level = 40
                plain.Bump()
                Print("${plain.Level} ${plain.Raw} ${plain.Label}")
                let fixed: Meter = Fixed()
                fixed.Bump()
                plain.Copy(fixed)
                Print("${fixed.Level} ${fixed.Raw} ${fixed.Label}")
            }
            """,
            """
            60 6 <60>
            15 6 fixed

            """);

    /// <summary>
    /// Only the members of the interface use its <c>private</c> ones, on any object. A class or an interface that has the
    /// interface can declare its own members of the same names.
    /// </summary>
    [Fact]
    public Task PrivateMember_IsCalledByTheInterfaceAlone()
        => AssertRunsAsync(
            """
            interface Log {
                private var Prefix: String get() = "log" set(value) { Print("prefix $value") }
                private func Line(text: String, mark: String = Prefix + ":"): String = "$mark $text"
                func Write(text: String) {
                    Prefix = "new"
                    Print(Line(text) + self.Line("again", mark: "-"))
                }
                func Read(other: Log): String = other.Line(other.Prefix)
            }
            interface Named : Log { func Line(text: String): String = "named $text" }
            class Own : Log {
                let Prefix: Int = 3
                func Line(text: String): String = "own $text"
            }
            class Both : Named
            func Main() {
                let own = Own()
                own.Write("a")
                Print(own.Read(Both()))
                Print(own.Line("b") + own.Prefix)
                Print(Both().Line("c"))
            }
            """,
            """
            prefix new
            log: a- again
            log: log
            own b3
            named c

            """);

    /// <summary>
    /// An interface that overrides an inherited member replaces it for calls through every interface. Without a body the
    /// member is abstract again.
    /// </summary>
    [Fact]
    public Task OverrideInAnInterface_ReplacesTheDefault()
        => AssertRunsAsync(
            """
            interface Top { func F(): String = "top"; var P: Int get() = 1 }
            interface Middle : Top {
                override func F(): String = "middle" + P
                override var P: Int
                    get() = 2
                    set(value) { Print("set $value") }
            }
            interface Bottom : Middle { override func F(): String }
            class Uses : Middle { func Own(): String = F() + self.F() }
            class Implements : Bottom { override func F(): String = "class" }
            class Stores : Middle { override var P: Int = 5 }
            open class Inherits : Top
            class Lists : Inherits(), Middle
            func Show(top: Top) { Print("${top.F()} ${top.P}") }
            func Main() {
                let uses = Uses()
                Print(uses.F() + " " + uses.Own())
                uses.P = 3
                Show(uses)
                Show(Implements())
                let bottom: Bottom = Implements()
                bottom.P += 4
                Print(bottom.F())
                let stores: Middle = Stores()
                stores.P++
                Show(stores)
                Show(Lists())
                Show(Inherits())
                Print(Lists().F())
            }
            """,
            """
            middle2 middle2middle2
            set 3
            middle2 2
            class 2
            set 6
            class
            middle6 6
            middle2 2
            top 1
            middle2

            """);

    /// <summary>
    /// The override can have a more specific type. Code that uses the object as the interface that overrides gets that type.
    /// </summary>
    [Fact]
    public Task OverrideInAnInterface_CanHaveAMoreSpecificType()
        => AssertRunsAsync(
            """
            interface Animal { func Sound() = "?" }
            class Cat : Animal {
                override func Sound() = "meow"
                func Purr() = "purr"
            }
            interface Shelter {
                func Take(count: Int = 1): Animal
                func Best(): Animal = Take()
                var Last: Animal get() = Take(9)
            }
            interface CatShelter : Shelter {
                override func Take(count: Int): Cat
                override func Best(): Cat = Take(2)
                override var Last: Cat get() = Take(3)
            }
            class House : CatShelter {
                override func Take(count: Int): Cat { Print(count); return Cat() }
                func Purrs(): String = Best().Purr() + super.Best().Purr() + super<CatShelter>.Last.Purr()
            }
            func Main() {
                let house = House()
                let cats: CatShelter = house
                let shelter: Shelter = house
                Print(house.Purrs())
                Print(cats.Take().Purr() + cats.Best().Purr() + cats.Last.Purr())
                Print(shelter.Take().Sound() + shelter.Best().Sound() + shelter.Last.Sound())
            }
            """,
            """
            2
            2
            3
            purrpurrpurr
            1
            2
            3
            purrpurrpurr
            1
            2
            3
            meowmeowmeow

            """);

    /// <summary>
    /// The example of rule 4.11: a class with two defaults for a member overrides it, and can call each on <c>super</c>.
    /// </summary>
    [Fact]
    public Task ClassWithTwoDefaults_ChoosesInItsOverride()
        => AssertRunsAsync(
            """
            interface A { func Test(): String = "A"; var P: Int get() = 1 }
            interface B { func Test(): String = "B"; var P: Int get() = 2 }
            class C : A, B {
                override func Test(): String = super<A>.Test() + super<B>.Test()
                override var P: Int get() = super<B>.P * 10 + super<A>.P
            }
            interface Both : B, A {
                override func Test(): String = "both"
                override var P: Int get() = 3
            }
            class D : Both
            func Show(a: A, b: B) { Print("${a.Test()} ${b.Test()} ${a.P} ${b.P}") }
            func Main() {
                Print(C().Test())
                Show(C(), C())
                Show(D(), D())
            }
            """,
            """
            AB
            AB AB 21 21
            both both 3 3

            """);

    /// <summary>
    /// In a diamond, a default wins over the one that it overrides, on whatever side it is, and what neither side overrides
    /// is one member (rule 4.11).
    /// </summary>
    [Fact]
    public Task Diamond_TakesTheDefaultThatOverridesTheOther()
        => AssertRunsAsync(
            """
            interface Top { func Name(): String = "top"; func Place(): String = "top"; func Side(): String = "top" }
            interface Left : Top { override func Name(): String = "left"; override func Side(): String = "left" }
            interface Right : Top { override func Side(): String = "right" }
            class LeftFirst : Left, Right { override func Side(): String = super<Left>.Side() + super<Right>.Side() }
            class RightFirst : Right, Left { override func Side(): String = super<Right>.Name() }
            class TopToo : Top, Left
            func Show(top: Top) { Print("${top.Name()} ${top.Place()} ${top.Side()}") }
            func Main() {
                Show(LeftFirst())
                Show(RightFirst())
                Show(TopToo())
                Print(LeftFirst().Name() + RightFirst().Name() + RightFirst().Place())
            }
            """,
            """
            left top leftright
            left top top
            left top left
            leftlefttop

            """);

    /// <summary>
    /// A member of a base class wins over a default with the same parameters, on the class and through the interface, also
    /// over that of an interface that overrides what the base class implements.
    /// </summary>
    [Fact]
    public Task BaseClassMember_WinsOverADefault()
        => AssertRunsAsync(
            """
            interface A { func F(): String = "A"; var P: Int get() = 1 }
            interface Left : A { override func F(): String = "Left" }
            open class Base { func F(): String = "Base"; let P: Int = 2 }
            open class Implements : A { override func F(): String = "Implements" }
            class C : Base(), A { func Calls(): String = F() + super.F() + super<A>.F() + super.P + super<A>.P }
            class D : Implements(), Left
            func Show(a: A) { Print("${a.F()} ${a.P}") }
            func Main() {
                Print("${C().F()} ${C().Calls()}")
                Show(C())
                Show(D())
                let left: Left = D()
                Print(left.F() + D().F())
            }
            """,
            """
            Base BaseBaseA21
            Base 2
            Implements 1
            ImplementsImplements

            """);

    /// <summary>
    /// A default that a base class inherits is overridden in a subclass, whose <c>super</c> reaches it.
    /// </summary>
    [Fact]
    public Task DefaultOfABaseClass_IsOverriddenInASubclass()
        => AssertRunsAsync(
            """
            interface A { func F(): String = "A"; func Use(): String = F() + P; var P: Int get() = 1 }
            open class Base : A
            open class Middle : Base() { override func F(): String = super.F() + "M"; override let P: Int = 5 }
            class Low : Middle() {
                override func F(): String = "L" + super.F()
                override var P: Int get() = super.P + 1
            }
            func Show(base: Base) {
                let a: A = base
                Print("${base.F()} ${a.F()} ${a.Use()} ${base.Use()}")
            }
            func Main() {
                Show(Base())
                Show(Middle())
                Show(Low())
            }
            """,
            """
            A A A1 A1
            AM AM AM5 AM5
            LAM LAM LAM6 LAM6

            """);

    /// <summary>
    /// The methods of an interface come before those of the interfaces that it extends, on a class and a struct as on a
    /// value of the interface (rule 4.17.6). One that does not fit the call leaves the others.
    /// </summary>
    [Fact]
    public Task ExtendingInterface_ComesFirst()
        => AssertRunsAsync(
            """
            interface I { func F(x: Int): String = "I"; func F(x: String): String = "text" }
            interface L : I { func F(x: Long): String = "L" }
            interface M : L { func F(x: Double): String = "M" }
            interface Empty : L
            class C : L { func Calls(): String = F(1) + self.F(1) + super.F(1) + super<L>.F(1) + super<L>.F("") }
            class Listed : I, L
            struct S : L { func Calls(): String = F(1) + self.F(1) }
            open class Base : I
            class Derived : Base(), L
            class Deep : M
            class Emptied : Empty
            func Main() {
                let l: L = C()
                let m: M = Deep()
                let empty: Empty = Emptied()
                Print("${l.F(1)} ${C().F(1)} ${C().F("")} ${C().Calls()}")
                Print("${Listed().F(1)} ${S().F(1)} ${S().Calls()} ${Derived().F(1)}")
                Print("${m.F(1)} ${Deep().F(1)} ${m.F("")} ${Deep().F("")} ${empty.F(1)}")
            }
            """,
            """
            L L text LLLLtext
            L L LL L
            M M text text L

            """);

    /// <summary>
    /// Interfaces that do not extend each other rank equally, however many interfaces each extends, so the most specific
    /// method is chosen among theirs. An override is at the level of what it overrides (rule 4.17.6).
    /// </summary>
    [Fact]
    public Task UnrelatedInterfaces_RankEqually()
        => AssertRunsAsync(
            """
            interface I { func F(x: Int): String = "I" }
            interface L : I { func F(x: String): String = "L" }
            interface J { func F(x: Long): String = "J" }
            interface Other : I { func F(x: Double): String = "Other" }
            interface Both : I { override func F(x: Int): String = "override"; func F(x: Long): String = "Both" }
            interface OverridesTwo : I, N { override func F(x: Int): String = "two" }
            interface N { func F(x: Int): String }
            interface Extends : I { func F(x: Long): String = "Extends" }
            class C : L, J
            class D : J, Other
            class E : Both
            class G : OverridesTwo, Extends
            class H : Both { func F(any: Any): String = "own" }
            interface Hides { private func F(x: Int): String = "private"; func Call(p: Shows): String = p.F(1); func Call(p: P): String = p.F(1) }
            interface Shows : Hides { func F(x: Long): String = "Shows" }
            class P : Shows
            func Main() {
                let both: Both = E()
                Print("${C().F(1)} ${C().F("")} ${D().F(1)}")
                Print("${both.F(1)} ${E().F(1)} ${G().F(1)} ${H().F(1)}")
                Print("${P().Call(P())} ${P().Call(P() as Shows)}")
            }
            """,
            """
            I L J
            Both Both two own
            Shows Shows

            """);

    /// <summary>
    /// A method that a type inherits from several interfaces counts for each of them, in whatever order they are listed.
    /// It is left out only where every one of them is extended by an interface with a method that fits (rule 4.17.6).
    /// </summary>
    [Theory]
    [InlineData("L, B", "Int")]
    [InlineData("B, L", "Int")]
    [InlineData("L, M", "L")]
    [InlineData("M, L", "L")]
    public Task MethodOfSeveralInterfaces_CountsForEach(string interfaces, string expected)
        => AssertRunsAsync(
            $$"""
            interface A { func F(x: Int): String }
            interface B { func F(x: Int): String }
            interface L : A { func F(x: Long): String = "L" }
            interface M : B { func F(x: Double): String = "M" }
            interface K : {{interfaces}}
            abstract class Partial : {{interfaces}} { func Call(): String = F(1) }
            class C : Partial(), K { override func F(x: Int): String = "Int" }
            func Main() {
                let k: K = C()
                let partial: Partial = C()
                Print("${k.F(1)} ${partial.F(1)} ${partial.Call()}")
            }
            """,
            $"{expected} {expected} {expected}\n");

    /// <summary>
    /// On <c>super</c>, an abstract method leaves out no default that fits, whether its interface extends the one of the
    /// default or is unrelated. The defaults themselves are chosen among as in any other call (rules 4.17.6 and 5.5.9).
    /// </summary>
    [Fact]
    public Task AbstractOverload_LeavesOutNoDefaultOnSuper()
        => AssertRunsAsync(
            """
            interface I { func F(x: Int): String = "I" }
            interface L : I { func F(x: Long): String }
            interface Again : I { override func F(x: Int): String; func F(x: Double): String = "Again" }
            interface J { func F(x: Int): String }
            interface K { func F(x: Long): String = "K" }
            interface Low : K { func F(x: Double): String = "Low" }
            class C : L { override func F(x: Long): String = "C"; func Calls(): String = super.F(1) + F(1) }
            struct S : L { override func F(x: Long): String = "S"; func Calls(): String = super.F(1) + F(1) }
            interface M : L { func Calls(): String = super.F(1) + F(1) }
            class OfM : M { override func F(x: Long): String = "OfM" }
            class Unrelated : J, K { override func F(x: Int): String = "own"; func Calls(): String = super.F(1) + F(1) }
            class Abstract : Again { override func F(x: Int): String = "own"; func Calls(): String = super.F(1) + F(1) }
            class SharedByTwo : J, Shared, Low { override func F(x: Int): String = "own"; override func F(x: Long): String = "long"; func Calls(): String = super.F(1) + F(1) }
            interface Shared { func F(x: Long): String }
            interface Both : I { func F(x: Long): String = "Both" }
            class SharedWithAbstract : Both, J { override func F(x: Int): String = "own"; func Calls(): String = super.F(1) + F(1) }
            func Main() {
                Print("${C().Calls()} ${S().Calls()} ${OfM().Calls()}")
                Print("${Unrelated().Calls()} ${Abstract().Calls()} ${SharedByTwo().Calls()} ${SharedWithAbstract().Calls()}")
            }
            """,
            """
            IC IS IOfM
            Kown Againown Lowown Bothown

            """);

    /// <summary>
    /// The same holds for <c>super&lt;T&gt;</c>, among the methods that the interface declares itself and those that it inherits
    /// (rule 5.5.9).
    /// </summary>
    [Fact]
    public Task AbstractOverload_LeavesOutNoDefaultOnSuperOfAnInterface()
        => AssertRunsAsync(
            """
            interface I { func F(x: Int): String = "I" }
            interface L : I { func F(x: Long): String }
            interface Own { func F(x: Long): String = "Own"; func F(x: Int): String }
            interface Default : I { func F(x: Long): String = "Default" }
            class C : L { override func F(x: Long): String = "C"; func Calls(): String = super.F(1) + super<L>.F(1) }
            struct S : L { override func F(x: Long): String = "S"; func Calls(): String = super.F(1) + super<L>.F(1) }
            class D : Own { override func F(x: Int): String = "D"; func Calls(): String = super.F(1) + super<Own>.F(1) }
            class E : Default { func Calls(): String = super.F(1) + super<Default>.F(1) }
            func Main() { Print("${C().Calls()} ${S().Calls()} ${D().Calls()} ${E().Calls()}") }
            """,
            "II II OwnOwn DefaultDefault\n");

    /// <summary>
    /// A <c>private</c> method of an interface is not one with the public methods that have its parameters. It is left out
    /// where a method of an interface that extends its own fits, and nowhere else (rules 4.10.2 and 4.17.6).
    /// </summary>
    [Theory]
    [InlineData("interface B { func F(x: Int): String = \"B\" }\ninterface L : B { func F(x: Long): String = \"L\" }\nclass C : A, L", "private")]
    [InlineData("interface L : A { func F(x: Int): String = \"L\" }\nclass C : L", "L")]
    [InlineData("interface B { func F(x: Int): String = \"B\" }\ninterface L : A { func F(x: Long): String = \"L\" }\nclass C : L, B", "B")]
    public Task PrivateMethod_StandsOnlyForItself(string declarations, string expected)
        => AssertRunsAsync(
            $$"""
            interface A { private func F(x: Int): String = "private"; func Call(c: C): String = c.F(1) }
            {{declarations}}
            func Main() { Print(C().Call(C())) }
            """,
            $"{expected}\n");

    /// <summary>
    /// An extending interface comes first only for the calls that its method fits, by the number of arguments, by their names
    /// and by what a conditional or a member of the expected type can be (rule 4.17.6). It does so also where the code cannot
    /// see the interface that declares the method.
    /// </summary>
    [Fact]
    public Task ExtendingInterface_ComesFirstOnlyWhereItsMethodFits()
        => AssertRunsAsync(
            """
            import System
            interface I {
                func F(x: Int): String = "I"
                func G(a: Int): String = "I"
                func H(day: DayOfWeek): String = "I"
            }
            interface L : I {
                func F(x: Long, y: Int = 2): String = "L$y"
                func G(b: Long): String = "L"
                func H(text: String): String = "L"
            }
            class C : L
            class Outer {
                private interface Hidden : I { func F(x: Long): String = "Hidden" }
                open class Shown : Hidden { func Inside(): String = F(1) }
            }
            func Main() {
                let c = C()
                let yes = true
                Print("${c.F(1)} ${c.F(1, 3)} ${c.F(x: 1)} ${c.F(yes ? 1 : 2)} ${c.F(yes ? 1 : 2L)}")
                Print("${c.G(1)} ${c.G(a: 1)} ${c.G(b: 1)} ${c.H(.Monday)} ${c.H("")}")
                Print("${Outer.Shown().F(1)} ${Outer.Shown().Inside()}")
            }
            """,
            """
            L2 L3 L2 L2 L2
            L I L I L
            I Hidden

            """);

    /// <summary>
    /// In a call, the defaults come after the members of the class and its base classes, whatever their parameters are (rule 4.10.3).
    /// </summary>
    [Fact]
    public Task Default_IsACandidateOnlyWhenNoMemberOfTheClassFits()
        => AssertRunsAsync(
            """
            interface A { func F(text: String): String = "default"; func G(any: Any): String = "default" }
            open class Base { func F(any: Any): String = "base"; func G(text: String): String = "base" }
            class C : Base(), A { func Calls(): String = F("") + G("") + G(1) }
            class D : A { func F(any: Any): String = "own" }
            func Main() {
                Print("${C().F("")} ${C().G("")} ${C().G(1)} ${C().Calls()} ${D().F("")}")
                let a: A = C()
                Print(a.F(""))
            }
            """,
            """
            base base default basebasedefault own
            default

            """);

    /// <summary>
    /// A call that omits an argument takes the default value of the interface, whatever type it is made on, and the
    /// default can use the object, its members and the parameters before it (rules 4.9.3 and 10.5).
    /// </summary>
    [Fact]
    public Task DefaultValue_IsThatOfTheInterface()
        => AssertRunsAsync(
            """
            interface Pad {
                let Width: Int
                func Fill(width: Int = Width, twice: Int = width * 2, owner: Pad = self): String
                func Line(count: Int = 3): String = "line $count"
            }
            interface Wide : Pad { override func Line(count: Int): String = "wide $count" }
            class Small : Pad {
                override var Width: Int = 1
                override func Fill(size: Int, twice: Int, owner: Pad): String = "$size $twice ${owner === self}"
                func Own(): String = Fill() + ", " + self.Fill(twice: 9) + ", " + Line()
            }
            abstract class Filled : Wide {
                override func Fill(width: Int, twice: Int, owner: Pad): String = "filled $width $twice"
            }
            class Big : Filled(), Wide {
                override let Width: Int = 10
                override func Line(count: Int): String = "big " + super.Line() + super<Wide>.Line(count)
            }
            open class Prints { func Line(count: Int): String = "prints $count"; func Fill(width: Int, twice: Int, owner: Pad): String = "p$twice" }
            class Inherits : Prints(), Pad { override let Width: Int = 4 }
            func Main() {
                let small = Small()
                small.Width = 2
                Print(small.Own())
                let big = Big()
                let wide: Wide = big
                let pad: Pad = big
                Print("${big.Fill()}, ${wide.Fill(1)}, ${pad.Fill(twice: 5)}")
                Print("${big.Line()}, ${wide.Line()}, ${pad.Line(7)}")
                Print("${Inherits().Line()}, ${Inherits().Fill()}, ${Inherits().Line(1)}")
            }
            """,
            """
            2 4 true, 2 9 true, line 3
            filled 10 20, filled 1 2, filled 10 5
            big wide 3wide 3, big wide 3wide 3, big wide 3wide 7
            prints 3, p8, prints 1

            """);

    /// <summary>
    /// A member of a .NET base class wins over a default, and has the default values of the interface that it implements.
    /// </summary>
    [Fact]
    public Task DotNetBaseClass_ImplementsDefaults()
        => AssertRunsAsync(
            """
            interface Hauls {
                func Haul(load: Int = 7): String = "default"
                func Tow(load: Int): String = "default"
                func Rest(): String = "rests"
            }
            class C : Truck("truck"), Hauls { func Calls(): String = super.Haul(1) + ", " + super<Hauls>.Haul() + ", " + super.Rest() }
            func Main() {
                let c = C()
                let hauls: Hauls = c
                Print("${c.Haul()}, ${c.Haul(1)}, ${c.Tow()}, ${c.Rest()}")
                Print("${hauls.Haul()}, ${hauls.Tow(3)}")
                Print(c.Calls())
            }
            """,
            """
            Vehicle: truck
            haul 7, haul 1, tow 2, rests
            haul 7, tow 3
            haul 1, default, rests

            """,
            WithLibrary);

    /// <summary>
    /// The default values of a .NET method are its own, so an interface that it implements cannot have others (rule 4.9.3).
    /// </summary>
    [Theory]
    [InlineData("Int = 3", "SILK2268 2:27: 'Tow' takes default values from both 'Truck.Tow' and 'Hauls.Tow'; only one of them may declare defaults")]
    public void DefaultValuesOfADotNetMethod_CountToo(string parameter, params string[] errors)
        => AssertDiagnostics(WithLibrary, $"interface Hauls {{ func Tow(load: {parameter}): String }}\nclass C : Truck(\"truck\"), Hauls\nfunc Main() {{ C().Tow() }}", errors);

    /// <summary>
    /// Plain <c>super</c> finds the only default, and does not dispatch to an override. A default comes before an abstract
    /// member with the same parameters.
    /// </summary>
    [Fact]
    public Task PlainSuper_FindsTheOnlyDefault()
        => AssertRunsAsync(
            """
            interface A { func F(): String = "A"; func F(n: Int): String = "A$n"; var P: Int get() = 1 set(value) { Print("set $value") } }
            interface B { func F(): String; let P: Int; func G(): String = "G" }
            open class C : B, A {
                override func F(): String = "C" + super.F() + super.F(2) + super.G()
                override var P: Int
                    get() = super.P + 1
                    set(value) { super.P = value * 2 }
            }
            class D : C() { override func F(): String = "D" + super.F() }
            func Main() {
                let c = D()
                c.P = c.P + 1
                Print(c.F())
            }
            """,
            """
            set 6
            DCAA2G

            """);

    /// <summary>
    /// A class can list an interface that is less visible than itself. Its own members are still called where the interface is
    /// not visible, with the default values of the interface.
    /// </summary>
    [Fact]
    public Task DefaultValueOfAPrivateInterface_IsUsedOutsideOfItsType()
        => AssertRunsAsync(
            """
            class Outer {
                private interface Hidden { func Take(n: Int = 4): Int; func Twice(): Int = Take() * 2 }
                class Shown : Hidden {
                    override func Take(n: Int): Int = n
                    func Calls(): Int = Twice()
                }
                func Calls(shown: Shown): Int = shown.Twice() + 1
            }
            func Main() {
                Print("${Outer.Shown().Take()} ${Outer.Shown().Calls()} ${Outer().Calls(Outer.Shown())}")
            }
            """,
            """
            4 8 9

            """);

    /// <summary>
    /// The same holds for an interface that is hidden by a type around it, and for a <c>protected</c> one. A subclass
    /// elsewhere can override the member that it cannot see the interface of.
    /// </summary>
    [Theory]
    [InlineData("private interface Hidden", "Hidden")]
    [InlineData("protected interface Hidden", "Hidden")]
    [InlineData("private class Inner { interface Hidden", "Inner.Hidden")]
    [InlineData("protected class Inner { interface Hidden", "Inner.Hidden")]
    public Task HiddenInterface_IsUsedByCodeThatDoesNotSeeIt(string declaration, string name)
        => AssertRunsAsync(
            $$"""
            open class Outer {
                {{declaration}} { func Take(n: Int = 4): Int; func One(): Int = 1 }{{(name.Contains('.', StringComparison.Ordinal) ? " }" : "")}}
                open class Shown : {{name}} {
                    override func Take(n: Int): Int = n
                    func Calls(): Int = One() + Take()
                }
            }
            class Sub : Outer.Shown() {
                override func Take(n: Int): Int = super.Take(n) * 10
                override func One(): Int = 2
            }
            func Main() { Print("${Outer.Shown().Take()} ${Outer.Shown().Calls()} ${Sub().Take()} ${Sub().Calls()}") }
            """,
            "4 5 40 42\n");

    /// <summary>
    /// An override in an interface that some code cannot see runs, but that code names what it overrides (rules 4.5.1 and 4.10.4).
    /// </summary>
    [Fact]
    public Task HiddenInterface_OverridesAVisibleDefault()
        => AssertRunsAsync(
            """
            interface Top { func F(n: Int = 3): Int = n; var P: Int get() = 1 }
            class Outer {
                private interface Hidden : Top {
                    override func F(n: Int): Int = n * 2
                    override var P: Int get() = 2
                }
                open class Both : Top, Hidden
                open class One : Hidden
            }
            class Sub : Outer.Both() {
                override func F(n: Int): Int = super.F() + super.F(n)
                override var P: Int get() = super.P * 10
                func Calls(): String = "${F(1)} ${self.P}"
            }
            func Main() {
                let top: Top = Outer.One()
                Print("${top.F()} ${top.P} ${Outer.Both().F()} ${Outer.Both().P} ${Outer.One().F(1)} ${Outer.One().P}")
                Print(Sub().Calls())
            }
            """,
            """
            6 2 6 2 2 2
            8 20

            """);

    /// <summary>
    /// On <c>super</c>, code that cannot see an override in an interface has the type and the setter of the member that it
    /// overrides, but the override runs (rule 5.5.9). Code that can see it has its type.
    /// </summary>
    [Theory]
    [InlineData("private")]
    [InlineData("protected")]
    public Task HiddenInterface_OverridesWithAHiddenType(string visibility)
        => AssertRunsAsync(
            $$"""
            open class Animal { open func Name(): String = "animal" }
            interface Top { func Make(): Animal = Animal(); var Pet: Animal get() = Animal() }
            open class Outer {
                {{visibility}} open class Dog : Animal() { override func Name(): String = "dog"; func Bark(): String = "woof" }
                {{visibility}} interface Hidden : Top {
                    override func Make() = Dog()
                    override var Pet: Dog get() = Dog()
                }
                open class Shown : Hidden { func Inside(): String = super.Make().Bark() + super.Pet.Bark() }
            }
            class Sub : Outer.Shown() {
                func Calls(): String = super.Make().Name() + super.Pet.Name() + super<Outer.Shown>.Make().Name() + Inside()
            }
            func Main() { Print(Sub().Calls()) }
            """,
            "dogdogdogwoofwoof\n");

    /// <summary>
    /// A default can test and cast <c>self</c>, which has the type of the interface, for the class of the object or for another
    /// interface, in its body, in a getter and in a default value (rule 3.15).
    /// </summary>
    [Fact]
    public async Task Default_TestsAndCastsSelf()
    {
        var result = await RunAsync(
            """
            interface Named { let Name: String }
            interface Pet {
                func Kind(): String = when (self) {
                    is Dog -> "dog ${(self as Dog).Name}"
                    is Named -> "named ${(self as Named).Name}"
                    else -> "pet"
                }
                var IsDog: Bool get() = self is Dog
                var IsWild: Bool get() = self !is Named
                func Size(): Any = 7
                func Grow(by: Int = Size() as Int): Int = by + (self.Size() as Int)
                func ToDog(): Dog = self as Dog
            }
            open class Dog(override let Name: String) : Pet, Named
            class Puppy(name: String) : Dog(name) {
                override func Kind(): String = "small " + super.Kind()
                override func Size(): Any = 2
            }
            class Cat(override let Name: String) : Pet, Named
            class Fish : Pet
            func Show(pet: Pet) { Print("${pet.Kind()}, ${pet.IsDog}, ${pet.IsWild}, ${pet.Grow()}, ${pet.Grow(1)}") }
            func Main() {
                Show(Dog("Rex"))
                Show(Puppy("Bo"))
                Show(Cat("Tom"))
                Show(Fish())
                Print(Puppy("Al").ToDog().Name)
                Print(Fish().ToDog().Name)
            }
            """);

        Assert.Equal(
            """
            dog Rex, true, false, 14, 8
            small dog Bo, true, false, 4, 3
            named Tom, false, false, 14, 8
            pet, false, true, 14, 8
            Al

            """,
            result.Output);
        Assert.IsType<InvalidCastException>(result.Exception);
    }

    /// <summary>
    /// A property that a hidden interface overrides is assigned on <c>super</c> as it is read.
    /// </summary>
    [Theory]
    [InlineData("private")]
    [InlineData("protected")]
    public Task HiddenInterface_OverridesASetter(string visibility)
        => AssertRunsAsync(
            $$"""
            struct Point(var X: Int)
            interface Top {
                var P: Int get() = 1 set(value) { Print("Top $value") }
                var At: Point
            }
            open class Outer {
                {{visibility}} interface Hidden : Top {
                    override var P: Int get() = 2 set(value) { Print("Hidden $value") }
                    override var At: Point get() = Point(7) set(value) { Print("Hidden ${value.X}") }
                }
                open class Shown : Hidden
            }
            class Sub : Outer.Shown() {
                override var P: Int
                    get() = super.P
                    set(value) {
                        super.P = value
                        super.P += 10
                        super.P++
                        super.At.X += 4
                    }
            }
            func Main() { Sub().P = 9 }
            """,
            """
            Hidden 9
            Hidden 12
            Hidden 3
            Hidden 11

            """);

    /// <summary>
    /// A hidden interface can override members of two others: one has the more specific type, and the other the default values.
    /// </summary>
    [Fact]
    public Task HiddenInterface_OverridesMembersOfTwo()
        => AssertRunsAsync(
            """
            open class Animal
            class Dog : Animal() { func Bark(): String = "woof" }
            interface First { func Make(a: Int): Dog }
            interface Second { func Make(b: Int = 3): Animal }
            class Outer {
                private interface Hidden : First, Second { override func Make(c: Int): Dog { Print(c); return Dog() } }
                open class Shown : Hidden
            }
            class Sub : Outer.Shown() { func Calls(): String = super.Make().Bark() + super.Make(a: 4).Bark() }
            func Main() { Print(Sub().Calls()) }
            """,
            """
            3
            4
            woofwoof

            """);

    /// <summary>
    /// Beside another default with the same parameters, the default values and the parameter names say which of the two a
    /// call on <c>super</c> means, also where both override the member that names the hidden one.
    /// </summary>
    [Theory]
    [InlineData("interface Seen", "Outer.Shown(), Seen")]
    [InlineData("interface Seen", "Seen, Outer.Shown()")]
    [InlineData("interface Seen : First", "Outer.Shown(), Seen")]
    [InlineData("interface Seen : First", "Seen, Outer.Shown()")]
    public Task HiddenInterface_OverridesBesideAnotherDefault(string seen, string supertypes)
        => AssertRunsAsync(
            $$"""
            interface First { func F(a: Int): Int }
            interface Second { func F(b: Int = 3): Int }
            {{seen}} { {{(seen.Contains(':', StringComparison.Ordinal) ? "override " : "")}}func F(c: Int): Int = c * 100 }
            class Outer {
                private interface Hidden : First, Second { override func F(z: Int): Int = z }
                open class Shown : Hidden
            }
            class Sub : {{supertypes}} {
                override func F(n: Int): Int = super.F() * 10 + super.F(a: 4)
                func Other(): Int = super.F(c: 5)
            }
            func Main() { Print("${Sub().F(1)} ${Sub().Other()}") }
            """,
            "34 500\n");

    /// <summary>
    /// A member of a base class that implements an interface method has its default values, and keeps its own type and the
    /// names of its parameters (rules 4.9.3 and 4.17.6). A call on the base class has none.
    /// </summary>
    [Fact]
    public Task InheritedMember_HasTheDefaultValuesOfTheInterface()
        => AssertRunsAsync(
            """
            open class Animal
            class Dog : Animal() { func Bark(): String = "woof" }
            interface Makes { func Make(count: Int = 1): Animal; func Pair(x: Int = 1, y: Int = x + 1): Int }
            open class Maker {
                open func Make(n: Int): Dog { Print("make $n"); return Dog() }
                open func Pair(a: Int, b: Int): Int = a * 10 + b
            }
            open class C : Maker(), Makes {
                func Calls(): String = Make().Bark() + self.Make().Bark() + super.Make(n: 5).Bark()
                func OnSuper(): Int = super.Pair() + super.Pair(b: 1)
            }
            class D : C() { override func Pair(a: Int, b: Int): Int = super.Pair(b: 7) + 100 }
            func Main() {
                let c = C()
                Print(c.Make().Bark())
                Print(c.Calls())
                Print("${c.Pair()} ${c.Pair(a: 5)} ${c.Pair(b: 5)} ${c.Pair(b: c.Pair(), a: c.Pair(b: 3))} ${c.OnSuper()}")
                let makes: Makes = D()
                let base: Maker = D()
                Print("${D().Pair()} ${makes.Pair(x: 3)} ${base.Pair(1, 1)}")
            }
            """,
            """
            make 1
            woof
            make 1
            make 1
            make 5
            woofwoofwoof
            12 56 15 142 23
            117 117 117

            """);

    /// <summary>
    /// The defaults of a nested interface run on an object of a class at the top level and the reverse. The members of
    /// <c>Any</c> are used on an interface as well (rule 4.10.1).
    /// </summary>
    [Fact]
    public Task NestedInterface_HasDefaults()
        => AssertRunsAsync(
            """
            class Shop {
                private let secret: String = "secret"
                interface Item { func Tell(shop: Shop): String = shop.secret + " " + self }
                class Shelf : Labelled
            }
            interface Labelled { func Label(): String = "label of ${ToString()}" }
            class Book : Shop.Item, Labelled { override func ToString(): String = "book" }
            func Main() {
                Print(Book().Tell(Shop()))
                Print(Book().Label())
                let item: Shop.Item = Book()
                Print("${item.ToString()} ${item.GetHashCode() == item.GetHashCode()} ${item.GetType().Name}")
                let shelf: Labelled = Shop.Shelf()
                Print(shelf.Label().StartsWith("label of"))
            }
            """,
            """
            secret book
            label of book
            book true Book
            true

            """);

    /// <summary>
    /// A known limit: while the type of <c>X.G</c> is being inferred, <c>self.G()</c> counts as a call of it with the default value
    /// of <c>B.G</c>. It returns an <c>Any</c>, so the call around it means <c>Id(Any)</c>. With a written type, <c>V.G</c> is
    /// called, which returns a <c>String</c>.
    /// </summary>
    [Theory]
    [InlineData("", "one")]
    [InlineData(": Any", "two")]
    public Task ArgumentWithoutAKnownType_CanMakeTheCallMeanAnotherOverload(string type, string expected)
        => AssertRunsAsync(
            $$"""
            interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }
            interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int) = "J" }
            open class V { func G() = "none" }
            open class X : V() { func F(n: Int) = "${D().T()}"; func G(n: Int){{type}} = Make(n) }
            func Make(n: Int): Any = n
            class D : X(), J { func T() = Id(true ? self.G() : "x") }
            func Id(s: Any) = "one"
            func Id(s: String) = "two"
            func Main() { Print(D().T()) }
            """,
            $"{expected}\n");
}
