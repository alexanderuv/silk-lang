using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Compiling the same source with the same module name produces the same assembly.
/// </summary>
public sealed class DeterminismTests
{
    private const string Greeting = """
        func Main() {
            Print("Hello, World!")
        }
        """;

    private const string Countdown = """
        func Main() {
            var i = 3
            while i > 0 {
                Print(i)
                i = i - 1
            }
        }
        """;

    private const string Structs = """
        struct Line(var A: Point, let B: Point)
        struct Point(let X: Int, var Y: Int = X) {
            func Sum(scale: Int = X): Int = (X + Y) * scale
            mutating func Flip() { self = Point(Y, X) }
        }
        func Main() {
            var line = Line(Point(1, 2), Point(3))
            line.A.Y = 5
            line.A.Flip()
            Print(Line(Point(1, 2), Point(3)).B.Sum())
        }
        """;

    private const string Classes = """
        class Person(var Name: String, let Home: House = House(Name)) {
            func Rename(to: String = Name) { Name = to }
        }
        class House(street: String, var Owners: Int = 1) { func Add(): House { Owners++; return self } }
        func Main() { Person("a").Rename() }
        """;

    private const string NestedClasses = """
        class Shop(let Till: Shop.Drawer = Shop.Drawer(1)) {
            class Drawer(var Coins: Int) {
                class Coin(let Value: Int) { struct Side(let Name: String, var Up: Bool = true) }
                var Side: Coin.Side = Coin.Side("heads")
                var Worth: Int
                    get() = Coins * Coin(5).Value
            }
            struct Label(let Text: String)
            let Sign: Label = Label("open")
            let Spare = Drawer(2)
        }
        class After { class Drawer }
        func Main() { Print(Shop().Spare.Worth) }
        """;

    private const string Inheritance = """
        namespace Com
        import Com.Puppy.Tag as Label
        class Puppy(name: String) : Dog(Name: name) { let Mark: Label = Tag(Legs) }
        open class Dog(let Name: String) : Animal(Name.Length > 3 ? 4 : 2) { class Bed : Tag(1) }
        abstract class Animal(let Legs: Int, var Log: Journal = Journal()) { open class Tag(let N: Int) }
        class Journal : System.IO.StringWriter() { init { WriteLine("created") } }
        func Main() { let a: Animal = Puppy("Rex"); Print("${a.Legs} ${a.Log} ${Dog.Bed().N}") }
        """;

    // It has these generated methods: a bridge in a class, those of an override and an explicit implementation in an interface,
    // and one that computes default values. An override has a more specific return type.
    private const string Interfaces = """
        interface Named { let Name: String; func Copy(times: Int = Name.Length): Named }
        interface Loud : Named { override var Name: String get() = "LOUD"; func Shout(): String = Name + "!" }
        interface Quiet { func Shout(): String }
        interface Silent : Quiet { override func Quiet.Shout(): String = "..." }
        open class Base { func Copy(times: Int): Item = Item(times); open func Self(): Base = self }
        class Item(let N: Int) : Base(), Loud, Silent { override func Self(): Item = self }
        struct Point(let X: Int) : Quiet, System.IDisposable {
            override func Shout() = "$X"
            override func System.IDisposable.Dispose() { }
        }
        func Main() {
            let item = Item(1)
            let named: Named = item
            Print("${named.Copy().Name} ${item.Self().Shout()} ${(item as Quiet).Shout()} ${Point(1).Shout()}")
        }
        """;

    private const string Properties = """
        public let Version = "1.0"
        var Tills: Int = Shop.Till(3).Coins
            get() = field + Version.Length
            private set
        public class Shop(private let Name: String = "shop", floor: Int = 0) {
            let Label = "$Name on $floor"
            var Sign: Tag = Tag("open")
                private set(tag) { if tag.Text != "" { field = tag } }
            var Area: Int
                get() = floors * 10
                set(value) { floors = value / 10 }
            private var floors: Int = floor
            init { if floors < 0 { floors = 0 } }
            init(text: String, by: Int = Tag(text).Length, more: Int = by) : self(Name: text, floor: by + more) { }
            func Close(text: String = Label) { Sign = Tag(text); Sign.Count += 1; Sign.Longer = 2 }
            struct Tag(let Text: String) {
                var Count: Int = 0
                var Length: Int
                    get() = Text.Length
                var Longer: Int
                    get() = Length + Count
                    mutating set(value) { Count = value }
            }
            class Till {
                let Coins: Int
                protected class Drawer(let Till: Till)
                init(coins: Int = 1) { Coins = coins }
                init(text: String) : self(text.Length) { }
            }
        }
        func Main() {
            let shop = Shop("corner", 1, 2)
            shop.Close()
            Tills += shop.Area + Shop.Till("abc").Coins
            Print("$Tills ${shop.Sign}")
        }
        """;

    private const string Nullables = """
        public interface Finder { func Find(name: String?, or: Any): String?; let Last: String? }
        public open class Names(let First: String, var Second: String? = null) : Finder {
            override func Find(name: String?, or: Any): String? = name ?? Second
            override let Last: String? = null
            open func Split(text: String?) = (text ?? First).Split(' ')
        }
        public struct Pair(let Left: Names?, let Right: Names, let N: Int? = 5)
        public func Pick(a: String, b: String?, c: Any?): String? = b
        func Main() { Print(Pair(null, Names("a")).Right.Find(null, 1) ?? "none") }
        """;

    private static Guid ReadMvid(byte[] assembly)
    {
        using var pe = new PEReader(new MemoryStream(assembly));
        var reader = pe.GetMetadataReader();
        return reader.GetGuid(reader.GetModuleDefinition().Mvid);
    }

    [Theory]
    [InlineData(Countdown)]
    [InlineData(Structs)]
    [InlineData(Classes)]
    [InlineData(NestedClasses)]
    [InlineData(Inheritance)]
    [InlineData(Interfaces)]
    [InlineData(Properties)]
    [InlineData(Nullables)]
    public void SameSource_ProducesByteIdenticalAssemblies(string source)
    {
        var first = CompileToBytes(source);
        var second = CompileToBytes(source);

        Assert.Equal(first, second);
    }

    /// <summary>
    /// The done-when programs of V7 and V9.
    /// </summary>
    [Theory]
    [InlineData("shapes.silk")]
    [InlineData("error-handling.silk")]
    public void SameFixture_ProducesByteIdenticalAssemblies(string fixture)
        => SameSource_ProducesByteIdenticalAssemblies(CompilationTests.ReadFixture(fixture));

    [Fact]
    public void DifferentSources_HaveDifferentMvids()
    {
        var greeting = ReadMvid(CompileToBytes(Greeting));
        var countdown = ReadMvid(CompileToBytes(Countdown));

        Assert.NotEqual(greeting, countdown);
    }

    [Fact]
    public void DifferentModuleNames_HaveDifferentMvids()
    {
        var first = ReadMvid(CompileToBytes(Greeting, "first"));
        var second = ReadMvid(CompileToBytes(Greeting, "second"));

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Mvid_IsNotEmpty()
    {
        Assert.NotEqual(Guid.Empty, ReadMvid(CompileToBytes(Greeting)));
    }

    [Fact]
    public void PeTimestamp_IsDerivedFromContent()
    {
        using var first = new PEReader(new MemoryStream(CompileToBytes(Greeting)));
        using var second = new PEReader(new MemoryStream(CompileToBytes(Countdown)));

        // A content-derived stamp differs between programs and has the high bit set,
        // which marks it as not a real time.
        Assert.NotEqual(first.PEHeaders.CoffHeader.TimeDateStamp, second.PEHeaders.CoffHeader.TimeDateStamp);
        Assert.True(first.PEHeaders.CoffHeader.TimeDateStamp < 0);
    }

    [Fact]
    public async Task RecompiledAssembly_IsIdenticalAndRuns()
    {
        var first = CompileToBytes(Countdown);

        var result = await RunAsync(Countdown, inspectAssembly: image => Assert.Equal(first, image));

        Assert.Null(result.Exception);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("3\n2\n1\n", result.Output);
    }
}
