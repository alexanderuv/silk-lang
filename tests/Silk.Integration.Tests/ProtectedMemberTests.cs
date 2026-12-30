using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The <c>protected</c> members that a subclass uses, of the program, of another Silk assembly and of .NET, and the
/// receivers that it can use them on. The fixtures <c>protected-members.silk</c> use those of a program.
/// </summary>
public sealed class ProtectedMemberTests
{
    /// <summary>
    /// A base class with members of every kind, for a program and for a library.
    /// </summary>
    private const string Tool = """
        public open class Tool {
            protected class Part(let Name: String) {
                class Screw(let Size: Int)
            }
            let Kind: String
            var Uses: Int = 0
                protected set
            protected var Wear: Int = 0
            protected init(kind: String) { Kind = kind }
            init(kind: String, uses: Int) : self(kind) { Uses = uses }
            protected func Use(times: Int = 1): Int { Uses += times; return Uses }
            protected func Spare(): Part = Part("spare $Kind")
            protected open func Sound(): String = "$Kind"
        }
        """;

    private const string Saws = """
        open class Saw(kind: String) : Tool(kind) {
            func Twice(): Int { Use(); return self.Use(2) }
        }
        class HandSaw : Saw {
            init() : super("saw") { }
            override func Sound(): String = "${super.Sound()} rasps"
            func Work(other: HandSaw): String {
                Wear = 1
                self.Wear += 2
                super.Wear++
                other.Wear = Wear + 10
                other.Uses = 7
                Uses++
                super.Uses += 1
                let part: Part = Spare()
                let named: Tool.Part = HandSaw.Part("own")
                let screw = Part.Screw(5)
                return "$Wear ${other.Wear} $Uses ${other.Use(3)} ${super.Use()} ${part.Name} ${named.Name} ${screw.Size} ${other.Sound()}"
            }
            class Sharpener {
                func Sharpen(saw: HandSaw): String {
                    saw.Wear = 0
                    saw.Uses--
                    return "${saw.Wear} ${saw.Uses} ${saw.Use(1)} ${Part("new").Name} ${saw.Spare().Name} ${saw.Sound()}"
                }
            }
            struct Label(let Text: String) {
                func On(saw: HandSaw): String = "$Text ${saw.Wear}"
            }
        }
        func Main() {
            let saw = HandSaw()
            Print(saw.Twice())
            Print(saw.Work(HandSaw()))
            Print(HandSaw.Sharpener().Sharpen(saw))
            Print(HandSaw.Label("wear").On(saw))
            Print(Tool("hammer", 2).Uses)
        }
        """;

    private const string OutputOfSaws = """
        3
        4 14 5 10 6 spare saw own 5 saw rasps
        0 5 6 new spare saw saw rasps
        wear 0
        2

        """;

    /// <summary>
    /// The use of each member that needs an object, on one of the base class in a subclass and in a class nested in it.
    /// </summary>
    private const string UsesOnOtherReceivers = """
        open class Saw : Tool { init() : super("saw") { } }
        class File : Tool { init() : super("file") { } }
        class HandSaw : Saw() {
            func Work(tool: Tool, saw: Saw, file: File) {
                tool.Use()
                saw.Use()
                file.Use()
                tool.Wear
                tool.Wear = 1
                tool.Uses = 1
                tool.Uses++
                tool.Use
            }
            class Sharpener { func Sharpen(tool: Tool) { tool.Use(); tool.Uses = 1 } }
        }
        func Main() {
            let saw = HandSaw()
            saw.Use()
            saw.Wear = 1
            saw.Uses = 1
            Tool("a")
            Tool.Part("a")
        }
        """;

    private static readonly string[] ErrorsOnOtherReceivers =
    [
        "SILK2255 5:14: 'Tool.Use' is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2255 6:13: 'Tool.Use' is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2255 7:14: 'Tool.Use' is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2255 8:14: 'Tool.Wear' is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2255 9:14: 'Tool.Wear' is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2085 10:14: Cannot assign to 'Tool.Uses' because its setter is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2085 11:14: Cannot assign to 'Tool.Uses' because its setter is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2255 12:14: 'Tool.Use' is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2255 14:55: 'Tool.Use' is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2085 14:67: Cannot assign to 'Tool.Uses' because its setter is protected; in 'HandSaw' it needs a receiver of type 'HandSaw'",
        "SILK2066 18:9: 'Use' is protected and cannot be used here",
        "SILK2066 19:9: 'Wear' is protected and cannot be used here",
        "SILK2085 20:9: Cannot assign to 'Tool.Uses' because its setter is protected",
    ];

    [Fact]
    public Task MemberOfTheProgram_IsUsedInSubclasses() => AssertRunsAsync($"{Saws}\n{Tool}", OutputOfSaws);

    [Fact]
    public async Task MemberOfASilkLibrary_IsUsedInSubclasses()
    {
        using var library = new SilkLibrary("Tools", $"namespace Tools\n{Tool}\nfunc Main() {{ }}");
        // Overriding a method of another assembly comes later.
        var program = Saws.Replace("    override func Sound(): String = \"${super.Sound()} rasps\"\n", "", StringComparison.Ordinal);
        await AssertRunsAsync($"import Tools\n{program}", OutputOfSaws.Replace(" rasps", "", StringComparison.Ordinal), library.Options);
    }

    [Fact]
    public void MemberOfTheProgram_NeedsAReceiverOfTheSubclass()
        => AssertDiagnostics(
            $"{UsesOnOtherReceivers}\n{Tool}",
            [
                .. ErrorsOnOtherReceivers,
                "SILK2050 21:13: No argument for parameter 'uses' of 'Tool'",
                "SILK2066 22:10: 'Part' is protected and cannot be used here",
            ]);

    [Fact]
    public void MemberOfASilkLibrary_NeedsAReceiverOfTheSubclass()
    {
        using var library = new SilkLibrary("Tools", $"namespace Tools\n{Tool}\nfunc Main() {{ }}");
        AssertDiagnostics(
            library.Options,
            $"import Tools; {UsesOnOtherReceivers}",
            [
                .. ErrorsOnOtherReceivers,
                "SILK2050 21:13: No argument for parameter 'uses' of 'Tool'",
                "SILK2066 22:10: 'Part' is protected and cannot be used here",
            ]);
    }

    /// <summary>
    /// A <c>protected internal</c> member of another assembly is like a <c>protected</c> one.
    /// </summary>
    [Fact]
    public Task MemberOfADotNetClass_IsUsedInSubclasses()
        => AssertRunsAsync(
            """
            open class Shed(name: String) : Garage(name) { }
            class Barn : Shed {
                init() : super("barn") { }
                func Work(other: Barn): String {
                    Tools++
                    self.Tools += 10
                    super.Tools += 100
                    other.Tools = 1
                    Corner.X = 4
                    other.Corner.X = 5
                    Opened += 1
                    Barn.Opened += 1
                    Workshop.Opened += 1
                    Double(&Tools)
                    Workshop.Double(&other.Tools)
                    Name = "new $Name"
                    other.Name = "other"
                    Benches--
                    super.Benches *= 2
                    let bench: Bench = Barn.Bench(3)
                    return "$Tools ${other.Tools} ${Corner.X} ${other.Corner.X} $Opened $Motto $Name ${other.Name} $Benches ${bench.Size}"
                }
                func Builds(other: Barn): String = "${Build("a")}, ${self.Build("b")}, ${super.Build("c")}, ${other.Build("d")}"
                class Owner {
                    func Look(barn: Barn): String {
                        barn.Tools = 9
                        barn.Benches = 1
                        return "${barn.Tools} ${barn.Benches} ${barn.Build("e")} ${Workshop.Opened} ${Barn.Motto} ${Workshop.Bench(2).Size}"
                    }
                }
                protected class Seat : Bench {
                    init() : super() { }
                }
                func Sit(): Int = Seat().Size
                // The class in between overrides only the getters.
                func Climb(): String {
                    Level = 4
                    let climbed = Level
                    self[3] = 5
                    self[1]++
                    return "$climbed $Level ${self[7]} ${super.Level} ${Row(3)[2].Size}"
                }
            }
            func Main() {
                let barn = Barn()
                Print(barn.Work(Barn()))
                Print(barn.Builds(barn))
                Print(Barn.Owner().Look(barn))
                Print(barn.Sit())
                Print(barn.Climb())
            }
            """,
            """
            228 2 4 5 3 measure twice new barn other 8 3
            Garage builds a, Garage builds b, Garage builds c, Garage builds d
            9 1 Garage builds e 3 measure twice 2
            1
            104 302 207 302 3

            """,
            WithLibrary);

    [Fact]
    public void MemberOfADotNetClass_NeedsAReceiverOfTheSubclass()
        => AssertDiagnostics(
            WithLibrary,
            """
            class Barn(name: String) : Garage(name) {
                func Work(garage: Garage, shop: Workshop) {
                    shop.Tools
                    shop.Tools = 1
                    shop.Corner.X = 1
                    shop.Benches
                    shop.Build("a")
                    garage.Build("a")
                    garage.Name = "a"
                    Safe; self.Safe; super.Safe
                    Hide(); self.Hide(); super.Hide()
                    Count(); Drawer(); let d: Drawer = 1
                    Bench(); Workshop("a")
                }
            }
            func Main() {
                let barn = Barn("a")
                barn.Tools
                barn.Benches
                barn.Name = "a"
                barn.Build("a")
                Workshop.Opened
                Workshop.Bench(1)
            }
            """,
            "SILK2255 3:14: 'Workshop.Tools' is protected; in 'Barn' it needs a receiver of type 'Barn'",
            "SILK2255 4:14: 'Workshop.Tools' is protected; in 'Barn' it needs a receiver of type 'Barn'",
            "SILK2255 5:14: 'Workshop.Corner' is protected; in 'Barn' it needs a receiver of type 'Barn'",
            "SILK2255 6:14: 'Workshop.Benches' is protected; in 'Barn' it needs a receiver of type 'Barn'",
            "SILK2255 7:14: 'Workshop.Build' is protected; in 'Barn' it needs a receiver of type 'Barn'",
            "SILK2255 8:16: 'Garage.Build' is protected; in 'Barn' it needs a receiver of type 'Barn'",
            "SILK2085 9:16: Cannot assign to 'Workshop.Name' because its setter is protected; in 'Barn' it needs a receiver of type 'Barn'",
            "SILK2066 10:9: 'Safe' is private protected and cannot be used here",
            "SILK2066 10:20: 'Safe' is private protected and cannot be used here",
            "SILK2066 10:32: 'Safe' is private protected and cannot be used here",
            "SILK2066 11:9: 'Hide' is private protected and cannot be used here",
            "SILK2066 11:22: 'Hide' is private protected and cannot be used here",
            "SILK2066 11:36: 'Hide' is private protected and cannot be used here",
            "SILK2066 12:9: 'Count' is internal and cannot be used here",
            "SILK2066 12:18: 'Drawer' is private protected and cannot be used here",
            "SILK2066 12:35: 'Drawer' is private protected and cannot be used here",
            "SILK2050 13:15: No argument for parameter 'size' of 'Bench'",
            "SILK2075 13:18: Cannot create 'Workshop' because it has no public constructor",
            "SILK2066 18:10: 'Tools' is protected and cannot be used here",
            "SILK2066 19:10: 'Benches' is protected and cannot be used here",
            "SILK2085 20:10: Cannot assign to 'Workshop.Name' because its setter is protected",
            "SILK2066 21:10: 'Build' is protected and cannot be used here",
            "SILK2066 22:14: 'Opened' is protected and cannot be used here",
            "SILK2066 23:14: 'Bench' is protected and cannot be used here");

    /// <summary>
    /// The override in another subclass cannot be used, but the error is about the member that the subclass inherits too. A
    /// call takes a <c>public</c> overload instead, if one fits.
    /// </summary>
    [Fact]
    public void MemberOverriddenInAnotherSubclass_NeedsAReceiverOfTheSubclass()
    {
        const string Shapes = """
            open class Shape {
                protected open func Sides(): Int = 0
                open var Scale: Int = 1
                    protected set
                protected func Add(text: String): Int = 1
                func Add(value: Any): Int = 2
            }
            open class Square : Shape() {
                override func Sides(): Int = 4
                override var Scale: Int = 2
            }
            """;
        const string Uses = """
            class Circle : Shape() {
                func Use(square: Square, text: String = square.Add("a").ToString()) {
                    square.Add("a")
                    square.Sides()
                    square.Scale = 3
                }
                func Use(tile: Tile) { tile.Scale = 3 }
            }
            class Around { class Oval : Shape() { func Use(shape: Shape) { shape.Sides() } } }
            class Tile : Square() { override var Scale: Int = 3 }
            func Main() { }
            """;
        string[] errors =
        [
            "SILK2255 5:16: 'Shape.Sides' is protected; in 'Circle' it needs a receiver of type 'Circle'",
            "SILK2085 6:16: Cannot assign to 'Square.Scale' because its setter is protected; in 'Circle' it needs a receiver of type 'Circle'",
            "SILK2085 8:33: Cannot assign to 'Tile.Scale' because its setter is protected; in 'Circle' it needs a receiver of type 'Circle'",
            "SILK2255 10:70: 'Shape.Sides' is protected; in 'Oval' it needs a receiver of type 'Oval'",
        ];
        using var library = new SilkLibrary("Shapes", $"namespace Shapes\n{Shapes.Replace("open class", "public open class", StringComparison.Ordinal)}\nfunc Main() {{ }}");

        AssertDiagnostics($"\n{Uses}\n{Shapes}", errors);
        AssertDiagnostics(library.Options, $"import Shapes\n{Uses}", errors);
    }

    /// <summary>
    /// An accessor, or an indexer, of a .NET class that another subclass overrides, in part or in whole.
    /// </summary>
    [Fact]
    public void AccessorOrIndexerOfADotNetClass_NeedsAReceiverOfTheSubclass()
        => AssertDiagnostics(
            WithLibrary,
            """
            class Shed() : Workshop("shed") {
                func Use(shop: Workshop, garage: Garage): Int {
                    shop.Rank = 1
                    garage.Rank = 1
                    shop.Fee
                    garage.Fee
                    shop[1]
                    garage[1] = 2
                    shop[1]++
                    Rank = Fee
                    return self[1]
                }
            }
            class Safe : Locker() { func Use(): Int = self[1] }
            func Main() {
                Shed()[1]
                Garage("a")[1] = 2
                Garage("a").Rank = 1
                Locker()[1]
            }
            """,
            "SILK2085 3:14: Cannot assign to 'Workshop.Rank' because its setter is protected; in 'Shed' it needs a receiver of type 'Shed'",
            "SILK2085 4:16: Cannot assign to 'Garage.Rank' because its setter is protected; in 'Shed' it needs a receiver of type 'Shed'",
            "SILK2086 5:14: Cannot read 'Workshop.Fee' because its getter is protected; in 'Shed' it needs a receiver of type 'Shed'",
            "SILK2086 6:16: Cannot read 'Garage.Fee' because its getter is protected; in 'Shed' it needs a receiver of type 'Shed'",
            "SILK2255 7:13: 'Workshop.subscript' is protected; in 'Shed' it needs a receiver of type 'Shed'",
            "SILK2255 8:15: 'Workshop.subscript' is protected; in 'Shed' it needs a receiver of type 'Shed'",
            "SILK2255 9:13: 'Workshop.subscript' is protected; in 'Shed' it needs a receiver of type 'Shed'",
            "SILK2066 14:47: 'subscript' is private protected and cannot be used here",
            "SILK2066 16:11: 'subscript' is protected and cannot be used here",
            "SILK2066 17:16: 'subscript' is protected and cannot be used here",
            "SILK2085 18:17: Cannot assign to 'Garage.Rank' because its setter is protected",
            "SILK2066 19:13: 'subscript' is private protected and cannot be used here");

    /// <summary>
    /// A class that is nested in the declaring one can use its members on every object, also when it extends that class.
    /// </summary>
    [Fact]
    public Task MemberInAClassNestedInTheDeclaringOne_IsUsedOnEveryObject()
        => AssertRunsAsync(
            """
            open class Base {
                protected open func F(): String = "base "
                open class Child : Base() {
                    override func F(): String = "child "
                    class GrandChild : Child() { func Use(base: Base, child: Child): String = base.F() + child.F() + F() + super.F() }
                }
            }
            open class Outer : Base() {
                open class Inner : Outer() {
                    class Innermost : Inner() { func Use(outer: Outer, inner: Inner): String = outer.F() + inner.F() + F() }
                }
            }
            func Main() {
                Print(Base.Child.GrandChild().Use(Base(), Base.Child()))
                Print(Outer.Inner.Innermost().Use(Outer(), Outer.Inner()))
            }
            """,
            "base child child child \nbase base base \n");

    /// <summary>
    /// The header of a class is part of it, but its base types are not known before that is read.
    /// </summary>
    [Fact]
    public async Task MemberInTheHeaderOfASubclass_IsUsedThroughTheBaseClass()
    {
        const string Base = """
            open class Base {
                protected class Part(let Size: Int = 1)
                protected interface Named
                protected init(part: Part) { Print(part.Size) }
            }
            """;
        await AssertRunsAsync($"{Base}\nclass Sub : Base(Base.Part(3))\nclass Other : Base {{ init() : super(Part(4)) {{ }} }}\nfunc Main() {{ Sub(); Other() }}", "3\n4\n");
        AssertDiagnostics(
            $"class Sub : Base(Part())\nclass Other : Base(Base.Part()), Base.Named\nclass Third : Base(Base.Part()) {{ func F() {{ Base(Part()) }} }}\nfunc Main() {{ }}\n{Base}",
            "SILK2002 1:18: The function 'Part' does not exist",
            "SILK2066 2:39: 'Named' is protected and cannot be used here",
            "SILK2066 3:46: 'Base' is protected and cannot be used here");
    }

    /// <summary>
    /// The header of a nested type can be read while the base class of the type around it is not known yet.
    /// </summary>
    [Theory]
    [InlineData("O.N.Q", 52)]
    [InlineData("O.N.P()", 54)]
    public void ProtectedTypeInTheHeaderOfANestedType_IsNotVisibleYet(string needed, int column) => AssertDiagnostics(
        $"open class Base {{ protected open class P }}\nopen class O : Base(), {needed} {{ open class N : Base.P() {{ }} }}\nfunc Main() {{ }}",
        $"SILK2066 2:{column}: 'P' is protected and cannot be used here");

    /// <summary>
    /// A subclass sees a type that is <c>protected</c> in its base class, and so may its own <c>protected</c> members show it,
    /// but no member that other code can use.
    /// </summary>
    [Fact]
    public void ProtectedType_IsShownOnlyToSubclasses()
        => AssertDiagnostics(
            WithLibrary,
            """
            open class Base { protected open class Part }
            open class Sub : Base() {
                func A(): Part = Part()
                func B() = Part()
                let C = Part()
                internal func D(part: Part) { }
                protected func E(part: Part): Part = part
                private func F(part: Part): Part = part
                protected class G : Part() { func H(): Part = Part() }
                class I : Part() { private func J(part: Part) { } }
            }
            class Car : Vehicle() {
                func A(): Engine = Engine()
                func B() = Engine()
                protected func E(engine: Engine): Engine = engine
                private func F(engine: Engine): Vehicle.Engine = engine
                protected class G : Engine()
                class I : Engine()
            }
            class Barn : Garage("a") { func A() = Row(1) }
            func Main() { }
            """,
            "SILK2160 3:15: 'A' is 'public' but shows the type 'Part', which is 'protected'",
            "SILK2160 4:10: 'B' is 'public' but shows the type 'Part', which is 'protected'",
            "SILK2160 5:9: 'C' is 'public' but shows the type 'Part', which is 'protected'",
            "SILK2160 6:27: 'D' is 'internal' but shows the type 'Part', which is 'protected'",
            "SILK2187 10:15: Cannot extend 'Part' because it is less visible than 'I'",
            "SILK2160 13:15: 'A' is 'public' but shows the type 'Engine', which is 'protected'",
            "SILK2160 14:10: 'B' is 'public' but shows the type 'Engine', which is 'protected'",
            "SILK2187 18:15: Cannot extend 'Engine' because it is less visible than 'I'",
            "SILK2160 20:33: 'A' is 'public' but shows the type 'Bench', which is 'protected'");

    /// <summary>
    /// The <c>?</c> of a struct is a type of its own, and does not hide what an array has in it.
    /// </summary>
    [Fact]
    public void ProtectedStructInAnArray_IsShownAlsoWhereItCanBeNull()
        => AssertDiagnostics(
            WithLibrary,
            """
            class Desk : Dresser() {
                func A() = Drawers()
                func B() = DrawersOrNull()
                func C() = RowsOrNull()
                protected func D() = DrawersOrNull()
            }
            func Main() { }
            """,
            "SILK2160 2:10: 'A' is 'public' but shows the type 'Drawer', which is 'protected'",
            "SILK2160 3:10: 'B' is 'public' but shows the type 'Drawer', which is 'protected'",
            "SILK2160 4:10: 'C' is 'public' but shows the type 'Drawer', which is 'protected'");
}
