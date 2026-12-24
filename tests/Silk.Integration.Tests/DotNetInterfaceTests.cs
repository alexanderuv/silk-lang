using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes, structs and interfaces of a program that have interfaces of .NET (rules 4.9 to 4.10.5 and 10.5.4).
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
    /// and a constructor property. The inherited members can be virtual or not, of the program or of .NET (rule 4.10).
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
    /// The default members of a C# interface need not be implemented, and are used on the class or struct and in it (rule
    /// 4.10.3). An override takes the place of one, also for C#.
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
    /// One member implements an interface member and the more general one that it hides (rule 4.9.1).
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
    /// A default runs on a copy of a struct, so one that may call a <c>mutating</c> member is an error (rule 4.4.1.2).
    /// </summary>
    [Fact]
    public void DefaultThatMayChangeACopyOfAStruct_IsAnError()
        => AssertDiagnostics(
            WithLibrary,
            """
            struct S(override var Target: String) : System.IGreeter {
                override mutating func Greet(times: Int): String { Target = "x"; return Target }
            }
            func Main() {
                var s = S("a")
                s.Greeting
            }
            """,
            "SILK2285 6:7: Calling the default 'IGreeter.Greeting' would change a copy of 'S', because its 'Greet' is 'mutating'; call it on '(... as IGreeter)'");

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
            "SILK2223 2:24: 'Level' must be marked 'override' because it implements 'IGauge.Level'",
            "SILK2198 3:8: 'B' does not implement 'IDisposable.Dispose()'",
            "SILK2198 5:7: 'D' does not implement 'IDisposable.Dispose()'",
            "SILK2198 7:7: 'F' does not implement 'IGreeter.Greeting: String'",
            "SILK2223 9:30: 'Dispose' must be marked 'override' because it implements 'IDisposable.Dispose'",
            "SILK2065 10:24: The type 'Hermit' has no member named 'Greeting'");

    /// <summary>
    /// A type cannot have an interface that requires a member which Silk cannot declare yet, and the error names the member and
    /// the reason (rule 10.5.4). Nothing more is reported about the type.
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
    [InlineData("INullable", "INullable.Quote", "its signature has a nullable type, which is not yet supported")]
    [InlineData("INullableValue", "INullableValue.Number", "its signature has a nullable type, which is not yet supported")]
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
            class D : System.IComparable { override func CompareTo(other: Any): Int = 0 }
            class E : System.Demanding.Base()
            class F : System.Demanding.Eventful(), System.Demanding.IEvent
            class G : System.Demanding.IHidden
            class H : System.INumberOrigin { override let Value: Int = 1 }
            class I : System.IGreeter { override let Target: String = ""; override let Nick: String = ""; func Quote(text: String): String = "" }
            func Main() { }
            """,
            "SILK2226 1:11: 'C' cannot implement 'INotifyPropertyChanged.PropertyChanged' because Silk cannot declare events yet",
            "SILK2226 2:11: 'D' cannot implement 'IComparable.CompareTo' because its signature has a nullable type, which is not yet supported",
            "SILK2226 3:11: 'E' cannot implement 'Base.Changed' because Silk cannot declare events yet",
            "SILK2187 5:11: Cannot extend 'IHidden' because its abstract member 'Hide' is not accessible",
            "SILK2226 6:11: 'H' cannot implement 'IOrigin.Value' because its type and the type of 'INumberOrigin.Value' differ by boxing, which is not yet supported",
            "SILK2226 7:76: 'I' cannot implement 'IGreeter.Nick' because its signature has a nullable type, which is not yet supported",
            "SILK2226 7:100: 'I' cannot implement 'IGreeter.Quote' because its signature has a nullable type, which is not yet supported");

    /// <summary>
    /// An interface of the program extends .NET ones, and its types are used through either (rule 4.10.3).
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
    /// A member that a .NET interface gives another body, or takes the body of, is overridden like any other (rule 4.11).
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
    /// When several interfaces give a member a body, at least one of them of .NET, the type must override it (rule 4.11). The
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
            "SILK2015 13:32: Using a member on 'super' that a .NET interface overrides is not yet supported by the compiler",
            "SILK2015 13:63: Using a member on 'super' that a .NET interface overrides is not yet supported by the compiler",
            "SILK2234 13:80: Cannot call 'IGreeter.Target' with 'super' because it is abstract");

    /// <summary>
    /// A member that implements a .NET one follows the same rules as for a Silk interface (rules 4.9.1 to 4.10.5).
    /// </summary>
    [Theory]
    [InlineData("class C : Hidden(), IDisposable; open class Hidden { protected func Dispose() { } }", "SILK2198 2:7: 'C' does not implement 'IDisposable.Dispose()'")]
    [InlineData("class C : Wrong(), IDisposable; open class Wrong { func Dispose(): Int = 1 }", "SILK2225 2:20: 'C' cannot inherit both 'Wrong.Dispose' and 'IDisposable.Dispose' because no return type fits both")]
    [InlineData("class C : IDisposable { override protected func Dispose() { } }", "SILK2163 2:34: 'Dispose' must be 'public' like 'IDisposable.Dispose'")]
    [InlineData("class C : IDisposable { override func Dispose(x: Int) { } }", "SILK2125 2:39: 'Dispose(Int)' overrides nothing; 'IDisposable' declares 'Dispose()'")]
    [InlineData("class C : IDisposable { let Dispose: Int = 1 }", "SILK2129 2:29: 'Dispose' would hide the inherited method 'IDisposable.Dispose'")]
    [InlineData("interface C : IDisposable { func Dispose() }", "SILK2122 2:34: 'Dispose' must be marked 'override' because it overrides 'IDisposable.Dispose'")]
    [InlineData("interface C : IA, IGauge; interface IA { func Raise(by: Int = 7, note: String): Int }; func F(c: C) { c.Raise(note: \"\") }", "SILK2227 2:105: 'Raise' is ambiguous between 'IA.Raise' and 'IGauge.Raise'; convert the value to one of these interfaces first")]
    [InlineData("class C(let N: Int) : IGreeter { override let Target: String\ninit { Print(Greeting); Target = \"\" } }", "SILK2144 3:14: 'Greeting' cannot be used until property 'Target' is assigned")]
    public void WrongImplementation_IsReported(string declaration, params string[] errors)
        => AssertDiagnostics(WithLibrary, $"import System\n{declaration}\nfunc Main() {{ }}", errors);
}
