using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes, structs and interfaces of a program that have interfaces of .NET.
/// </summary>
public sealed class DotNetInterfaceTests
{
    /// <summary>
    /// A class and a struct implement <c>IDisposable</c> and <c>ICloneable</c>, and C# calls them through the interface.
    /// </summary>
    [Fact]
    public Task DisposableAndCloneable_AreCalledByDotNet()
        => AssertRunsAsync(
            """
            import System
            class File(let Name: String) : IDisposable, ICloneable {
                override func Dispose() { Print("closed $Name") }
                override func Clone(): Any = File("$Name copy")
            }
            struct Handle(let Id: Int) : IDisposable, ICloneable {
                override func Dispose() { Print("released $Id") }
                override func Clone(): Any = Handle(Id + 1)
            }
            func Main() {
                Clients.Use(File("a"))
                Clients.Use(Handle(1))
                Print("${(Clients.Copy(File("b")) as File).Name} ${Clients.Copy(Handle(2))}")
                let resource: IDisposable = File("c")
                resource.Dispose()
                Print("${resource is File} ${resource is ICloneable} ${(resource as Any) is IComparable}")
            }
            """,
            """
            using
            closed a
            using
            released 1
            b copy Handle(Id=3)
            closed c
            true true false

            """,
            WithLibrary);

    /// <summary>
    /// A class, a struct and a class that inherits every member implement a .NET interface with a method, a computed property
    /// and a constructor property. The inherited members can be virtual or not, of the program or of .NET.
    /// </summary>
    [Fact]
    public Task Members_AreImplementedInEveryWay()
        => AssertRunsAsync(
            """
            import System
            class Own(override let Level: Int, override var Unit: String) : IGauge {
                override func Raise(amount: Int, why: String): Int = Level + amount + why.Length
            }
            struct Small(var Count: Int, override var Unit: String) : IGauge, IDisposable {
                override var Level: Int
                    get() = Count * 2
                override mutating func Raise(by: Int, note: String): Int { Count += by; return Level }
                override func Dispose() { }
            }
            open class Parts(let Level: Int) {
                open var Unit: String = "mm"
                func Raise(by: Int, note: String): Int = by * 100
            }
            class Joined : Parts(7), IGauge
            class Imported : ManualGauge(), IGauge
            func Main() {
                Print(Clients.Read(Own(1, "cm")))
                Print(Clients.Read(Small(1, "km")))
                Print(Clients.Read(Joined()))
                Print(Clients.Read(Imported()))
                let own = Own(2, "m")
                let joined = Joined()
                let imported = Imported()
                var small = Small(5, "l")
                Print("${own.Raise()} ${own.Raise(why: "abc")} ${joined.Raise()} ${joined.Raise(1)} ${imported.Raise()}")
                Print("${small.Raise()} ${small.Raise(note: "x")} ${small.Level}")
                let gauge: IGauge = joined
                Print("${gauge.Raise()} ${gauge.Unit}")
            }
            """,
            """
            1 cms 8 5
            2 kms 12 14
            7 mms 500 100
            3 bars 8 4
            9 10 500 100 8
            20 30 30
            500 mm

            """,
            WithLibrary);

    /// <summary>
    /// The default members of a C# interface need not be implemented, and are used on the class or struct and in it.
    /// An override takes the place of one, also for C#.
    /// </summary>
    [Fact]
    public Task DefaultMembers_AreInheritedAndOverridden()
        => AssertRunsAsync(
            """
            import System
            class Guest(override let Target: String) : IGreeter {
                func Both(): String = "${Greeting} ${Greet(1)} ${self.Greet()}"
            }
            struct Visitor(override let Target: String) : IGreeter {
                func Both(): String = "$Greeting ${Greet(1)}"
            }
            class Friend : IGreeter {
                override let Target: String = "friend"
                override var Greeting: String
                    get() = "Hi, " + super.Greeting
                override func Greet(count: Int): String = "$count " + super<IGreeter>.Greet(count)
            }
            interface Polite : IGreeter {
                override var Greeting: String
                    get() = "Dear $Target"
                func Bow(): String = "$Greeting $Target"
            }
            class Lord : Polite { override let Target: String = "lord" }
            class World : IWorldGreeter
            class Loud : ILoudGreeter { override let Target: String = "loud" }
            func Main() {
                let guest = Guest("ann")
                Print("${guest.Greeting} ${guest.Greet()} ${guest.Both()}")
                let visitor = Visitor("bob")
                Print("${visitor.Greeting} ${visitor.Greet(1)} ${visitor.Both()}")
                Print("${Friend().Greet()} ${Clients.Greet(Friend())}")
                let polite: Polite = Lord()
                Print("${Lord().Greeting} ${polite.Bow()} ${polite.Greet(1)} ${Clients.Greet(polite)}")
                Print("${World().Greeting} ${Loud().Greeting} ${Clients.Greet(Loud())}")
            }
            """,
            """
            Hello, ann Hello, ann!Hello, ann! Hello, ann Hello, ann! Hello, ann!Hello, ann!
            Hello, bob Hello, bob! Hello, bob Hello, bob!
            2 Hi, Hello, friend!Hi, Hello, friend! Hi, Hello, friend 2 Hi, Hello, friend!Hi, Hello, friend!
            Dear lord Dear lord lord Dear lord! Dear lord Dear lord!Dear lord!
            Hello, world HELLO, loud HELLO, loud HELLO, loud!HELLO, loud!

            """,
            WithLibrary);

    /// <summary>
    /// A member that a C# class implements only explicitly is used after <c>as</c> to the interface. A subclass that lists the
    /// interface again may implement the member itself, or leave it to the base class.
    /// </summary>
    [Fact]
    public Task ExplicitlyImplementedMember_IsUsedThroughTheInterface()
        => AssertRunsAsync(
            """
            import System
            class Monk : Hermit()
            class Nun : Hermit(), IDisposable
            class Abbot : Hermit(), IDisposable, IGreeter {
                override func Dispose() { Print("abbot disposed") }
                override let Target: String = "abbot"
            }
            class Free : Hermit() { func Dispose() { Print("not of the interface") } }
            func Main() {
                (Monk() as IDisposable).Dispose()
                Print((Monk() as IGreeter).Greeting)
                Clients.Use(Nun())
                Clients.Use(Abbot())
                Abbot().Dispose()
                Print("${Abbot().Greeting} ${(Nun() as IGreeter).Target}")
                Clients.Use(Free())
                Free().Dispose()
            }
            """,
            """
            hermit disposed
            Hello, hermit
            using
            hermit disposed
            using
            abbot disposed
            abbot disposed
            Hello, abbot hermit
            using
            hermit disposed
            not of the interface

            """,
            WithLibrary);

    /// <summary>
    /// One member implements an interface member and the more general one that it hides.
    /// </summary>
    [Fact]
    public Task HiddenInterfaceMember_IsImplementedWithTheOneThatHidesIt()
        => AssertRunsAsync(
            """
            import System
            class Origin(override let Value: String) : ITextOrigin
            struct Spot(override let Value: String) : ITextOrigin
            func Main() {
                let origin: ITextOrigin = Origin("a")
                Print("${Clients.Values(origin)} ${Clients.Values(Spot("b"))} ${origin.Value.Length} ${(origin as IOrigin).Value}")
            }
            """,
            """
            a a b b 1 a

            """,
            WithLibrary);

    /// <summary>
    /// A default runs on a copy of a struct, so one that may call a <c>mutating</c> member is an error. Where a call through the
    /// interface runs another body, converting the struct is no way out.
    /// </summary>
    [Fact]
    public void DefaultThatMayChangeACopyOfAStruct_IsAnError()
        => AssertDiagnostics(
            WithLibrary,
            """
            struct S(override var Target: String) : System.IGreeter {
                override mutating func Greet(times: Int): String { Target = "x"; return Target }
                func Use(): String = Greeting
            }
            func Main() {
                var s = S("a")
                s.Greeting
            }
            struct T(var N: Int) : System.IStepper, System.ILoudStepper {
                override mutating func Next(by: Int): Any { N += by; return N }
                func Use(): String = super<System.IStepper>.ShowNext()
            }
            """,
            "SILK2285 3:26: Calling the default 'IGreeter.Greeting' would change a copy of 'S', because its 'Greet' is 'mutating'; convert 'self' to 'IGreeter' first and use that value",
            "SILK2285 7:7: Calling the default 'IGreeter.Greeting' would change a copy of 'S', because its 'Greet' is 'mutating'; convert it to 'IGreeter' first and use that value",
            "SILK2285 11:49: Calling the default 'IStepper.ShowNext' would change a copy of 'T', because its 'Next' is 'mutating'");

    /// <summary>
    /// The default can call the members of the .NET interface that gives it its body, and a default value can call the default.
    /// </summary>
    [Fact]
    public void DefaultOfAnotherDotNetInterface_CountsForACopyOfAStruct()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            struct Counted(override let Target: String, var N: Int = 0) : ICountedGreeter { override mutating func Count() { N += 1 } }
            interface ITexts : IGreeter { func Text(value: String = Greeting): String = value }
            struct Changing(override var Target: String) : ITexts {
                override func Text(value: String): String = value
                override mutating func Greet(times: Int): String { Target = "x"; return Target }
            }
            struct World(var N: Int) : IWorldGreeter { override mutating func Greet(times: Int): String { N += 1; return "w" } }
            func Main() {
                World(1).Target
                Counted("a").Greeting
                Changing("b").Text()
                Changing("b").Text("c")
            }
            """,
            "SILK2285 10:14: Calling the default 'IGreeter.Target' would change a copy of 'World', because its 'Greet' is 'mutating'; convert it to 'IGreeter' first and use that value",
            "SILK2285 11:18: Calling the default 'IGreeter.Greeting' would change a copy of 'Counted', because its 'Count' is 'mutating'; convert it to 'IGreeter' first and use that value",
            "SILK2290 12:19: The default value of 'value' may change a copy of 'Changing', because 'Changing.Greet' is 'mutating'; pass an argument for it");

    /// <summary>
    /// The methods of a .NET interface come before those of the interfaces that it extends, on a type of the program as on a value
    /// of the interface, in whatever order it lists them.
    /// </summary>
    [Fact]
    public Task ExtendingDotNetInterface_ComesFirst()
        => AssertRunsAsync(
            """
            import System
            class A : IWideStamp { func Calls(): String = "${Mark(1)}, ${self.Mark(1)}, ${super.Mark(1)}, ${super<IWideStamp>.Mark(1)}" }
            class B : IStamp, IWideStamp
            class C : IWideStamp, IStamp { override func Mark(value: Int): String = "C $value" }
            class C2 : IWideStamp, IStamp { override func Mark(value: Int64): String = "C2 $value" }
            struct S : IStamp, IWideStamp { func Calls(): String = "${Mark(1)}, ${super.Mark(1)}" }
            interface Mine : IStamp { func Mark(value: Int64): String = "Mine $value" }
            class D : Mine
            class E : IWideStamp, Mine { override func Mark(value: Int64): String = "E $value" }
            func Main() {
                let wide: IWideStamp = A()
                Print("${wide.Mark(1)}, ${A().Mark(1)}, ${A().Mark("a")}")
                Print(A().Calls())
                Print("${B().Mark(1)}, ${C().Mark(1)}, ${C2().Mark(1)}, ${S().Mark(1)}, ${S().Calls()}")
                let mine: Mine = D()
                Print("${mine.Mark(1)}, ${D().Mark(1)}, ${D().Mark("d")}, ${E().Mark(1)}")
            }
            """,
            """
            IWideStamp 1, IWideStamp 1, IStamp a
            IWideStamp 1, IWideStamp 1, IWideStamp 1, IWideStamp 1
            IWideStamp 1, C 1, C2 1, IWideStamp 1, IWideStamp 1, IWideStamp 1
            Mine 1, Mine 1, IStamp d, E 1

            """,
            WithLibrary);

    /// <summary>
    /// A method that a type has from several .NET interfaces counts for each of them, so an interface that extends only one of
    /// these does not come before it.
    /// </summary>
    [Theory]
    [InlineData("IWideDial, IKnob")]
    [InlineData("IKnob, IWideDial")]
    public Task MethodOfSeveralDotNetInterfaces_CountsForEach(string interfaces)
        => AssertRunsAsync(
            $$"""
            import System
            interface K : {{interfaces}}
            abstract class Partial : {{interfaces}} { func Call(): String = "${Turn(1)} ${self.Turn(1)}" }
            class C : Partial(), K {
                override func Turn(value: Int): String = "Int"
                override func Turn(value: Int64): String = "Int64"
            }
            func Main() {
                let k: K = C()
                let partial: Partial = C()
                Print("${k.Turn(1)} ${partial.Turn(1)} ${partial.Call()}")
            }
            """,
            "Int Int Int Int\n",
            WithLibrary);

    /// <summary>
    /// A type of the program has a method of several .NET interfaces as one method, with the parameter names of each. An override
    /// replaces them all.
    /// </summary>
    [Fact]
    public void MethodOfSeveralDotNetInterfaces_HasTheParameterNamesOfEach()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Mine : IFirstDeck, ISecondDeck { override func Play(own: Int): String }
            func F(mine: Mine) {
                mine.Load(film: "") + mine.Load(tape: "") + mine.Play(own: 1)
                mine.Eject(slot: 1, speed: 2).Length + mine.Rewind(rounds: 1).Length
                mine.Play(rate: 1)
            }
            func Main() { }
            """,
            "SILK2047 6:15: 'Mine.Play' has no parameter named 'rate'");

    /// <summary>
    /// On <c>super</c>, an abstract method of a .NET interface leaves out no default that fits.
    /// </summary>
    [Fact]
    public Task AbstractOverloadOfADotNetInterface_LeavesOutNoDefaultOnSuper()
        => AssertRunsAsync(
            """
            import System
            class A : IBlankStamp { override func Mark(value: Double): String = "A $value"
                func Calls(): String = "${super.Mark(1)}, ${super<IBlankStamp>.Mark(1)}, ${Mark(1)}" }
            struct S : IBlankStamp { override func Mark(value: Double): String = "S $value"
                func Calls(): String = "${super.Mark(1)}, ${Mark(1)}" }
            func Main() { Print(A().Calls()); Print(S().Calls()) }
            """,
            """
            IStamp 1, IStamp 1, A 1
            IStamp 1, S 1

            """,
            WithLibrary);

    /// <summary>
    /// A <c>mutating</c> member changes the struct, or the object of the interface, that it is called on. One of another interface
    /// does not matter for a default.
    /// </summary>
    [Fact]
    public Task MutatingMemberOfADotNetInterface_ChangesWhatItIsCalledOn()
        => AssertRunsAsync(
            """
            import System
            struct S(var N: Int = 0) : IWideStamp { override mutating func Mark(value: Int): String { N += value; return "S $N" } }
            struct U(var N: Int = 0) : IDisposable, IStamp { override mutating func Dispose() { N += 1 } }
            func Main() {
                var s = S()
                s.Mark(2)
                s.Mark(3)
                let boxed: IStamp = s
                boxed.Mark(1)
                Print("${s.N} ${boxed.Mark(1)} ${s.N}")
                var u = U()
                u.Dispose()
                Print("${u.N} ${u.Mark("ok")}")
            }
            """,
            """
            5 S 7 5
            1 IStamp ok

            """,
            WithLibrary);

    /// <summary>
    /// A default runs on a copy of the struct, and so do the default values of a method. They can call the
    /// <c>mutating</c> implementation of a member of a .NET interface.
    /// </summary>
    [Fact]
    public void MutatingMemberOfADotNetInterface_CannotChangeACopy()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            struct S(var N: Int = 0) : IWideStamp { override mutating func Mark(value: Int): String { N += value; return "S $N" } }
            interface ITexts : IStamp { func Text(value: String = Mark(1)): String }
            struct T(var N: Int = 0) : ITexts {
                override mutating func Mark(value: Int): String { N += value; return "T $N" }
                override func Text(value: String): String = value
            }
            struct U(var N: Int = 0) : IDisposable, IStamp { override mutating func Dispose() { N += 1 } }
            func Main() {
                S().Mark(1L)
                S().Mark("x")
                T().Text()
                T().Mark("x")
                U().Mark("ok")
            }
            """,
            "SILK2285 10:9: Calling the default 'IWideStamp.Mark' would change a copy of 'S', because its 'Mark' is 'mutating'; convert it to 'IWideStamp' first and use that value",
            "SILK2285 11:9: Calling the default 'IStamp.Mark' would change a copy of 'S', because its 'Mark' is 'mutating'; convert it to 'IStamp' first and use that value",
            "SILK2290 12:9: The default value of 'value' may change a copy of 'T', because 'T.Mark' is 'mutating'; pass an argument for it",
            "SILK2285 13:9: Calling the default 'IStamp.Mark' would change a copy of 'T', because its 'Mark' is 'mutating'; convert it to 'IStamp' first and use that value");

    /// <summary>
    /// A class that leaves out members of a .NET interface is an error that names them. A member that a .NET class or another
    /// .NET interface implements is not left out, except in an interface that makes it abstract again.
    /// </summary>
    [Fact]
    public void MembersThatAreLeftOut_AreReportedAtTheType()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : IGauge { let Level: Int = 1 }
            struct B : IDisposable
            abstract class C : IDisposable
            class D : C()
            class E : IWorldGreeter
            class F : ISilentGreeter { override let Target: String = "" }
            class G : Hermit(), IGreeter
            class H : IDisposable { func Dispose() { } }
            func Main() { Hermit().Greeting }
            """,
            "SILK2198 2:7: 'A' does not implement 'IGauge.Raise(Int, String): Int' and 'IGauge.Unit: String'",
            "SILK2122 2:24: 'Level' must be marked 'override' because it overrides 'IGauge.Level'",
            "SILK2198 3:8: 'B' does not implement 'IDisposable.Dispose()'",
            "SILK2198 5:7: 'D' does not implement 'IDisposable.Dispose()'",
            "SILK2198 7:7: 'F' does not implement 'IGreeter.Greeting: String'",
            "SILK2122 9:30: 'Dispose' must be marked 'override' because it overrides 'IDisposable.Dispose'",
            "SILK2065 10:24: The type 'Hermit' has no member named 'Greeting'");

    /// <summary>
    /// A .NET interface takes the body away from a member that a base class has only as a default, so the class must implement it
    /// again, whether it lists the interface itself, through one of Silk or beside the first. The
    /// classes below one that has been reported are not reported again.
    /// </summary>
    [Fact]
    public void DefaultOfTheBaseClassThatADotNetInterfaceTakesAway_IsLeftOut()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Silent : ISilentGreeter
            open class A : IGreeter { override let Target: String = "a" }
            open class Loud : A(), ILoudGreeter
            open class B : A(), ISilentGreeter
            class C : A(), Silent
            class D : A(), IGreeter, ISilentGreeter
            abstract class E : A(), ISilentGreeter
            class F : E()
            class G : B(), ISilentGreeter
            class H : Loud(), IMuteGreeter
            open class I : Hermit(), IGreeter
            class J : I(), ISilentGreeter
            open class K : INumberCell { override var Value: Int = 1 }
            class L : K(), IBareCell
            class M : K(), ICell, IBareCell
            func Main() { Print(B().Greeting) }
            """,
            "SILK2198 5:12: 'B' does not implement 'IGreeter.Greeting: String'",
            "SILK2198 6:7: 'C' does not implement 'IGreeter.Greeting: String'",
            "SILK2198 7:7: 'D' does not implement 'IGreeter.Greeting: String'",
            "SILK2198 9:7: 'F' does not implement 'IGreeter.Greeting: String'",
            "SILK2198 11:7: 'H' does not implement 'IGreeter.Greet(Int): String' and 'IGreeter.Greeting: String'",
            "SILK2198 13:7: 'J' does not implement 'IGreeter.Greeting: String'",
            "SILK2225 15:16: 'L' cannot inherit both 'K.Value' and 'ICell.Value' because no return type fits both",
            "SILK2225 16:23: 'M' cannot inherit both 'K.Value' and 'ICell.Value' because no return type fits both");

    /// <summary>
    /// A base class that has been reported because a member which it inherits wins over the default, but does not implement it,
    /// had no default to lose, so nothing more is reported below it. A <c>private</c> member does not win.
    /// </summary>
    [Fact]
    public void DefaultThatDoesNotRunInTheBaseClass_IsNotTakenAway()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class Number { let Greeting: Int = 1 }
            open class A : Number(), IGreeter { override let Target: String = "a" }
            class B : A(), ISilentGreeter
            abstract class C : A(), ISilentGreeter
            class D : C()
            open class Guarded { protected let Greeting: String = "g" }
            open class E : Guarded(), IGreeter { override let Target: String = "e" }
            class F : E(), ISilentGreeter
            open class Hidden { private let Greeting: Int = 1 }
            open class G : Hidden(), IGreeter { override let Target: String = "g" }
            class H : G(), ISilentGreeter
            func Main() { }
            """,
            "SILK2225 3:26: 'A' cannot inherit both 'Number.Greeting' and 'IGreeter.Greeting' because no return type fits both",
            "SILK2340 8:27: 'Guarded.Greeting' cannot implement 'IGreeter.Greeting' because it is protected; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2198 12:7: 'H' does not implement 'IGreeter.Greeting: String'");

    /// <summary>
    /// A class that implements such a member itself, or inherits it from a base class that does, or from another interface that
    /// gives it a body again, leaves nothing out.
    /// </summary>
    [Fact]
    public Task DefaultOfTheBaseClassThatADotNetInterfaceTakesAway_CanBeImplemented()
        => AssertRunsAsync(
            """
            import System
            interface Polite : ISilentGreeter {
                override var Greeting: String
                    get() = "polite"
            }
            open class A : IGreeter { override let Target: String = "a" }
            class B : A(), ISilentGreeter { override let Greeting: String = "b" }
            class C : A(), ISilentGreeter { override let IGreeter.Greeting: String = "c" }
            abstract class D : A(), ISilentGreeter { func Use(): String = Greeting }
            class E : D() { override let Greeting: String = "e" }
            class F : A(), Polite
            open class G : A() { override let Greeting: String = "g" }
            class H : G(), ISilentGreeter
            open class I : A(), IGreeter { override let IGreeter.Greeting: String = "i" }
            class J : I(), ISilentGreeter
            open class K : INumberCell { override var Value: Int = 1 }
            class L : K(), IBareCell { override var ICell.Value: Any = "l" }
            func Main() {
                Print(Clients.Greet(B()))
                Print(Clients.Greet(C()))
                Print("${Clients.Greet(E())} ${E().Use()}")
                Print(Clients.Greet(F()))
                Print(Clients.Greet(H()))
                Print(Clients.Greet(J()))
                Print("${L().Value} ${(L() as ICell).Value}")
            }
            """,
            """
            b b!b!
            c c!c!
            e e!e! e
            polite polite!polite!
            g g!g!
            i i!i!
            1 l

            """,
            WithLibrary);

    /// <summary>
    /// A type cannot have an interface that takes the body away from a member which Silk cannot declare or implement, whether a
    /// base class has the body or not, unless another interface or the .NET base class implements the member.
    /// </summary>
    [Fact]
    public void BodyOfAnUndeclarableMemberThatADotNetInterfaceTakesAway_IsReportedWithTheReason()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class A : IGreeter { override let Target: String = "a" }
            open class B : ISignals
            open class C : ISelfGuarded
            class D : A(), INamelessGreeter
            class E : B(), INoSignals
            class F : B(), INoZero
            class G : C(), IUnguarded
            class H : Hermit(), INamelessGreeter
            struct I : INoSignals
            interface J : INoSignals
            abstract class K : INoSignals
            class L : J
            class M : A(), IRenamedGreeter
            class N : A(), INamelessGreeter, IRenamedGreeter
            class O : Keeper(), IUnguarded
            func Main() { }
            """,
            "SILK2198 5:7: 'D' does not implement 'IGreeter.Nick: String?'",
            "SILK2226 6:16: 'E' cannot implement 'ISignals.Rang' because Silk cannot declare events yet",
            "SILK2226 7:16: 'F' cannot implement 'ISignals.Zero' because Silk cannot declare static abstract members yet",
            "SILK2187 8:16: Cannot extend 'IUnguarded' because its abstract member 'Guard' is not accessible",
            "SILK2198 9:7: 'H' does not implement 'IGreeter.Nick: String?'",
            "SILK2226 10:12: 'I' cannot implement 'ISignals.Rang' because Silk cannot declare events yet",
            "SILK2226 11:15: 'J' cannot implement 'ISignals.Rang' because Silk cannot declare events yet",
            "SILK2226 12:20: 'K' cannot implement 'ISignals.Rang' because Silk cannot declare events yet");

    /// <summary>An override that is not public implements nothing, so the body of the interface stays, also if Silk cannot declare the member.</summary>
    [Theory]
    [InlineData("protected")]
    [InlineData("internal")]
    public Task OverrideThatIsNotPublic_LeavesTheBodyOfAnUndeclarableMember(string visibility)
        => AssertRunsAsync(
            $$"""
            import System
            open class A { {{visibility}} open let Rank: Int = 1; {{visibility}} open func Peek(value: Int): Int = 2 }
            class B : A(), IInitRank, IDefaultIn {
                override let Rank: Int = 3
                override func Peek(value: Int): Int = 4
                func Show() = "$Rank ${Peek(5)} ${(self as IInitRank).Rank} ${(self as IDefaultIn).Peek(5)}"
            }
            func Main() { Print(B().Show()) }
            """,
            "3 4 9 5\n",
            WithLibrary);

    /// <summary>
    /// A type cannot have an interface that requires a member which Silk cannot declare yet, and the error names the member and
    /// the reason. Nothing more is reported about the type.
    /// </summary>
    [Theory]
    [InlineData("IEvent", "IEvent.Changed", "Silk cannot declare events yet")]
    [InlineData("IInherited", "IEvent.Changed", "Silk cannot declare events yet")]
    [InlineData("IIndexer", "IIndexer.subscript", "Silk cannot declare indexers yet")]
    [InlineData("IStatic", "IStatic.Zero", "Silk cannot declare static abstract members yet")]
    [InlineData("IGenericMethod", "IGenericMethod.Echo", "Silk cannot declare generic methods yet")]
    [InlineData("IInit", "IInit.Start", "Silk cannot declare 'init' setters yet")]
    [InlineData("IOut", "IOut.Find", "Silk cannot declare 'out' parameters yet")]
    [InlineData("IRef", "IRef.Grow", "Silk cannot declare 'ref' parameters yet")]
    [InlineData("IIn", "IIn.Peek", "Silk cannot declare 'in' parameters yet")]
    [InlineData("IParams", "IParams.Sum", "Silk cannot declare 'params' parameters yet")]
    [InlineData("IGenericType", "IGenericType.Values", "its signature has a generic type, which is not yet supported")]
    [InlineData("IRefStruct", "IRefStruct.Width", "its signature has a 'ref struct' type, which is not yet supported")]
    public void InterfaceWithAMemberThatSilkCannotDeclare_CannotBeImplemented(string name, string member, string reason)
        => AssertDiagnostics(
            WithLibrary,
            $$"""
            import System
            class C : Demanding.{{name}} { override func Dispose() { Missing() } }
            struct S : Demanding.{{name}}
            interface I : Demanding.{{name}}
            abstract class A : Demanding.{{name}}
            class D : A(), I
            func Main() { let value: Demanding.{{name}} = C() }
            """,
            $"SILK2226 2:11: 'C' cannot implement '{member}' because {reason}",
            $"SILK2226 3:12: 'S' cannot implement '{member}' because {reason}",
            $"SILK2226 4:15: 'I' cannot implement '{member}' because {reason}",
            $"SILK2226 5:20: 'A' cannot implement '{member}' because {reason}");

    /// <summary>
    /// The interfaces of .NET itself are examples of such members, and so is a base class with an abstract event. A .NET base
    /// class can have the member.
    /// </summary>
    [Fact]
    public void InterfacesOfDotNet_AreReportedWithTheReason()
        => AssertDiagnostics(
            WithLibrary,
            """
            class C : System.ComponentModel.INotifyPropertyChanged
            class D : System.Collections.IComparer { override func Compare(x: Any, y: Any): Int = 0 }
            class E : System.Demanding.Base()
            class F : System.Demanding.Eventful(), System.Demanding.IEvent
            class G : System.Demanding.IHidden
            class H : System.INumberOrigin { override let Value: Int = 1 }
            func Main() { }
            """,
            "SILK2226 1:11: 'C' cannot implement 'INotifyPropertyChanged.PropertyChanged' because Silk cannot declare events yet",
            "SILK2376 2:67: Parameter 'x' must accept null like that of 'IComparer.Compare'",
            "SILK2226 3:11: 'E' cannot implement 'Base.Changed' because Silk cannot declare events yet",
            "SILK2187 5:11: Cannot extend 'IHidden' because its abstract member 'Hide' is not accessible",
            "SILK2226 6:11: 'H' cannot implement 'IOrigin.Value' because its type and the type of 'INumberOrigin.Value' differ by boxing, which is not yet supported");

    /// <summary>
    /// An interface of the program extends .NET ones, and its types are used through either.
    /// </summary>
    [Fact]
    public Task InterfaceOfTheProgram_ExtendsDotNetInterfaces()
        => AssertRunsAsync(
            """
            import System
            interface Tool : IDisposable, ICloneable {
                func End() { Dispose() }
            }
            class Hammer(let Id: Int) : Tool {
                override func Dispose() { Print("hammer $Id") }
                override func Clone(): Hammer = Hammer(Id + 1)
            }
            struct Nail(let Id: Int) : Tool {
                override func Dispose() { Print("nail $Id") }
                override func Clone(): Any = Nail(Id + 1)
            }
            abstract class Part : Tool
            class Bolt : Part() {
                override func Dispose() { Print("bolt") }
                override func Clone(): Any = self
            }
            func Use(tool: Tool) {
                tool.End()
                Clients.Use(tool)
                (Clients.Copy(tool) as IDisposable).Dispose()
            }
            func Main() {
                Use(Hammer(1))
                Use(Nail(5))
                Use(Bolt())
                let any: Any = Bolt()
                Print("${any is IDisposable} ${any is ICloneable} ${Hammer(1).Clone().Id}")
            }
            """,
            """
            hammer 1
            using
            hammer 1
            hammer 2
            nail 5
            using
            nail 5
            nail 6
            bolt
            using
            bolt
            bolt
            true true 2

            """,
            WithLibrary);

    /// <summary>
    /// A subclass overrides or takes over the implementation of its base class, which is a member that it inherits.
    /// </summary>
    [Fact]
    public Task Implementation_IsInheritedOverriddenAndRepeated()
        => AssertRunsAsync(
            """
            import System
            open class Plain {
                open func Dispose() { Print("plain") }
                func Clone(): Any = "clone"
            }
            class Taken : Plain(), IDisposable, ICloneable
            open class First : IDisposable { override func Dispose() { Print("first") } }
            class Second : First() { override func Dispose() { Print("second"); super.Dispose() } }
            class Third : First(), IDisposable { override func Dispose() { Print("third") } }
            func Dispose(value: IDisposable) { value.Dispose() }
            func Main() {
                Dispose(Taken())
                Dispose(Second())
                Dispose(Third())
                Print(Clients.Copy(Taken()))
            }
            """,
            """
            plain
            second
            first
            third
            clone

            """,
            WithLibrary);

    /// <summary>
    /// A <c>mutating</c> method of a struct implements one of .NET. Through the interface it changes the boxed copy.
    /// </summary>
    [Fact]
    public Task MutatingMethodOfAStruct_ChangesTheObjectOfTheInterface()
        => AssertRunsAsync(
            """
            import System
            struct Count(var N: Int, override var Unit: String) : IDisposable, IGauge {
                override let Level: Int = 1
                override mutating func Dispose() { N += 1 }
                override func Raise(by: Int, note: String): Int = by
            }
            func Main() {
                var count = Count(0, "c")
                count.Dispose()
                let boxed: IDisposable = count
                boxed.Dispose()
                Print("${count.N} ${(boxed as Count).N}")
                let gauge: IGauge = count
                gauge.Unit += "!"
                count.Unit += "?"
                Print("${gauge.Unit} ${count.Unit}")
            }
            """,
            "1 2\nc! c?\n",
            WithLibrary);

    /// <summary>
    /// The interfaces without type parameters of .NET itself, one of which returns the other.
    /// </summary>
    [Fact]
    public Task Enumerator_IsImplemented()
        => AssertRunsAsync(
            """
            import System.Collections
            class Numbers(let Max: Int) : IEnumerable {
                override func GetEnumerator(): IEnumerator = Walk(Max)
            }
            class Walk(let Max: Int) : IEnumerator {
                var At: Int = 0
                override var Current: Any
                    get() = At
                override func MoveNext(): Bool { At += 1; return At <= Max }
                override func Reset() { At = 0 }
            }
            func Main() {
                let numbers: IEnumerable = Numbers(3)
                let walk = numbers.GetEnumerator()
                while walk.MoveNext() { Print(walk.Current) }
            }
            """,
            "1\n2\n3\n");

    /// <summary>
    /// A member that a .NET interface gives another body, or takes the body of, is overridden like any other.
    /// </summary>
    [Fact]
    public Task MemberThatADotNetInterfaceOverrides_IsOverridden()
        => AssertRunsAsync(
            """
            import System
            class Again : ISilentGreeter {
                override let Target: String = "again"
                override var Greeting: String
                    get() = "a $Target"
            }
            interface Polite : IGreeter {
                override var Greeting: String
                    get() = "p"
            }
            class Both : Polite, ILoudGreeter {
                override let Target: String = "both"
                override let Greeting: String = "b"
            }
            interface Louder : ILoudGreeter {
                override var Greeting: String
                    get() = "l $Target"
            }
            class Heir : Louder, IQuietGreeter { override let Target: String = "heir"; override let Greeting: String = "h" }
            struct Small : Louder { override let Target: String = "small" }
            func Main() {
                Print(Clients.Greet(Again()))
                Print(Clients.Greet(Both()))
                Print(Clients.Greet(Heir()))
                Print("${Clients.Greet(Small())} ${Small().Greeting}")
            }
            """,
            """
            a again a again!a again!
            b b!b!
            h h!h!
            l small l small!l small! l small

            """,
            WithLibrary);

    /// <summary>
    /// When several interfaces give a member a body, at least one of them of .NET, the type must override it. The
    /// body that a .NET interface gives the member of another cannot be used with <c>super</c> yet.
    /// </summary>
    [Fact]
    public void SeveralBodiesOfDotNetInterfaces_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Polite : IGreeter {
                override var Greeting: String
                    get() = "p"
            }
            class A : Polite, ILoudGreeter { override let Target: String = "a" }
            interface B : ILoudGreeter, Polite
            struct C : IQuietGreeter, ILoudGreeter { override let Target: String = "c" }
            open class D : IQuietGreeter { override let Target: String = "d" }
            class E : D(), ILoudGreeter
            class F : ILoudGreeter {
                override let Target: String = "f"
                func Use(): String = super.Greeting + super<ILoudGreeter>.Greeting + super.Target
            }
            func Main() { }
            """,
            "SILK2267 6:19: 'A' inherits 'Greeting' from both 'Polite' and 'ILoudGreeter'; override it to choose one",
            "SILK2267 7:29: 'B' inherits 'Greeting' from both 'ILoudGreeter' and 'Polite'; override it to choose one",
            "SILK2267 8:27: 'C' inherits 'Greeting' from both 'IQuietGreeter' and 'ILoudGreeter'; override it to choose one",
            "SILK2267 10:16: 'E' inherits 'Greeting' from both 'IQuietGreeter' and 'ILoudGreeter'; override it to choose one",
            "SILK2015 13:32: Using a member on 'super' that a .NET type implements explicitly is not yet supported by the compiler",
            "SILK2015 13:63: Using a member on 'super' that a .NET type implements explicitly is not yet supported by the compiler",
            "SILK2234 13:80: Cannot call 'IGreeter.Target' with 'super' because it is abstract");

    /// <summary>
    /// An explicit default of Silk beside what a .NET interface makes of the same member is an error also where the class has a
    /// member of that name: it is unrelated, so .NET would find several implementations, or none. The class can
    /// only implement the member explicitly, because its name is taken.
    /// </summary>
    [Fact]
    public void SeveralBodiesBesideAnUnrelatedMember_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface S : IGreeter {
                override var IGreeter.Greeting: String
                    get() = "s"
            }
            class B : S, ILoudGreeter { override let Target: String = "b"; let Greeting: Int = 1 }
            open class A : S { override let Target: String = "a"; let Greeting: Int = 1 }
            class C : A(), ISilentGreeter
            open class D { protected let Greeting: String = "d" }
            class E : D(), ILoudGreeter, S { override let Target: String = "e" }
            struct F(let Greeting: Int) : S, IQuietGreeter { override let Target: String = "f" }
            open class G : A(), ILoudGreeter
            class H : G(), IQuietGreeter
            interface T : IGreeter {
                override var IGreeter.Greeting: String
                    get() = "t"
            }
            class I : S, T { override let Target: String = "i"; let Greeting: Int = 1 }
            class J : S, ILoudGreeter { override let Target: String = "j"; func Greeting(): Int = 1 }
            interface K : S, ILoudGreeter { let Greeting: Int }
            func Main() { Print(Clients.Greet(B())); Print(B().Greeting + F(1).Greeting) }
            """,
            "SILK2267 6:14: 'B' inherits 'Greeting' from both 'S' and 'ILoudGreeter'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 8:16: 'C' inherits 'Greeting' from both 'S' and 'ISilentGreeter'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 10:30: 'E' inherits 'Greeting' from both 'ILoudGreeter' and 'S'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 11:34: 'F' inherits 'Greeting' from both 'S' and 'IQuietGreeter'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 12:21: 'G' inherits 'Greeting' from both 'S' and 'ILoudGreeter'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 18:14: 'I' inherits 'Greeting' from both 'S' and 'T'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 19:14: 'J' inherits 'Greeting' from both 'S' and 'ILoudGreeter'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 20:18: 'K' inherits 'Greeting' from both 'S' and 'ILoudGreeter'; implement it explicitly, as 'override var IGreeter.Greeting'");

    /// <summary>
    /// Such a class is right if it implements the member explicitly, or if one interface overrides it for all the others. The
    /// unrelated member stays as it is.
    /// </summary>
    [Fact]
    public Task SeveralBodiesBesideAnUnrelatedMember_CanBeSettled()
        => AssertRunsAsync(
            """
            import System
            interface S : IGreeter {
                override var IGreeter.Greeting: String
                    get() = "s"
            }
            interface T : S, ILoudGreeter {
                override var IGreeter.Greeting: String
                    get() = "t"
            }
            open class A : S { override let Target: String = "a"; let Greeting: Int = 1 }
            class B : S, ILoudGreeter {
                override let Target: String = "b"
                let Greeting: Int = 2
                override let IGreeter.Greeting: String = "explicit"
            }
            class C : A(), ISilentGreeter { override let IGreeter.Greeting: String = "again" }
            class D : T, ILoudGreeter { override let Target: String = "d"; let Greeting: Int = 3 }
            class E : A(), T
            func Main() {
                Print("${B().Greeting} ${Clients.Greet(B())}")
                Print("${C().Greeting} ${Clients.Greet(C())}")
                Print("${D().Greeting} ${Clients.Greet(D())}")
                Print("${E().Greeting} ${Clients.Greet(E())}")
            }
            """,
            """
            2 explicit explicit!explicit!
            1 again again!again!
            3 t t!t!
            1 t t!t!

            """,
            WithLibrary);

    /// <summary>
    /// Several bodies for a member that may be null, or that Silk cannot declare, beside an inherited one with its
    /// name that .NET does not take for it. A property with a setter must take null as well.
    /// </summary>
    [Fact]
    public void SeveralBodiesBesideAnInheritedMemberThatDoesNotFit_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            open class Numbered { let Nick: Int = 1; open func Peek(value: Int): Int = value }
            open class Guarded { protected open let Nick: String = "g" }
            class A : Numbered(), INamelessGreeter, INicknamedGreeter { override let Target: String = "a" }
            class D : Numbered(), IFirstIn, ISecondIn
            class G : Guarded(), INamelessGreeter, INicknamedGreeter { override let Target: String = "g"; override let Nick: String = "g" }
            open class Read { open let Text: String = "r" }
            class H : Read(), IRedNote, IBlueNote
            open class Kept { open var Text: String get() = "k" protected set(value) { } }
            class I : Kept(), IRedNote, IBlueNote
            open class NeverNull { open var Text: String = "n" }
            class J : NeverNull(), IRedNote, IBlueNote
            open class F : Nicknamed() { let Nick: Int = 1 }
            class K : F(), INamelessGreeter, INicknamedGreeter
            func Main() { }
            """,
            "SILK2225 4:23: 'A' cannot inherit both 'Numbered.Nick' and 'IGreeter.Nick' because no return type fits both",
            "SILK2226 5:33: 'D' cannot implement 'IDefaultIn.Peek' because Silk cannot declare 'in' parameters yet",
            "SILK2340 6:108: 'G.Nick' cannot implement 'IGreeter.Nick' because it is protected; implement it explicitly, as 'override let IGreeter.Nick'",
            "SILK2198 8:7: 'H' does not implement 'INote.Text: String?'",
            "SILK2198 10:7: 'I' does not implement 'INote.Text: String?'",
            "SILK2198 12:7: 'J' does not implement 'INote.Text: String?'",
            "SILK2225 14:16: 'K' cannot inherit both 'F.Nick' and 'IGreeter.Nick' because no return type fits both");

    /// <summary>
    /// An inherited member that implements the one that may be null comes before all the bodies. It need not be virtual or be null itself.
    /// </summary>
    [Fact]
    public Task SeveralBodiesOfAMemberThatMayBeNull_CanBeSettledByAnInheritedOne()
        => AssertRunsAsync(
            """
            import System
            open class Named { open let Nick: String = "named" }
            class A : Named(), INamelessGreeter, INicknamedGreeter { override let Target: String = "a" }
            abstract class B : Named(), IRenamedGreeter { override let Target: String = "b" }
            class C : B(), INicknamedGreeter
            open class D : Nameless() { open let Nick: String = "again" }
            class E : D(), INamelessGreeter, INicknamedGreeter
            open class Fixed { let Nick: String? = "fixed" }
            class F : Fixed(), IRenamedGreeter, INicknamedGreeter { override let Target: String = "f" }
            open class H { open var Text: String? = "h" }
            class I : H(), IRedNote, IBlueNote
            func Main() {
                Print(Clients.Rewrite(I(), "new"))
                Print("${Clients.NickOf(A())} ${Clients.NickOf(C())}")
                Print("${Clients.NickOf(E())} ${Clients.NickOf(F())}")
            }
            """,
            """
            new
            named named
            again fixed

            """,
            WithLibrary);

    /// <summary>
    /// A base class that leaves the member out, or has one that does not fit, is reported for that. Once it implements the
    /// member, the classes below have nothing to choose, so nothing more is reported there.
    /// </summary>
    [Fact]
    public void SeveralBodiesBelowAReportedClass_AreNotReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface S : IGreeter {
                override var IGreeter.Greeting: String
                    get() = "s"
            }
            open class A : ISilentGreeter { override let Target: String = "a" }
            class B : A(), S { let Greeting: Int = 1 }
            open class C : A(), ILoudGreeter, IQuietGreeter
            class D : C(), S
            open class Number { let Greeting: Int = 1 }
            open class E : Number(), ILoudGreeter { override let Target: String = "e" }
            class F : E(), S, IQuietGreeter
            open class G : Parrot(), ILoudGreeter
            class H : G(), S, IQuietGreeter
            interface T : IGreeter {
                override var Greeting: String
                    get() = "t"
            }
            class I : E(), T
            func Main() { }
            """,
            "SILK2198 6:12: 'A' does not implement 'IGreeter.Greeting: String'",
            "SILK2225 11:26: 'E' cannot inherit both 'Number.Greeting' and 'IGreeter.Greeting' because no return type fits both",
            "SILK2225 13:26: 'G' cannot inherit both 'Parrot.Greeting' and 'IGreeter.Greeting' because no return type fits both");

    /// <summary>
    /// What a C# base class implements for its own interface comes before every body in an interface, so there is nothing to
    /// choose, whatever members the classes of Silk have.
    /// </summary>
    [Fact]
    public Task SeveralBodiesBelowADotNetClassThatImplementsTheMember_AreNoConflict()
        => AssertRunsAsync(
            """
            import System
            interface S : IGreeter {
                override var IGreeter.Target: String
                    get() = "s"
            }
            interface T : IGreeter {
                override var IGreeter.Target: String
                    get() = "t"
            }
            open class A : Hermit() { let Target: Int = 1 }
            open class B : Hermit() { protected let Target: Int = 2 }
            class C : A(), IWorldGreeter, S
            class D : B(), S, IWorldGreeter
            class E : A(), S, T
            class F(let Target: Int) : Hermit(), IWorldGreeter, S
            func Main() {
                Print("${C().Target} ${Clients.Greet(C())}")
                Print(Clients.Greet(D()))
                Print(Clients.Greet(E()))
                Print("${F(3).Target} ${Clients.Greet(F(3))}")
            }
            """,
            """
            1 Hello, hermit Hello, hermit!Hello, hermit!
            Hello, hermit Hello, hermit!Hello, hermit!
            Hello, hermit Hello, hermit!Hello, hermit!
            3 Hello, hermit Hello, hermit!Hello, hermit!

            """,
            WithLibrary);

    /// <summary>
    /// The type can only override the member if nothing else that it has or inherits has the name. A
    /// <c>private</c> member of a base class is not inherited.
    /// </summary>
    [Fact]
    public void AdviceAboutSeveralBodies_DependsOnTheName()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface S : IGreeter {
                override var IGreeter.Greeting: String
                    get() = "s"
            }
            open class Hidden { private func Greeting(): Int = 1 }
            open class Open { protected func Greeting(name: String): Int = 1 }
            open class Outer { class Greeting }
            abstract class A : Hidden(), S, ILoudGreeter
            abstract class B : Open(), S, ILoudGreeter
            abstract class C : Outer(), S, ILoudGreeter
            abstract class D : S, ILoudGreeter { class Greeting }
            interface E : S, ILoudGreeter { func Greeting(): Int }
            func Main() { }
            """,
            "SILK2267 9:33: 'A' inherits 'Greeting' from both 'S' and 'ILoudGreeter'; override it to choose one",
            "SILK2267 10:31: 'B' inherits 'Greeting' from both 'S' and 'ILoudGreeter'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 11:32: 'C' inherits 'Greeting' from both 'S' and 'ILoudGreeter'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 12:23: 'D' inherits 'Greeting' from both 'S' and 'ILoudGreeter'; implement it explicitly, as 'override let IGreeter.Greeting'",
            "SILK2267 13:18: 'E' inherits 'Greeting' from both 'S' and 'ILoudGreeter'; implement it explicitly, as 'override var IGreeter.Greeting'");

    /// <summary>
    /// A member of the class that was meant to choose, but is not marked <c>override</c>, is reported only for that, and one
    /// whose type cannot be inferred only for its own error.
    /// </summary>
    [Fact]
    public void MemberThatWouldChooseOneOfSeveralBodies_OnlyLacksOverride()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface S : IGreeter {
                override var IGreeter.Greeting: String
                    get() = "s"
            }
            interface T : IGreeter {
                override var IGreeter.Greeting: String
                    get() = "t"
            }
            class A : S, ILoudGreeter { override let Target: String = "a"; let Greeting: String = "mine" }
            class B : S, T { override let Target: String = "b"; let Greeting = "mine" }
            class C : S, ILoudGreeter { override let Target: String = "c"; let Greeting = Undefined }
            func Main() { Print(A().Greeting + B().Greeting) }
            """,
            "SILK2122 10:68: 'Greeting' must be marked 'override' because it overrides 'IGreeter.Greeting'",
            "SILK2122 11:57: 'Greeting' must be marked 'override' because it overrides 'IGreeter.Greeting'",
            "SILK2001 12:79: The name 'Undefined' does not exist in the current context");

    /// <summary>
    /// A property without a setter whose body another .NET interface has is not abstract on <c>super</c>, so an assignment lacks
    /// only the setter. One that has no body anywhere is abstract, whatever is done with it.
    /// </summary>
    [Fact]
    public void PropertyWithoutASetterOnSuper_IsReportedAsAbstractOnlyWithoutABody()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class C : IWorldGreeter { func Use() { super.Target = "c" } }
            class D : IGreeter {
                override let Target: String = "d"
                func Use() { super.Target = "e"; super.Greeting = "f" }
            }
            struct S(var N: Int) : IWorldGreeter {
                override mutating func Greet(times: Int): String { N += 1; return super.Target }
            }
            func Main() { }
            """,
            "SILK2085 2:46: Cannot assign to 'IGreeter.Target' because it has no setter",
            "SILK2234 5:24: Cannot call 'IGreeter.Target' with 'super' because it is abstract",
            "SILK2085 5:44: Cannot assign to 'IGreeter.Greeting' because it has no setter",
            "SILK2015 8:77: Using a member on 'super' that a .NET type implements explicitly is not yet supported by the compiler");

    /// <summary>
    /// The same holds if an interface that the program cannot see takes the body away again.
    /// </summary>
    [Fact]
    public void PropertyWithoutASetterOnSuper_IsAbstractWhereAHiddenInterfaceTakesItsBodyAway()
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            import System
            internal interface Quiet : ILoudGreeter { override let Greeting: String }
            public abstract class Base : Quiet { override let Target: String = "b" }
            func Main() { }
            """,
            WithLibrary);
        AssertDiagnostics(
            library.Options,
            "import System\nabstract class C : Base(), ILoudGreeter { func Use() { super.Greeting = \"c\" } }\nfunc Main() { }",
            "SILK2234 2:62: Cannot call 'IGreeter.Greeting' with 'super' because it is abstract");
    }

    /// <summary>
    /// The type must also override a member that Silk cannot declare, so it cannot have both interfaces.
    /// One that may be null can be overridden.
    /// The types that inherit from it are not reported again.
    /// </summary>
    [Fact]
    public void SeveralBodiesThatNoProgramCanOverride_AreReportedWithTheReason()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : IGreeter, INicknamed { override let Target: String = "a" }
            class B : IDefaultIn, IFirstIn, ISecondIn
            open class C : ISelfGuarded, IGuardedTwice
            class D : C()
            class E : Sentry(), IGuardedTwice
            class F : IFirstSignals, ISecondSignals
            interface G : IFirstSignals, ISecondSignals
            class H : G
            interface I : G
            abstract class J : I
            class K : J()
            interface L : ISelfGuarded, IGuardedTwice
            struct M : L
            func Main() { }
            """,
            "SILK2267 2:21: 'A' inherits 'Nick' from both 'IGreeter' and 'INicknamed'; override it to choose one",
            "SILK2226 3:33: 'B' cannot implement 'IDefaultIn.Peek' because Silk cannot declare 'in' parameters yet",
            "SILK2226 4:30: 'C' cannot implement 'IGuarded.Guard' because it is not accessible",
            "SILK2226 6:21: 'E' cannot implement 'IGuarded.Guard' because it is not accessible",
            "SILK2226 7:26: 'F' cannot implement 'ISignals.Rang' because Silk cannot declare events yet",
            "SILK2226 7:26: 'F' cannot implement 'ISignals.Zero' because Silk cannot declare static abstract members yet",
            "SILK2226 8:30: 'G' cannot implement 'ISignals.Rang' because Silk cannot declare events yet",
            "SILK2226 8:30: 'G' cannot implement 'ISignals.Zero' because Silk cannot declare static abstract members yet",
            "SILK2226 13:29: 'L' cannot implement 'IGuarded.Guard' because it is not accessible");

    /// <summary>
    /// A class that lists again an interface which its .NET base class implements keeps that implementation, also one that no
    /// program can name. A member that a class of the program declares comes before it.
    /// </summary>
    [Fact]
    public Task InterfaceOfTheDotNetBaseClass_IsListedAgain()
        => AssertRunsAsync(
            """
            import System
            class A : Worker(), IWorker
            class B : OpenWorker(), IWorker
            class C : OddWorker(), IWorker
            interface IMine : IWorker
            class D : Worker(), IMine
            open class Middle : Worker()
            class E : Middle(), IWorker
            class F : HiddenPane(), IFramed

            open class Own : OpenWorker() { override func Work(hours: Int): String = "own $hours" }
            class G : Own()
            open class H : Own(), IWorker
            class I : H() { override func Work(hours: Int): String = "again $hours" }

            func Do(worker: IWorker): String = worker.Work(1)
            func Main() {
                Print("${Do(A())} ${A().Work(2)}")
                Print("${Do(B())} ${B().Work(2)}")
                Print("${Do(C())} ${C().Work(2)}")
                Print("${Do(D())} ${Do(E())}")
                let f = F()
                f.Area.X = 3
                let framed: IFramed = f
                framed.Area.X = 4
                Print("${f.Area.X} ${framed.Area.X}")
                Print("${Do(G())}, ${Do(H())}, ${Do(I())}")
            }
            """,
            """
            explicit 1 public 2
            explicit 1 virtual 2
            explicit 1 2
            explicit 1 explicit 1
            3 4
            explicit 1, own 1, again 1

            """,
            WithLibrary);

    /// <summary>
    /// A member of the .NET base class comes before a default, unless the class that declares it does not have the interface
    /// itself. It implements the interface when the class of the program lists it, as in C#.
    /// </summary>
    [Fact]
    public Task DefaultMember_IsReplacedByTheDotNetBaseClass()
        => AssertRunsAsync(
            """
            import System
            class A : Grump(), IGreeter
            class B : Grump(), ILoudGreeter
            class C : Optimist(), IGreeter
            class D : Optimist(), ILoudGreeter
            class E : Shy(), IGreeter
            class F : Shy(), ILoudGreeter
            class G : Bold()
            class H : Bold(), IGreeter
            class I : Bold(), ILoudGreeter
            func Say(greeter: IGreeter) { Print(greeter.Greeting) }
            func Main() { Say(A()); Say(B()); Say(C()); Say(D()); Say(E()); Say(F()); Say(G()); Say(H()); Say(I()) }
            """,
            "Grr\nGrr\nYes\nYes\nHello, shy\nHELLO, shy\nHello, shy\nBold\nBold\n",
            WithLibrary);

    /// <summary>
    /// The members that the base class implements can have types that Silk does not have, and be of kinds that it cannot
    /// declare.
    /// </summary>
    [Fact]
    public Task InterfaceOfTheDotNetBaseClass_CanHaveMembersThatSilkCannotDeclare()
        => AssertRunsAsync(
            """
            import System
            import System.Collections
            class A : Numbers(), IEnumerable
            class B : Numbers(), INumbers
            class C : System.Net.Mail.MailAddressCollection(), IEnumerable, IList
            class D : Demanding.Eventful(), Demanding.IEvent
            func Main() {
                let a: IEnumerable = A()
                let numbers = a.GetEnumerator()
                numbers.MoveNext()
                Print(numbers.Current)
                let b: INumbers = B()
                Print("${b.Name()} ${B().Name()}")
                let c: IList = C()
                Print(c.IsReadOnly)
                let d: Any = D()
                Print(d is Demanding.IEvent)
            }
            """,
            "1\nnumbers numbers\nfalse\ntrue\n",
            WithLibrary);

    /// <summary>
    /// An interface of the program that overrides .NET members requires nothing more when the .NET base class implements them,
    /// unless it adds an accessor.
    /// </summary>
    [Fact]
    public Task OverrideInAnInterface_IsImplementedByTheDotNetBaseClass()
        => AssertRunsAsync(
            """
            import System
            interface ITargeted : IGreeter { override let Target: String }
            class A : Hermit(), ITargeted
            class B : Hermit(), ISilentGreeter { override let Greeting: String = "mine" }
            func Main() {
                let a: ITargeted = A()
                Print("${a.Target} | ${a.Greeting} | ${Clients.Greet(B())}")
            }
            """,
            "hermit | Hello, hermit | mine mine!mine!\n",
            WithLibrary);

    /// <summary>
    /// The class has the interfaces of its .NET base class too, with the bodies that these give to a member or take from it.
    /// </summary>
    [Fact]
    public void BodiesInTheInterfacesOfTheDotNetBaseClass_Count()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Polite : IGreeter {
                override var Greeting: String
                    get() = "p"
            }
            interface Assignable : IGreeter { override var Target: String }
            class A : Hermit(), ISilentGreeter
            class B : QuietHermit(), ILoudGreeter
            class C : QuietHermit(), Polite
            class D : QuietHermit(), IGreeter { func Use(): String = super.Greeting }
            class E : QuietHermit(), ILoudGreeter { override let Greeting: String = "e" }
            class F : Hermit(), Assignable
            class G : Hermit(), IGreeter { func Use(): String = super.Target }
            interface Textual : ICloneable { override func Clone(): String }
            class H : Original(), Textual
            class I : Globe(), IMarsGreeter
            func Main() { }
            """,
            "SILK2198 7:7: 'A' does not implement 'IGreeter.Greeting: String'",
            "SILK2267 8:26: 'B' inherits 'Greeting' from both 'IQuietGreeter' and 'ILoudGreeter'; override it to choose one",
            "SILK2267 9:26: 'C' inherits 'Greeting' from both 'IQuietGreeter' and 'Polite'; override it to choose one",
            "SILK2015 10:64: Using a member on 'super' that a .NET type implements explicitly is not yet supported by the compiler",
            "SILK2198 12:7: 'F' does not implement 'Assignable.Target: String'",
            "SILK2315 13:59: 'Hermit' implements 'IGreeter.Target' only for 'IGreeter'; convert 'self' to 'IGreeter' first",
            "SILK2198 15:7: 'H' does not implement 'Textual.Clone(): String'",
            "SILK2267 16:20: 'I' inherits 'Target' from both 'IWorldGreeter' and 'IMarsGreeter'; override it to choose one");

    /// <summary>
    /// Silk does not support implementing a <c>protected</c> or <c>internal</c> member of an interface, also not a
    /// <c>protected</c> accessor beside a public one. In C#, a public member implements a <c>protected</c> one.
    /// </summary>
    [Fact]
    public void InterfaceWithAnInaccessibleAbstractMember_CannotBeImplemented()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : IGuarded { override func Guard() { } }
            struct B : IGuarded
            interface C : IGuarded
            class D : Sentry(), IGuarded
            class E : ISecret
            class F : IGuardedSetter { override var Value: Int = 1 }
            class G : Fence(), IGuarded
            func Main() { }
            """,
            "SILK2187 2:11: Cannot extend 'IGuarded' because its abstract member 'Guard' is not accessible",
            "SILK2187 3:12: Cannot extend 'IGuarded' because its abstract member 'Guard' is not accessible",
            "SILK2187 4:15: Cannot extend 'IGuarded' because its abstract member 'Guard' is not accessible",
            "SILK2187 6:11: Cannot extend 'ISecret' because its abstract member 'Secret' is not accessible",
            "SILK2187 7:11: Cannot extend 'IGuardedSetter' because its abstract member 'Value' is not accessible",
            "SILK2187 8:20: Cannot extend 'IGuarded' because its abstract member 'Guard' is not accessible");

    /// <summary>
    /// A member that another interface gives a body is not required, whatever its visibility is.
    /// </summary>
    [Fact]
    public Task InaccessibleMemberThatAnotherInterfaceImplements_IsNotRequired()
        => AssertRunsAsync(
            """
            import System
            class A : ISelfGuarded
            struct B : ISelfGuarded
            interface I : IGuarded, ISelfGuarded
            class C : I
            class D : IOpenSecret, ISecret
            struct E : IOpenSecret
            class F : Keeper(), IGuardedTwice
            func Main() {
                let objects: Any = A()
                let boxed: Any = B()
                let other: Any = C()
                Print("${objects is IGuarded} ${boxed is IGuarded} ${other is IGuarded}")
                Print("${ISecret.Read(D())} ${ISecret.Read(E())}")
            }
            """,
            "true true true\nopen open\n",
            WithLibrary);

    /// <summary>
    /// A <c>sealed</c> member of a C# interface has a body that nothing can replace.
    /// </summary>
    [Fact]
    public Task SealedMemberOfAnInterface_IsInherited()
        => AssertRunsAsync(
            """
            import System
            open class Base { func Shout(): String = "base" }
            class A : ILabeled { override func Name(): String = "a" }
            class B : Base(), ILabeled { override func Name(): String = "b" }
            func Main() {
                Print("${A().Shout()} ${A().Label}")
                let b: ILabeled = B()
                Print("${B().Shout()} ${b.Shout()} ${B().Label}")
            }
            """,
            "a! <a>\nbase b! <b>\n",
            WithLibrary);

    /// <summary>
    /// No member can override or hide a member of an interface that is <c>sealed</c>, an event or <c>static virtual</c>.
    /// </summary>
    [Fact]
    public void MembersThatNothingCanOverride_AreReportedWithTheReason()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : ILabeled {
                override func Name(): String = "a"
                override func Shout(): String = "a"
            }
            class B(override let Label: String) : ILabeled { override func Name(): String = "b" }
            interface C : ILabeled { override func Shout(): String }
            class D : ISignals { override var Rang: Int = 1 }
            class E : ISignals { let Rang: Int = 1 }
            class F : ISignals { override func Zero(): Int = 1 }
            class G : ISignals { func Zero(): Int = 1 }
            func Main() { }
            """,
            "SILK2226 4:19: 'A' cannot implement 'ILabeled.Shout' because it is not virtual in .NET",
            "SILK2226 6:22: 'B' cannot implement 'ILabeled.Label' because it is not virtual in .NET",
            "SILK2226 7:40: 'C' cannot implement 'ILabeled.Shout' because it is not virtual in .NET",
            "SILK2196 8:35: Cannot override 'ISignals.Rang' because Silk cannot declare events yet",
            "SILK2129 9:26: 'Rang' would hide the inherited event 'ISignals.Rang'",
            "SILK2196 10:36: Cannot override 'ISignals.Zero' because Silk cannot declare static abstract members yet");

    /// <summary>
    /// A member of the .NET base class implements one of an interface that it does not have only when it is virtual and has the
    /// same type and accessors. A bridge calls one that differs less.
    /// </summary>
    [Fact]
    public Task InheritedDotNetMembers_ImplementAnInterfaceThatTheirClassDoesNotHave()
        => AssertRunsAsync(
            """
            import System
            class A : LooseCopier(), ICloneable
            class B : Mailbox(), ILetter { override var Letter: String = "b" }
            func Main() {
                let a: ICloneable = A()
                let b: ILetter = B()
                b.Letter += "!"
                Print("${a.Clone()} ${b.Letter}")
            }
            """,
            "loose b!\n",
            WithLibrary);

    /// <summary>
    /// Where a <c>protected</c> member hides a <c>public</c> one that does not fit, its visibility is not the only reason.
    /// </summary>
    [Fact]
    public void ProtectedMemberThatHidesAPublicOne_IsNotNamedAsTheReason()
        => AssertDiagnostics(
            WithLibrary,
            "import System\ninterface I { func Play(): Int = 1 }\nclass C : SecretTape(), I\nfunc Main() { }",
            "SILK2198 3:7: 'C' does not implement 'I.Play(): Int'");

    /// <summary>
    /// The parameter types are those of the interface member where Silk has no name for those of the generic base class.
    /// </summary>
    [Fact]
    public void ProtectedOverloadOfAGenericClass_IsNamedWithTheTypesOfTheInterface()
        => AssertDiagnostics(
            WithLibrary,
            "import System\ninterface I { func Weigh(item: Int): Int = 1 }\nclass C : NumberScale(), I\nfunc Main() { }",
            "SILK2340 3:26: 'Scale.Weigh(Int)' cannot implement 'I.Weigh(Int)' because it is protected; implement it explicitly, as 'override func I.Weigh'");

    /// <summary>
    /// A property that cannot be read, or only by subclasses, does not implement one that can.
    /// </summary>
    [Fact]
    public void InheritedPropertyWithoutAGetter_DoesNotImplementOneThatCanBeRead()
        => AssertDiagnostics(
            WithLibrary,
            "import System\nclass A : Mailbox(), ILetter\nclass B : Dropbox(), ILetter\nfunc Main() { }",
            "SILK2198 2:7: 'A' does not implement 'ILetter.Letter: String'",
            "SILK2198 3:7: 'B' does not implement 'ILetter.Letter: String'");

    /// <summary>
    /// A member that a generic .NET class overrides or declares implements one of an interface where the emitted code need not
    /// name that class: .NET matches the two itself, or a bridge calls the method that the generic class overrides.
    /// </summary>
    [Fact]
    public Task MembersOfAGenericDotNetClass_ImplementThoseOfAnInterface()
        => AssertRunsAsync(
            """
            import System
            interface Labelled { func Label(): String; var Volts: Int; var Level: Int }
            interface Defaults { func Label(): String = "default"; func Stop(delay: Int): String = "default" }
            class A : Radio(), Labelled, Defaults
            interface General { func Open(): Any; let Plug: Any }
            interface Own { func Test(): String; var Width: Int }
            abstract class Base : Wire(), General
            class B : Base(), Own
            class C : WideWire(), Own
            interface Sender { func Send(count: Int = 7): String }
            class D : Wire(), Sender
            class E : Hero(), IGreeter
            interface Opener : General { override func Open(): String = "default"; override let Plug: String }
            class F : Wire(), Opener
            interface Taker { func Take(item: Int): Any }
            class G : Desk(), Taker
            interface Greeted { let Greeting: String }
            class H : Sleeper(), IGreeter, Greeted
            interface Counter { func Count(item: Int): Int }
            class I : IntTally(), Counter
            func Show(own: Own) { own.Width += 1; Print("${own.Test()} ${own.Width}") }
            func Main() {
                let a: Labelled = A()
                a.Volts += 1
                a.Level = 1
                Print("${a.Label()} ${A().Label()} ${a.Volts} ${a.Level}")
                let defaults: Defaults = A()
                Print("${defaults.Label()} ${defaults.Stop(1)}")
                let b: General = B()
                Print("${b.Open()} ${b.Plug}")
                Show(B())
                Show(C())
                let d: Sender = D()
                Print("${d.Send()} ${D().Send()} ${D().Send(1)}")
                let e: IGreeter = E()
                Print(e.Greeting)
                let f: Opener = F()
                Print("${f.Open()} ${f.Plug} ${(f as General).Open()} ${(f as General).Plug}")
                let g: Taker = G()
                Print(g.Take(4))
                let h = H()
                Print("${(h as IGreeter).Greeting} ${(h as Greeted).Greeting}")
                let i: Counter = I()
                Print(i.Count(1))
            }
            """,
            """
            Machine.Label Machine.Label 231 112
            Machine.Label Radio.Stop 1
            Cable.Open Cable.Plug
            Cable.Test 3
            Cable.Test 210
            Cable.Send 7 Cable.Send 7 Cable.Send 1
            Brave
            Cable.Open Cable.Plug Cable.Open Cable.Plug
            Plank.Take 4
            psst Murmur
            2

            """,
            WithLibrary);

    /// <summary>
    /// Such a member is an error if the emitted code would have to name the generic class, or if its signature uses the type
    /// parameter. One that does not fit is reported as for any other class.
    /// </summary>
    [Fact]
    public void MembersOfAGenericDotNetClass_ThatNeedItsName_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Closer { func Close(): String }
            interface Closing { func Close(): String = "default" }
            class A : Wire(), Closer, Closing
            class B : Wire(), Closing
            interface Long { let Length: Int }
            class C : Wire(), Long
            interface General { func Test(): Any }
            class D : Wire(), General
            interface Cored { let Core: Int }
            class E : Wire(), Cored
            interface Wrapper { func Wrap(value: Int): String }
            class F : Wire(), Wrapper
            interface Stranded { func Strands(): Any }
            class G : Wire(), Stranded
            class H : Mouse(), IGreeter
            abstract class I : Wire(), Closer
            class J : I()
            interface Tagged { func Tag(): String }
            class K : Wire(), Tagged
            interface Numbered { func Test(): Int }
            class L : Wire(), Numbered
            func Main() { }
            """,
            "SILK2068 4:19: 'Cable.Close' needs generic types, which is not yet supported by the compiler",
            "SILK2068 5:19: 'Cable.Close' needs generic types, which is not yet supported by the compiler",
            "SILK2068 7:19: 'Cable.Length' needs generic types, which is not yet supported by the compiler",
            "SILK2068 9:19: 'Cable.Test' needs generic types, which is not yet supported by the compiler",
            "SILK2068 11:19: 'Cable.Core' needs generic types, which is not yet supported by the compiler",
            "SILK2068 13:19: 'Cable.Wrap' needs generic types, which is not yet supported by the compiler",
            "SILK2068 15:19: 'Cable.Strands' needs generic types, which is not yet supported by the compiler",
            "SILK2068 16:20: 'Quiet.Greeting' needs generic types, which is not yet supported by the compiler",
            "SILK2068 18:7: 'Cable.Close' needs generic types, which is not yet supported by the compiler",
            "SILK2198 20:7: 'K' does not implement 'Tagged.Tag(): String'",
            "SILK2225 22:19: 'L' cannot inherit both 'Cable.Test' and 'Numbered.Test' because no return type fits both");

    /// <summary>
    /// The same holds for a member that an interface overrides, with or without a body: a call through that interface runs the
    /// implementation of the overridden one, which is what needs the bridge.
    /// </summary>
    [Fact]
    public void MembersOfAGenericDotNetClass_ThatNeedItsNameForAnOverriddenMember_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Closer { func Close(): String; let Length: Int }
            interface Default : Closer {
                override func Close(): String = "default"
                override var Length: Int
                    get() = 77
            }
            interface Abstract : Closer { override func Close(): String; override let Length: Int }
            class A : Wire(), Default
            class B : Wire(), Abstract
            interface General { func Test(): Any }
            interface Special : General { override func Test(): String }
            class C : Wire(), Special
            interface Greeter : IGreeter { override let Greeting: String }
            abstract class Base : Mouse(), Greeter
            class D : Base()
            func Main() { }
            """,
            "SILK2068 9:19: 'Cable.Close' needs generic types, which is not yet supported by the compiler",
            "SILK2068 9:19: 'Cable.Length' needs generic types, which is not yet supported by the compiler",
            "SILK2068 10:19: 'Cable.Close' needs generic types, which is not yet supported by the compiler",
            "SILK2068 10:19: 'Cable.Length' needs generic types, which is not yet supported by the compiler",
            "SILK2068 13:19: 'Cable.Test' needs generic types, which is not yet supported by the compiler",
            "SILK2068 16:7: 'Quiet.Greeting' needs generic types, which is not yet supported by the compiler");

    /// <summary>
    /// A bridge does not call a method that the one of the generic class only hides, and .NET would not match the one that the
    /// binder finds if another has the same parameters for the type arguments.
    /// </summary>
    [Fact]
    public void MembersOfAGenericDotNetClass_ThatAreNotTheOneThatRuns_AreReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Picker { func Pick(item: Int): Any }
            class A : Desk(), Picker
            interface Storage { func Store(item: Int): String }
            class B : Desk(), Storage
            func Main() { }
            """,
            "SILK2068 3:19: 'Plank.Pick' needs generic types, which is not yet supported by the compiler",
            "SILK2068 5:19: 'Rack.Store' needs generic types, which is not yet supported by the compiler");

    /// <summary>
    /// If the .NET base class implements only one accessor of an interface property, the class needs a bridge for both, so that
    /// they belong to one property.
    /// </summary>
    [Fact]
    public void PropertyOfAGenericDotNetClass_WithOneAccessorThatIsImplemented_IsReported()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface Audible : IVolume { override var Volume: Int }
            class A : Knob(), IVolume
            class B : Knob(), Audible
            class C : Slider(), IVolume
            class D : Slider(), Audible
            func Main() { }
            """,
            "SILK2068 3:19: 'Dimmer.Volume' needs generic types, which is not yet supported by the compiler",
            "SILK2068 4:19: 'Dimmer.Volume' needs generic types, which is not yet supported by the compiler",
            "SILK2068 5:21: 'Fader.Volume' needs generic types, which is not yet supported by the compiler",
            "SILK2068 6:21: 'Fader.Volume' needs generic types, which is not yet supported by the compiler");

    /// <summary>
    /// C# declares a default value in the class and in the interface. A call has that of its receiver's type.
    /// </summary>
    [Fact]
    public Task DefaultValuesOfTheDotNetBaseClass_ComeBeforeThoseOfItsInterface()
        => AssertRunsAsync(
            """
            import System
            class A : Service(), IService
            class B : Service(), IService { override func Serve(count: Int): String = "b $count" }
            class C : IService { override func Serve(count: Int): String = "c $count" }
            class D : PlainService(), IService { override func Serve(count: Int): String = "d $count" }
            class E : PlainService(), IService
            func Main() {
                Print("${A().Serve()}, ${B().Serve()}, ${C().Serve()}, ${D().Serve()}, ${E().Serve()}")
                Print("${Service.Use(A())}, ${Service.Use(B())}, ${Service.Use(C())}, ${Service.Use(D())}")
            }
            """,
            "service 9, b 9, c 4, d 4, plain 4\nservice 4, b 4, c 4, d 4\n",
            WithLibrary);

    /// <summary>
    /// A .NET base class that does not have the interface does not repeat the default value of the interface. One that has it but
    /// declares no default value leaves that of the interface.
    /// </summary>
    [Fact]
    public void DefaultValuesOfTheDotNetBaseClassAndOfAnotherInterface_AreAnError()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            class A : Server(), IService
            class B : Server(), IService { override func Serve(count: Int): String = "b" }
            interface IServing { func Serve(count: Int = 4): String }
            class C : PlainService(), IService, IServing { override func Serve(count: Int): String = "c" }
            func Main() { }
            """,
            "SILK2268 2:21: 'Serve' takes default values from both 'Server.Serve' and 'IService.Serve'; only one of them may declare defaults",
            "SILK2268 3:46: 'Serve' takes default values from both 'Server.Serve' and 'IService.Serve'; only one of them may declare defaults",
            "SILK2268 5:62: 'Serve' takes default values from both 'IService.Serve' and 'IServing.Serve'; only one of them may declare defaults");

    /// <summary>
    /// The bodies of C# interfaces run on a struct through <c>super</c>.
    /// </summary>
    [Fact]
    public Task DefaultMembers_RunOnSuperInAStruct()
        => AssertRunsAsync(
            """
            import System
            struct S(override let Target: String) : IGreeter {
                override var Greeting: String
                    get() = "<${super.Greeting}>"
                func Use(): String = super.Greet(1)
            }
            func Main() { Print("${Clients.Greet(S("s"))} ${S("t").Use()}") }
            """,
            "<Hello, s> <Hello, s>!<Hello, s>! <Hello, t>!\n",
            WithLibrary);

    /// <summary>
    /// A default setter of a C# interface can be used on any struct that is <c>readonly</c>, and no copy
    /// of the struct is stored back, because the setter does not change it. A copy of any other struct is.
    /// </summary>
    [Fact]
    public Task DefaultSetter_CanBeUsedOnAnyReadOnlyStruct()
        => AssertRunsAsync(
            """
            import System
            struct S(let N: Int) : IMixer {
                func Use() { Gain = N; self.Gain += 1; super.Gain = 9 }
            }
            struct M(var N: Int) : IMixer
            class Box(s: S) {
                let Fixed: S = s
                var It: S = s
                    set(value) { Print("It"); field = value }
                var Other: M = M(1)
                    set(value) { Print("Other"); field = value }
            }
            func Change(s: S) { s.Gain = 3 }
            func Main() {
                let s = S(7)
                s.Gain = 5
                s.Gain += 5
                s.Use()
                S(8).Gain = 2
                Change(s)
                s.Mark.X = 6
                let box = Box(s)
                box.Fixed.Gain = 10
                box.It.Gain = 11
                box.It.Gain += 11
                box.It.Mark.X = 12
                box.Other.Gain = 13
                box.Other.Mark.X = 14
            }
            """,
            """
            gain 5
            gain 6
            gain 7
            gain 2
            gain 9
            gain 2
            gain 3
            mark 6 2
            gain 10
            gain 11
            gain 12
            mark 12 2
            gain 13
            Other
            mark 14 2
            Other

            """,
            WithLibrary);

    /// <summary>
    /// A .NET interface can extend a constructed one, which Silk does not have, and implement its members.
    /// </summary>
    [Fact]
    public Task InterfaceThatExtendsAConstructedOne_IsImplemented()
        => AssertRunsAsync(
            """
            import System
            class A : IWords { override func Count(): Int = 3 }
            func Main() {
                let words: IWords = A()
                Print("${words.Count()} ${Clients.Supply(words)}")
            }
            """,
            "3 word\n",
            WithLibrary);

    /// <summary>
    /// Of two properties that an interface inherits, a use has the one whose type fits the other, also if that one is of .NET.
    /// </summary>
    [Fact]
    public Task PropertyOfADotNetInterfaceWithAMoreSpecificType_IsTheOneToUse()
        => AssertRunsAsync(
            """
            import System
            interface Own { let Title: Any }
            interface First : Own, ITitled
            interface Second : ITitled, Own
            class A(override let Title: String) : First, Second
            func Show(first: First, second: Second) {
                let title: String = first.Title
                let other: String = second.Title
                Print("$title $other")
            }
            func Main() { Show(A("a"), A("b")) }
            """,
            "a b\n",
            WithLibrary);

    /// <summary>
    /// Members of two unrelated .NET interfaces are ambiguous on a type of the program that has both, also by simple name.
    /// </summary>
    [Fact]
    public void MembersOfTwoInterfaces_AreAmbiguousOnATypeOfTheProgram()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System
            interface I : IClock, ICalendar {
                func Use() { Print(DayOfWeek) }
                func Compare(): Bool = DayOfWeek.Monday == self.DayOfWeek
            }
            func F(i: I) { i.Tell(); i.DayOfWeek.Missing }
            func Main() { }
            """,
            "SILK2227 3:24: 'DayOfWeek' is ambiguous between 'IClock.DayOfWeek' and 'ICalendar.DayOfWeek'; convert the value to one of these interfaces first",
            "SILK2227 4:28: 'DayOfWeek' is ambiguous between 'IClock.DayOfWeek' and 'ICalendar.DayOfWeek'; convert the value to one of these interfaces first",
            "SILK2227 4:53: 'DayOfWeek' is ambiguous between 'IClock.DayOfWeek' and 'ICalendar.DayOfWeek'; convert the value to one of these interfaces first",
            "SILK2227 6:18: 'Tell' is ambiguous between 'IClock.Tell' and 'ICalendar.Tell'; convert the value to one of these interfaces first",
            "SILK2227 6:28: 'DayOfWeek' is ambiguous between 'IClock.DayOfWeek' and 'ICalendar.DayOfWeek'; convert the value to one of these interfaces first");

    /// <summary>
    /// A member that implements a .NET one follows the same rules as for a Silk interface.
    /// </summary>
    [Theory]
    [InlineData("class C : Hidden(), IDisposable; open class Hidden { protected func Dispose() { } }", "SILK2340 2:21: 'Hidden.Dispose' cannot implement 'IDisposable.Dispose' because it is protected; implement it explicitly, as 'override func IDisposable.Dispose'")]
    [InlineData("class C : Wrong(), IDisposable; open class Wrong { func Dispose(): Int = 1 }", "SILK2225 2:20: 'C' cannot inherit both 'Wrong.Dispose' and 'IDisposable.Dispose' because no return type fits both")]
    [InlineData("class C : IDisposable { override protected func Dispose() { } }", "SILK2163 2:34: 'Dispose' must be 'public' like 'IDisposable.Dispose'")]
    [InlineData("class C : IDisposable { override func Dispose(x: Int) { } }", "SILK2125 2:39: 'Dispose(Int)' overrides nothing; 'IDisposable' declares 'Dispose()'")]
    [InlineData("class C : IDisposable { let Dispose: Int = 1 }", "SILK2129 2:29: 'Dispose' would hide the inherited method 'IDisposable.Dispose'")]
    [InlineData("interface C : IDisposable { func Dispose() }", "SILK2122 2:34: 'Dispose' must be marked 'override' because it overrides 'IDisposable.Dispose'")]
    [InlineData("interface C : IA, IGauge; interface IA { func Raise(by: Int = 7, note: String): Int }; func F(c: C) { c.Raise(note: \"\") }", "SILK2227 2:105: 'Raise' is ambiguous between 'IA.Raise' and 'IGauge.Raise'; convert the value to one of these interfaces first")]
    [InlineData("class C(let N: Int) : IGreeter { override let Target: String\ninit { Print(Greeting); Target = \"\" } }", "SILK2144 3:14: 'Greeting' cannot be used until property 'Target' is assigned")]
    [InlineData("class C : ISummer { func Sum(vararg numbers: Int): Int = 5 }", "SILK2015 2:30: A 'vararg' parameter is not yet supported by the compiler")]
    public void WrongImplementation_IsReported(string declaration, params string[] errors)
        => AssertDiagnostics(WithLibrary, $"import System\n{declaration}\nfunc Main() {{ }}", errors);

    /// <summary>
    /// A type does not inherit the static members of its interfaces, which are used through the interface.
    /// </summary>
    [Fact]
    public void StaticMembersOfAnInterface_AreNotInherited() => AssertDiagnostics(
        WithLibrary,
        """
        class C : IStaticDeck { func T() { self.Count; self.Name(1) } }
        struct S(let N: Int) : IStaticDeck
        func Main() {
            Print(IStaticDeck.Count + IStaticDeck.Name(1).Length)
            C.Count; C().Count; S(1).Count
            C.Name(1); S(1).Name(1)
        }
        """,
        "SILK2065 1:41: The type 'C' has no member named 'Count'",
        "SILK2065 1:53: The type 'C' has no member named 'Name'",
        "SILK2065 5:7: The type 'C' has no member named 'Count'",
        "SILK2065 5:18: The type 'C' has no member named 'Count'",
        "SILK2065 5:30: The type 'S' has no member named 'Count'",
        "SILK2065 6:7: The type 'C' has no member named 'Name'",
        "SILK2065 6:21: The type 'S' has no member named 'Name'");

    /// <summary>
    /// An event of a .NET interface is found on the types that inherit it, so the error says why it cannot be used.
    /// </summary>
    [Fact]
    public void EventOfAnInterface_IsNamedAsNotSupported() => AssertDiagnostics(
        WithLibrary,
        """
        import System
        class C : ISignals { func T() { self.Rang; super.Rang } }
        interface D : ISignals
        func Use(d: D) { C().Rang; d.Rang }
        func Main() { }
        """,
        "SILK2068 2:38: 'ISignals.Rang' needs events, which is not yet supported by the compiler",
        "SILK2068 2:50: 'ISignals.Rang' needs events, which is not yet supported by the compiler",
        "SILK2068 4:22: 'ISignals.Rang' needs events, which is not yet supported by the compiler",
        "SILK2068 4:30: 'ISignals.Rang' needs events, which is not yet supported by the compiler");

    /// <summary>
    /// A subclass in another assembly that can be created must implement the interface members that an abstract class leaves out,
    /// also where a class between the two is abstract. Those of an interface that the program cannot use
    /// are members of the class.
    /// </summary>
    [Fact]
    public void MembersThatAnAbstractClassOfALibraryLeavesOut_AreReported()
    {
        using var library = new SilkLibrary("Shapes", AbstractShapes);
        AssertDiagnostics(
            library.Options,
            """
            import Shapes
            class A : Shape()
            class B : Shape(), Sized
            class C : Handle()
            abstract class Base : Shape()
            class D : Base()
            open class E : Named()
            class F : E()
            class G : Shape(), Sized { override func Area(): Int = 1 }
            class H : Shape() { func Area(): Int = 1 }
            class I : Both()
            class J : Shape(), System.IDisposable
            class K : E(), Sized
            class L : Shape() { override let Name: String = "L"; override func Area(size: Int): Int = size }
            class M : Quiet() { override func Hush(): Int = 1 }
            func Main() { }
            """,
            "SILK2198 2:7: 'A' does not implement 'Sized.Area(): Int', 'Sized.Name: String' and 'Sized.Width: Int'",
            "SILK2198 3:7: 'B' does not implement 'Sized.Area(): Int', 'Sized.Name: String' and 'Sized.Width: Int'",
            "SILK2198 4:7: 'C' does not implement 'IDisposable.Dispose()'",
            "SILK2198 6:7: 'D' does not implement 'Sized.Area(): Int', 'Sized.Name: String' and 'Sized.Width: Int'",
            "SILK2198 7:12: 'E' does not implement 'Sized.Area(): Int' and 'Sized.Width: Int'",
            "SILK2198 9:7: 'G' does not implement 'Sized.Name: String' and 'Sized.Width: Int'",
            "SILK2198 10:7: 'H' does not implement 'Sized.Name: String' and 'Sized.Width: Int'",
            "SILK2122 10:26: 'Area' must be marked 'override' because it overrides 'Sized.Area'",
            "SILK2198 11:7: 'I' does not implement 'Both.Own()', 'IDisposable.Dispose()', 'Sized.Area(): Int', 'Sized.Name: String' and 'Sized.Width: Int'",
            "SILK2198 12:7: 'J' does not implement 'IDisposable.Dispose()', 'Sized.Area(): Int', 'Sized.Name: String' and 'Sized.Width: Int'",
            "SILK2198 14:7: 'L' does not implement 'Sized.Width: Int'",
            "SILK2125 14:68: 'Area(Int)' overrides nothing; 'Sized' declares 'Area()'",
            "SILK2198 15:7: 'M' does not implement 'Quiet.Whisper(): Int'");
    }

    /// <summary>
    /// A class of a second library implements a member that one of the first leaves out, whether a subclass can override that
    /// further or not.
    /// </summary>
    [Fact]
    public async Task MembersThatAnAbstractClassOfALibraryLeavesOut_CanBeImplementedByOneOfAnother()
    {
        using var library = new SilkLibrary("Shapes", AbstractShapes);
        using var second = new SilkLibrary(
            "Boxes",
            """
            namespace Boxes
            import Shapes

            public abstract class Box : Shape() {
                override func Area(): Int = 8
                override let Name: String = "Box"
                override var Width: Int = 80
            }
            public abstract class Crate : Shape() {
                final override func Area(): Int = 9
                final override let Name: String = "Crate"
                final override var Width: Int = 90
            }
            func Main() { }
            """,
            library.Options);
        await AssertRunsAsync(
            """
            import Shapes
            import Boxes
            class A : Box()
            class B : Box(), Sized
            class C : Crate(), Sized
            class D : Crate()
            class E : Box() { override func Area(): Int = 1 }
            func Main() { Print(A().Show()); Print(B().Show()); Print(C().Show()); Print(D().Show()); Print(E().Show()) }
            """,
            "Box 8 80\nBox 8 80\nCrate 9 90\nCrate 9 90\nBox 1 80\n",
            second.Options);
    }

    /// <summary>
    /// The subclass implements them itself, explicitly, through an inherited member or with a default of another interface, and
    /// need not implement those that a class of the library implements in one of these ways.
    /// </summary>
    [Fact]
    public async Task MembersThatAnAbstractClassOfALibraryLeavesOut_AreImplementedInEveryWay()
    {
        using var library = new SilkLibrary("Shapes", AbstractShapes);
        await AssertRunsAsync(
            """
            import Shapes
            class A : Shape(), Sized {
                override func Area(): Int = 1
                override let Name: String = "A"
                override var Width: Int = 10
            }
            class B : Named(), Sized {
                override func Sized.Area(): Int = 2
                override var Sized.Width: Int = 20
            }
            abstract class Base : Shape() {
                override func Area(): Int = 3
                override let Name: String = "Base"
                override var Width: Int = 30
            }
            class C : Base(), Sized
            interface Own : Sized {
                override func Area(): Int = 4
                override var Name: String
                    get() = "Own"
                override var Width: Int
                    get() = 40
                    set(value) { }
            }
            class D : Shape(), Own
            class E : Lent()
            class F : Defaulted()
            class G : Finished()
            class H : Lent(), Sized
            class I : Finished(), Sized
            func Main() {
                Print(A().Show())
                Print(B().Show())
                Print(C().Show())
                Print(D().Show())
                Print(E().Show())
                Print(F().Show())
                Print(G().Show())
                Print(H().Show())
                Print(I().Show())
            }
            """,
            """
            A 1 10
            Named 2 20
            Base 3 30
            Own 4 40
            Parts 5 50
            Given 6 60
            Explicit 7 70
            Parts 5 50
            Explicit 7 70

            """,
            library.Options);
    }

    private const string AbstractShapes = """
        namespace Shapes

        public interface Sized {
            func Area(): Int
            let Name: String
            var Width: Int
            func Text(): String = "$Name ${Area()} $Width"
        }
        public abstract class Shape : Sized {
            func Show(): String = (self as Sized).Text()
        }
        public abstract class Handle : System.IDisposable
        internal interface Secret { func Hush(): Int }
        internal class Vault {
            interface Inner { func Whisper(): Int }
        }
        public abstract class Quiet : Secret, Vault.Inner
        public abstract class Named : Shape(), Sized { override let Name: String = "Named" }
        public abstract class Both : Shape(), System.IDisposable { abstract func Own() }
        public open class Parts { func Area(): Int = 5; open let Name: String = "Parts"; var Width: Int = 50 }
        public abstract class Lent : Parts(), Sized { func Show(): String = (self as Sized).Text() }
        public interface Given : Sized {
            override func Area(): Int = 6
            override var Name: String
                get() = "Given"
            override var Width: Int
                get() = 60
                set(value) { }
        }
        public abstract class Defaulted : Shape(), Given
        public abstract class Explicit : Shape(), Sized {
            override func Sized.Area(): Int = 7
            override let Sized.Name: String = "Explicit"
            override var Sized.Width: Int = 70
        }
        public abstract class Finished : Explicit()
        func Main() { }
        """;
}
