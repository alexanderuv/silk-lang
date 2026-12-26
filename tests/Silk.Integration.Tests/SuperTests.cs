using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Members of the base class that are used on <c>super</c>, which run without dispatching to an override (rule 5.5.9),
/// and the labels of <c>self@T</c> and <c>super@T</c> (rule 5.5.10).
/// </summary>
public sealed class SuperTests
{
    /// <summary>
    /// Every override in a chain can call the one before it, also where a class between them has none. <c>super</c>
    /// belongs to the class that the code is in, not to that of the object.
    /// </summary>
    [Fact]
    public Task Method_RunsTheImplementationOfTheNearestBaseClass()
        => AssertRunsAsync(
            """
            class Last : Gap() {
                override func F(n: Int): String = "Last(${super.F(n + 1)})"
                override func ToString(): String = "Last:${super.ToString()}"
            }
            open class Gap : Middle()
            open class Middle : First() {
                override func F(n: Int): String = "Middle(${super.F(n + 1)})"
                func F(s: String): String = "text $s"
                func Both(): String = "${self.F(1)} ${super.F(1)} ${super.F(n: 2)}"
            }
            open class First {
                open func F(n: Int): String = "First($n)"
                override func ToString(): String = "First:${super.ToString()}"
            }
            func Main() {
                Print(Last().F(1))
                Print(Last().Both())
                Print(Gap().Both())
                Print(Last())
                Print(Gap())
            }
            """,
            """
            Last(Middle(First(3)))
            Last(Middle(First(3))) First(1) First(2)
            Middle(First(2)) First(1) First(2)
            Last:First:Last
            First:Gap

            """);

    /// <summary>
    /// A class that lists no base class has the members of <c>Any</c>.
    /// </summary>
    [Fact]
    public Task MembersOfAny_CanBeCalled()
        => AssertRunsAsync(
            """
            class A {
                override func ToString(): String = "<${super.ToString()}>"
                override func GetHashCode(): Int = 7
                func Test(other: A) {
                    Print(super.GetHashCode() == super.GetHashCode())
                    Print("${super.Equals(self)} ${super.Equals(other)} ${super.GetType()}")
                }
            }
            func Main() { Print(A()); Print(A().GetHashCode()); A().Test(A()) }
            """,
            "<A>\n7\ntrue\ntrue false A\n");

    /// <summary>
    /// The accessors of the base class run, so an override can build on what it overrides. Each runs once.
    /// </summary>
    [Fact]
    public Task Property_RunsTheAccessorsOfTheBaseClass()
        => AssertRunsAsync(
            """
            open class Counter {
                open var Count: Int = 1
                    get() { Print("get $field"); return field }
                    set(v) { Print("set $v"); field = v }
                open let Name: String = "counter"
            }
            class Loud : Counter() {
                let Start: Int = super.Count + 40
                override var Count: Int
                    get() { Print("loud get"); return super.Count * 100 }
                    set(v) { Print("loud set"); super.Count = v }
                override let Name: String = "loud ${super.Name}"
                init { super.Count = 2 }
                func Test() {
                    super.Count += 3
                    Print("old ${super.Count++}")
                    Print("new ${--super.Count}")
                    super.Count++
                    Count = 8
                    Print("$Start $Count $Name")
                }
            }
            func Main() { Loud().Test() }
            """,
            """
            get 1
            set 2
            get 2
            set 5
            get 5
            set 6
            old 5
            get 6
            set 5
            new 5
            get 5
            set 6
            loud set
            set 8
            loud get
            get 8
            41 800 loud counter

            """);

    /// <summary>
    /// A struct in a property of the base class is changed in a copy that is stored back there. The property that
    /// overrides it holds another one, also where one call changes both.
    /// </summary>
    [Fact]
    public Task StructInAProperty_IsStoredBackThroughTheAccessorsOfTheBaseClass()
        => AssertRunsAsync(
            """
            import System
            struct Pair(var N: Int, var A: Corner, var B: Corner) { mutating func Raise() { N += 1 } }
            open class Base {
                open var P: Corner = Corner()
                open var R: Pair = Pair(1, Corner(), Corner())
            }
            class Below : Sub() { override var P: Corner = Corner() }
            open class Sub : Base() {
                override var P: Corner = Corner()
                override var R: Pair = Pair(10, Corner(), Corner())
                func Test() {
                    super.P.X = 1
                    P.X = 5
                    super.P.X += 2
                    Print("${super.P.X} ${P.X}")
                    Int.TryParse("1", &super.P.X)
                    Int.TryParse("2", &self.P.X)
                    Print("${super.P.X} ${P.X}")
                    super.R.Raise()
                    super.R.B.X = 4
                    Print("${super.R.N} ${super.R.B.X} ${R.N} ${R.B.X}")
                    ByReference.Swap(&super.R.A.X, &super.R.B.X)
                    Print("${super.R.A.X} ${super.R.B.X}")
                    let same: Base = self
                    ByReference.Swap(&super.P.X, &P.X)
                    ByReference.Swap(&super.R.B.X, &super.P.X)
                    ByReference.Swap(&super.P.X, &same.P.X)
                    Print("${super.R.A.X} ${super.R.B.X} ${super.P.X} ${P.X}")
                }
            }
            class Plain : Base() {
                func Test() {
                    super.R.A.X = 3
                    ByReference.Swap(&super.R.A.X, &R.B.X)
                    Print("${R.A.X} ${super.R.B.X}")
                }
            }
            func Main() { Sub().Test(); Below().Test(); Plain().Test() }
            """,
            """
            3 5
            1 2
            2 4 10 0
            4 0
            4 2 1 0
            3 5
            1 2
            2 4 10 0
            4 0
            4 2 1 0
            0 3

            """,
            WithLibrary);

    /// <summary>
    /// Whether the property on <c>super</c> is that of the object depends on the object where a subclass can override it, so a
    /// call that changes both is an error. It is none where no subclass can, and the two changes can always be made apart.
    /// </summary>
    [Fact]
    public void StructInAPropertyThatASubclassMayOverride_CannotChangeOnSuperAndOnTheObjectInOneCall()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class Base { open var P: Corner = Corner(); var Q: Corner = Corner(); open var R: Pair = Pair(Corner()) }
            struct Pair(var A: Corner)
            open class Mid : Base() {
                func Test(other: Base) {
                    ByReference.Swap(&super.P.X, &self.P.X)
                    ByReference.Swap(&P.X, &super.P.X)
                    ByReference.Swap(&super.P.X, &other.P.X)
                    ByReference.Three(&super.R.A.X, &Q.X, &R.A.X)
                    ByReference.Swap(&super.P.X, &super.P.X)
                    ByReference.Swap(&super.P.X, &R.A.X)
                    ByReference.Swap(&super.Q.X, &Q.X)
                }
            }
            open class Final : Base() {
                final override var P: Corner = Corner()
                func Test() { ByReference.Swap(&super.P.X, &P.X) }
            }
            class Last : Mid() { func Own() { ByReference.Swap(&super.P.X, &P.X) } }
            interface I { var P: Corner; var Q: Corner }
            open class Open : Base() {
                func Test(other: I) {
                    ByReference.Swap(&super.P.X, &other.P.X)
                    ByReference.Swap(&super.Q.X, &other.Q.X)
                }
            }
            func Main() { }
            """,
            "SILK2015 6:39: Changing property 'P' both with and without 'super' in one call is not yet supported by the compiler",
            "SILK2015 7:33: Changing property 'P' both with and without 'super' in one call is not yet supported by the compiler",
            "SILK2015 8:39: Changing property 'P' both with and without 'super' in one call is not yet supported by the compiler",
            "SILK2015 9:48: Changing property 'R' both with and without 'super' in one call is not yet supported by the compiler",
            "SILK2015 23:39: Changing property 'P' both with and without 'super' in one call is not yet supported by the compiler",
            "SILK2015 24:39: Changing property 'Q' both with and without 'super' in one call is not yet supported by the compiler");

    /// <summary>
    /// A static property that the class inherits does not run instead of the default, so a subclass decides here too.
    /// </summary>
    [Fact]
    public void StructInADefaultWithTheNameOfAStaticProperty_CannotChangeOnSuperAndOnTheObjectInOneCall()
        => AssertDiagnostics(
            WithLibrary,
            """
            class Store { var Area: Area = Area() }
            var Stored: Store = Store()
            interface I {
                var Shared: Area
                    get() = Stored.Area
                    set(v) { Stored.Area = v }
            }
            abstract class A : Pane("w"), I {
                func Test(other: I) { ByReference.GetBoth(&super<I>.Shared.X, &other.Shared.Y) }
            }
            func Main() { }
            """,
            "SILK2015 9:68: Changing property 'Shared' both with and without 'super' in one call is not yet supported by the compiler");

    /// <summary>
    /// The defaults are those of the method, computed once for the object, and its own body runs with them (rule 4.9.3).
    /// </summary>
    [Fact]
    public Task OmittedArgument_TakesTheDefault()
        => AssertRunsAsync(
            """
            open class Base {
                open let Size: Int = 1
                open func F(n: Int = Next(), s: String = "s$Size"): String { Print("base"); return "$n $s" }
                func Fixed(a: Int = 1, b: Int = a + 1): Int = a * 10 + b
                func Next(): Int { Print("next"); return 5 }
            }
            open class Middle : Base()
            class Sub : Middle() {
                override let Size: Int = 2
                override func F(n: Int, s: String): String { Print("sub"); return "sub ${super.F()}" }
                func Test() {
                    Print(F(1))
                    Print(super.F(s: "t"))
                    Print(super.F(s: "u", n: Next()))
                    Print(super.F(s: if Size == 2 { "two" } else { "other" }))
                    Print(super.Fixed() + super.Fixed(b: 3))
                }
            }
            func Main() { Sub().Test() }
            """,
            """
            sub
            next
            base
            sub 5 s2
            next
            base
            5 t
            next
            base
            5 u
            next
            base
            5 two
            25

            """);

    /// <summary>
    /// The base class has an override with a more specific return type, which is a method of its own in .NET.
    /// </summary>
    [Fact]
    public Task OverrideWithAMoreSpecificReturnType_Runs()
        => AssertRunsAsync(
            """
            open class A { open func Copy(): A { Print("A"); return A() }; func Own(): Int = 1 }
            open class B : A() { override func Copy(): B { Print("B"); super.Copy(); return B() }; func More(): Int = 2 }
            class C : B() { override func Copy(): C { Print("C ${super.Copy().More()}"); return C() } }
            func Main() { let a: A = C(); Print(a.Copy()) }
            """,
            "B\nA\nC 2\nC\n");

    /// <summary>
    /// In a member of a type, its label changes nothing.
    /// </summary>
    [Fact]
    public Task LabelOfTheTypeItself_MeansTheSame()
        => AssertRunsAsync(
            """
            namespace Labels
            open class Base(open var N: Int) { open func F(): String = "base $N" }
            class Outer {
                class Sub : Base(1) {
                    override var N: Int = 2
                    override func F(): String = "sub"
                    func Test() {
                        Print("${super.F()} ${super@Sub.F()} ${super<Base>.F()} ${super<Base>@Sub.F()} ${super<Labels.Base>.F()}")
                        super<Base>@Sub.N = 5
                        self@Sub.N++
                        Print("${super.N} ${self@Sub.N} ${self@Sub.F()} ${self@Sub === self}")
                    }
                }
            }
            struct Point(var X: Int) {
                init() : self(7) { }
                mutating func Reset() { self@Point.X += 1; Print(self@Point); self@Point = Point(0) }
            }
            func Main() {
                Outer.Sub().Test()
                var p = Point()
                p.Reset()
                Print(p.X)
            }
            """,
            "base 2 base 2 base 2 base 2 base 2\n5 3 sub true\nPoint(X=8)\n0\n");

    /// <summary>
    /// The label of an interface or a struct changes nothing either: <c>self</c> still runs the member of the object, and
    /// <c>super</c> the default.
    /// </summary>
    [Fact]
    public Task LabelOfAnInterfaceOrStruct_MeansTheSame()
        => AssertRunsAsync(
            """
            interface Named {
                func Name(): String = "Named"
                var Size: Int get() = 1
            }
            interface Sized : Named {
                override func Name(): String = "Sized"
                override var Size: Int get() = 2
                func Show() {
                    Print("${self.Name()} ${self@Sized.Name()} ${self@Sized.Size} ${self@Sized === self}")
                    Print("${super.Name()} ${super@Sized.Name()} ${super<Named>@Sized.Name()} ${super@Sized.Size} ${super<Named>@Sized.Size}")
                }
            }
            class Box : Sized {
                override func Name(): String = "Box"
                override var Size: Int get() = 3
            }
            struct Point(var X: Int) : Named {
                override func Name(): String = "Point $X"
                override var Size: Int get() = 4
                func Show() {
                    Print("${self.Name()} ${self@Point.Name()} ${self@Point.Size}")
                    Print("${super.Name()} ${super@Point.Name()} ${super<Named>@Point.Name()} ${super@Point.Size} ${super<Named>@Point.Size}")
                }
            }
            func Main() { Box().Show(); Point(5).Show() }
            """,
            """
            Box Box 3 true
            Named Named Named 1 1
            Point 5 Point 5 4
            Named Named Named 1 1

            """);

    /// <summary>
    /// The nearest override in .NET runs, as <c>base</c> in C# does, with its own default values.
    /// </summary>
    [Fact]
    public Task MembersOfADotNetClass_RunWithoutDispatch()
        => AssertRunsAsync(
            """
            import System
            open class Tuned : Radio() {
                override func ToString(): String = "Tuned ${super.ToString()}"
                func Test() {
                    Print("${super.Start()} ${super.Stop()} ${super.Stop(1)} ${super.Brand()} ${super<Radio>.Level}")
                }
            }
            class Stone : Monument() { func Test() { Print(super.ToString()); Print(super.CompareTo(self)) } }
            class Problem(message: String) : Exception(message) {
                func Test() { Print(super.Message); super.HelpLink = "help"; Print(super.GetBaseException() === self) }
            }
            class Car : Vehicle("car", 3) {
                func Test() { super.Speed += 1; super.Wheels++; Print("${super.Describe()} ${super.Describe(2)}") }
            }
            func Main() { Tuned().Test(); Print(Tuned()); Stone().Test(); Problem("bad").Test(); Car().Test() }
            """,
            """
            Radio.Start Radio.Stop 4 Radio.Stop 1 Device.Brand 111
            Tuned Tuned
            Monument
            0
            bad
            true
            Vehicle: car
            car at 4 on 5 number 2

            """,
            WithLibrary);

    /// <summary>
    /// A virtual call runs the override in the generic .NET class, which no program can name yet. One on <c>super</c> would
    /// skip it, so it is an error.
    /// </summary>
    [Fact]
    public void OverrideThatNoProgramCanName_IsReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class R : Radio() {
                func F() {
                    self.Label(); super.Label()
                    self.Level = 1; super.Level = 1
                    super.Level += 1; Print(super.Volts)
                }
            }
            func Main() { }
            """,
            "SILK2068 4:29: 'Machine.Label' needs generic types, which is not yet supported by the compiler",
            "SILK2068 5:31: 'Machine.Level' needs generic types, which is not yet supported by the compiler",
            "SILK2068 6:15: 'Machine.Level' needs generic types, which is not yet supported by the compiler",
            "SILK2068 6:39: 'Machine.Volts' needs generic types, which is not yet supported by the compiler");

    [Fact]
    public void AbstractMemberOfADotNetClass_IsReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            abstract class D : Device() {
                func F() { super.Start(); super.Volts++; super.Volts = 1; Print(super.Volts) }
            }
            func Main() { }
            """,
            "SILK2234 3:22: Cannot call 'Device.Start' with 'super' because it is abstract",
            "SILK2234 3:37: Cannot call 'Device.Volts' with 'super' because it is abstract",
            "SILK2234 3:52: Cannot call 'Device.Volts' with 'super' because it is abstract",
            "SILK2234 3:75: Cannot call 'Device.Volts' with 'super' because it is abstract");

    /// <summary>
    /// The override in <c>B</c> is the one that runs, although the class around the code sees only what it overrides.
    /// </summary>
    [Fact]
    public Task ProtectedOverrideThatTheClassAroundCannotUse_IsNotSkipped()
        => AssertRunsAsync(
            """
            open class A {
                protected open func F(): String = "A.F"
                protected open var P: String = "A.P"
                open var Q: String = "A.Q"
                    protected set
                class D : B() {
                    override func F(): String = "D.F"
                    func G(): String {
                        super.Q = "D sets"
                        return "${super.F()} ${super.P} ${super.Q}"
                    }
                }
                func Use(b: B): String = "${b.F()} ${b.P}"
            }
            open class B : A() {
                override func F(): String = "B.F"
                override var P: String = "B.P"
                override var Q: String = "B.Q"
                    set(value) { field = "B: $value" }
            }
            func Main() { Print(A.D().G()); Print(A().Use(A.D())) }
            """,
            "B.F B.P B: D sets\nD.F B.P\n");
}
