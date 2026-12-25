using System.Reflection;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Structs and classes of another Silk assembly. Its metadata says which members of a struct are
/// <c>mutating</c> (rule 4.4 and runtime semantics 11.4), unlike that of any other .NET assembly (rule 4.4.3).
/// </summary>
public sealed class SilkLibraryTests : IDisposable
{
    private readonly SilkLibrary _shapes = new("Shapes", """
        namespace Shapes

        public struct Point(let X: Int, let Y: Int) {
            func Sum(): Int = X + Y
            func Plus(other: Point): Point = Point(X + other.X, Y + other.Y)
        }
        public struct Counter(var Count: Int, let Name: String) {
            mutating func Add(n: Int): Int { Count += n; return Count }
            mutating func Clear() { self = Counter(0, "cleared") }
            func Get(): Int = Count
        }
        public struct Pair(var A: Counter, let B: Counter)
        public struct Box(let W: Int = 3, let Corner: Point = Point(1, 2))
        public struct Empty
        public struct Gauge(var Level: Int, private let Name: String = "g") {
            var Percent: Int
                get() = Level * 10
                mutating set(value) { Level = value / 10 }
            var Alarm: Int
                get() = Level
                set(value) { Print("$Name: alarm $value at $Level") }
            init(text: String, more: Int) : self(Int.Parse(text) + more) { }
        }
        func Main() { }
        """);

    public void Dispose() => _shapes.Dispose();

    [Fact]
    public Task Struct_IsCreatedAndRead_AndItsMethodsAreCalled() => AssertRunsAsync("""
        import Shapes

        func Main() {
            let p = Point(1, Y: 2)
            Print("${p.X} ${p.Y} ${p.Sum()} ${p.Plus(Point(10, 20)).Sum()}")
            Print("$p ${p == Point(1, 2)} ${p.Equals(Point(2, 1))} ${p.Copy(5, 6)}")
            Print(when p { Point(0, 0) -> "origin"; Point(1, 2) -> "found"; else -> "other" })
            Print("${Box()} ${Empty()}")
        }
        """, """
        1 2 3 33
        Point(X=1, Y=2) true false Point(X=5, Y=6)
        found
        Box(W=3, Corner=Point(X=1, Y=2)) Empty()

        """, _shapes.Options);

    /// <summary>
    /// A method that several interfaces of a library declare is one method, as in the program itself (rule 4.17.6).
    /// </summary>
    [Fact]
    public async Task MethodOfSeveralInterfaces_IsOneMethod()
    {
        using var library = new SilkLibrary("Signs", """
            namespace Signs

            public open class Animal
            public class Dog : Animal() { func Bark(): String = "woof" }
            public interface A { func F(x: Int): Int; func Make(): Animal; func G(x: Int, y: Int): String = "A $x $y" }
            public interface B { func F(y: Int): Int; func Make(): Dog; func G(y: Int, z: Int): String }
            public interface C : A, B { override func G(p: Int, q: Int): String = "C $p $q" }
            public class K : C { override func F(n: Int): Int = n; override func Make(): Dog = Dog() }
            func Main() { }
            """);
        await AssertRunsAsync("""
            import Signs

            func Main() {
                let c: C = K()
                Print("${c.F(1)} ${c.F(x: 2)} ${c.F(y: 3)} ${c.Make().Bark()} ${c.G(1, 2)}")
            }
            """, "1 2 3 woof C 1 2\n", library.Options);
    }

    /// <summary>
    /// A member that an interface of a library implements explicitly is none of that interface, so a call is one of the other
    /// declaration, and the parameter names of overrides are those of the library (rules 4.10.6 and 4.17.6).
    /// </summary>
    [Fact]
    public async Task ExplicitImplementationInAnInterface_LeavesTheOtherDeclaration()
    {
        const string Library = """
            public interface A { func F(x: Int): Int }
            public interface B { func F(y: Int): Int }
            public interface C : A, B { override func A.F(q: Int): Int = 100 + q }
            public class K : C { override func B.F(y: Int): Int = y }
            public class L : C { override func F(z: Int): Int = 1000 + z }
            public interface Left : A { override func F(left: Int): Int }
            public interface Right : A { override func F(right: Int): Int }
            public interface Both : Left, Right
            public class M : Both { override func F(m: Int): Int = m }
            """;
        const string Main = """
            func Show(c: C) { Print("${c.F(1)} ${c.F(y: 2)} ${(c as A).F(3)}") }
            func Main() {
                Show(K())
                Show(L())
                let both: Both = M()
                Print("${both.F(1)} ${both.F(left: 2)} ${both.F(right: 3)}")
            }
            """;
        const string Output = "1 2 103\n1001 1002 1003\n1 2 3\n";
        await AssertRunsAsync($"{Library}\n{Main}", Output);

        using var library = new SilkLibrary("Signs", $"namespace Signs\n{Library}\nfunc Main() {{ }}");
        await AssertRunsAsync($"import Signs\n{Main}", Output, library.Options);
        AssertDiagnostics(library.Options, "import Signs\nfunc F(c: C) { c.F(x: 1) }\nfunc Main() { }", "SILK2047 2:20: 'B.F' has no parameter named 'x'");
    }

    // What V7 asks of a library: a class that is open, one that is abstract, and an interface with a default and a default value.
    private const string Drawing = """
        public interface Shape {
            let Name: String
            func Area(): Double
            func Describe(prefix: String = "a"): String = "$prefix $Name of ${Area()}"
        }

        public abstract class Figure(override let Name: String) : Shape {
            abstract func Scale(by: Double): Figure
            abstract var Tag: String
            override func Area(): Double = 0.0
            func Twice(): Figure = Scale(2.0)
        }

        public open class Rect(let W: Double, let H: Double) : Figure("rect") {
            override var Tag: String = "none"
            override func Area(): Double = W * H
            override func Scale(by: Double): Rect = Rect(W * by, H * by)
            open func Label(text: String): String = "$text: $Tag"
        }
        func Main() { }
        """;

    /// <summary>
    /// A program extends the classes of a library and implements its interface, and a call through each type of the library runs
    /// the override of the program.
    /// </summary>
    [Fact]
    public async Task ClassesAndInterfacesOfALibrary_AreExtendedAndImplemented()
    {
        using var library = new SilkLibrary("Drawing", $"namespace Drawing\n{Drawing}");

        await AssertRunsAsync("""
            import Drawing

            class Square(side: Double) : Rect(side, side) {
                override func Scale(by: Double): Square = Square(W * by)
                override func Label(text: String): String = "[${super.Label(text)}]"
            }
            class Dot : Figure("dot") {
                override var Tag: String
                    get() = "tiny"
                    set(value) { Print("no $value") }
                override func Scale(by: Double): Dot = self
            }
            class Line(override let Name: String) : Shape {
                override func Area(): Double = 0.5
                override func Describe(before: String): String = "$before line, ${super.Describe(before)}"
            }
            struct Cell(override let Name: String) : Shape { override func Area(): Double = 1.0 }

            func Show(shape: Shape) { Print("${shape.Describe("the")} ${shape is Figure}") }
            func Change(figure: Figure) {
                figure.Tag += "!"
                Print("${figure.Tag} ${figure.Twice().Area()}")
            }
            func Main() {
                let square = Square(2.0)
                Show(square)
                Change(square)
                let rect: Rect = square
                Print("${rect.Label("tag")} ${rect.Scale(3.0) is Square}")
                let dot = Dot()
                Show(dot)
                Change(dot)
                Show(Line("thin"))
                Show(Cell("cell"))
            }
            """, """
            the rect of 4 true
            none! 16
            [tag: none!] true
            the dot of 0 true
            no tiny!
            tiny 0
            the line, the thin of 0.5 false
            the cell of 1 false

            """, library.Options);
    }

    /// <summary>
    /// The attributes, base types, members and interface maps of the library that C# sees (runtime semantics 10.13).
    /// </summary>
    [Fact]
    public void ClassesAndInterfacesOfALibrary_AreThoseOfDotNet() => WithLoadedProgram(Drawing, static program =>
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        const TypeAttributes Kind = TypeAttributes.VisibilityMask | TypeAttributes.Interface | TypeAttributes.Abstract | TypeAttributes.Sealed;
        var assembly = program.Assembly;
        var (shape, figure, rect) = (assembly.GetType("Shape")!, assembly.GetType("Figure")!, assembly.GetType("Rect")!);

        Assert.Equal((TypeAttributes.Public | TypeAttributes.Interface | TypeAttributes.Abstract, null), (shape.Attributes & Kind, shape.BaseType));
        Assert.Equal((TypeAttributes.Public | TypeAttributes.Abstract, typeof(object)), (figure.Attributes & Kind, figure.BaseType));
        Assert.Equal((TypeAttributes.Public, figure), (rect.Attributes & Kind, rect.BaseType));

        Assert.Equal(["Area", "Describe", "get_Name"], NamesOf(shape.GetMethods(Declared)));
        Assert.Equal(["Area", "get_Name"], NamesOf(shape.GetMethods(Declared).Where(static method => method.IsAbstract)));
        Assert.Equal("a", Assert.Single(shape.GetMethod("Describe")!.GetParameters()).DefaultValue);
        Assert.Equal(["Scale", "get_Tag", "set_Tag"], NamesOf(figure.GetMethods(Declared).Where(static method => method.IsAbstract)));

        // A class that declares none of the members has the map of its base class. The default stays in the interface.
        Assert.Equal([("Area", "Rect.Area"), ("Describe", "Shape.Describe"), ("get_Name", "Figure.get_Name")], MapOf(rect));
        Assert.Equal([("Area", "Figure.Area"), ("Describe", "Shape.Describe"), ("get_Name", "Figure.get_Name")], MapOf(figure));

        static IEnumerable<string> NamesOf(IEnumerable<MethodInfo> methods) => methods.Select(static method => method.Name).Order(StringComparer.Ordinal);

        IEnumerable<(string, string)> MapOf(Type type)
        {
            var map = type.GetInterfaceMap(shape);
            return map.InterfaceMethods
                .Zip(map.TargetMethods, static (member, target) => (member.Name, $"{target.DeclaringType!.Name}.{target.Name}"))
                .OrderBy(static pair => pair.Name, StringComparer.Ordinal);
        }
    });

    [Fact]
    public Task MutatingMember_ChangesTheStructWhereItMayChange() => AssertRunsAsync("""
        import Shapes

        struct Holder(var Held: Counter) {
            mutating func Up(): Int = Held.Add(10)
            mutating func Bump(): Int { Held.Count = 100; return 1 }
        }
        func Main() {
            var c = Counter(0, "c")
            Print("${c.Add(2)} ${c.Get()}")
            c.Count += 5
            Print(c)
            c.Clear()
            Print(c)

            // The copy is stored back, and read only after the arguments ran (rules 4.4.2 and 4.4.2.1).
            var h = Holder(Counter(1, "h"))
            Print("${h.Held.Add(1)} ${h.Up()} ${h.Held.Add(h.Bump())}")
            h.Held.Count++
            Print(h)
        }
        """, """
        2 2
        Counter(Count=7, Name=c)
        Counter(Count=0, Name=cleared)
        2 12 101
        Holder(Held=Counter(Count=102, Name=h))

        """, _shapes.Options);

    [Fact]
    public Task MutatingMember_ChangesTheStructInAPropertyOfTheOtherAssembly() => AssertRunsAsync("""
        import Shapes

        class Holder(var Pair: Pair) { func Bump(): Int { Pair.A.Count = 100; return 1 } }
        func Main() {
            var p = Pair(Counter(1, "a"), Counter(2, "b"))
            Print(p.A.Add(1) + p.A.Add(2))
            p.A.Count += 5
            Print(p)
            let h = Holder(p)
            // The arguments run before the copies are read.
            Print("${h.Pair.A.Add(h.Bump())} ${h.Pair.A.Get()}")
            h.Pair.A.Clear()
            Print(h.Pair)
        }
        """, """
        6
        Pair(A=Counter(Count=9, Name=a), B=Counter(Count=2, Name=b))
        101 101
        Pair(A=Counter(Count=0, Name=cleared), B=Counter(Count=2, Name=b))

        """, _shapes.Options);

    [Theory]
    [InlineData("let c = Counter(0, \"\"); c.Add(1)", "SILK2105 5:27: Cannot call 'mutating' method 'Counter.Add' because 'c' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("p.Clear()", "SILK2105 5:3: Cannot call 'mutating' method 'Counter.Clear' because 'p' is a parameter; copy it into a 'var' first")]
    [InlineData("Counter(0, \"\").Clear()", "SILK2105 5:16: Cannot call 'mutating' method 'Counter.Clear' because it belongs to a copy returned by a call")]
    [InlineData("(p.Count > 0 ? p : p).Clear()", "SILK2105 5:23: Cannot call 'mutating' method 'Counter.Clear' because it belongs to a temporary copy")]
    [InlineData("var h = Holder(p); h.Kept.Clear()", "SILK2105 5:27: Cannot call 'mutating' method 'Counter.Clear' because 'Kept' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("var r = Pair(p, p); r.B.Clear()", "SILK2105 5:25: Cannot call 'mutating' method 'Counter.Clear' because property 'B' has no setter")]
    [InlineData("let c = Counter(0, \"\"); c.Count = 1", "SILK2087 5:27: Cannot change 'Count' because 'c' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("var q = Point(1, 2); q.X = 3", "SILK2085 5:24: Cannot assign to 'Point.X' because it has no setter")]
    [InlineData("Print(Point())", "SILK2050 5:13: No argument for parameter 'X' of 'Point'", "SILK2050 5:13: No argument for parameter 'Y' of 'Point'")]
    [InlineData("Print(Point(1))", "SILK2050 5:14: No argument for parameter 'Y' of 'Point'")]
    public void WhatWouldLoseAChange_AndAMissingArgument_AreErrors(string statement, params string[] expected) => AssertDiagnostics(_shapes.Options, $$"""
        import Shapes

        struct Holder(let Kept: Counter)
        func F(p: Counter) {
        {{statement}}
        }
        func Main() { }
        """, expected);

    [Fact]
    public void MutatingMember_OfAPropertyOfSelf_IsAnErrorWhereSelfCannotChange() => AssertDiagnostics(_shapes.Options, """
        import Shapes

        struct Holder(var Held: Counter) {
            func Up() { Held.Add(1) }
            mutating func UpBy(n: Int = Held.Add(1)) { Held.Add(n) }
        }
        func Main() { }
        """,
        "SILK2105 4:22: Cannot call 'mutating' method 'Counter.Add' because 'Holder.Up' is not 'mutating'; mark it 'mutating' to allow changes",
        "SILK2105 5:38: Cannot call 'mutating' method 'Counter.Add' because a default value cannot change 'self'");

    /// <summary>
    /// What a program sees of the classes of another assembly: their constructors, defaults, nested types
    /// and properties, structs in those included.
    /// </summary>
    [Fact]
    public async Task ClassesOfALibrary_WorkLikeThoseOfTheProgram()
    {
        using var library = NewStore();

        await AssertRunsAsync("""
            import Store

            class Wallet(let Held: Till) { func Pay(): Int { Held.Gift.Count += 1; return Held.Add() } }
            func Main() {
                let till = Till("main", Limit: 7)
                Print("${till.Name} ${till.Limit} ${till.Coins}")
                Print(till.Add(2) + till.Add())
                till.Limit = 3
                till.Limit += 4
                Print("${till.Coins} ${till.Limit}")
                till.Gift.Count = 5
                till.Gift.Double()
                Print("${Wallet(till).Pay()} ${till.Gift}")

                let copy = Till(till)
                Print("${copy.Name} ${copy === till} ${copy == copy} $copy")
                let slot: Till.Slot = Till.Slot(4)
                Print("${slot.Size} ${Till.Slot().Size}")
                Print(Store.Program.Opened)
            }
            """, """
            main 7 0
            3
            3 7
            1 Counter(Count=11)
            main copy false true Store.Till
            4 8
            2

            """, library.Options);
    }

    [Fact]
    public void WhatAClassOfALibraryDoesNotAllow_IsAnError()
    {
        using var library = NewStore();

        AssertDiagnostics(library.Options, """
            import Store

            func Main() {
                let till = Till("main")
                till.Coins = 1
                till.Notes = 1
                till.Name = "x"
                till.Fixed.Count = 1
                till.Fixed.Double()
                till.Seen.Count++
                Till(5)
                till === Till.Slot()
            }
            """,
            "SILK2085 5:10: Cannot assign to 'Till.Coins' because its setter is private",
            "SILK2085 6:10: Cannot assign to 'Till.Notes' because its setter is internal",
            "SILK2085 7:10: Cannot assign to 'Till.Name' because it has no setter",
            "SILK2087 8:16: Cannot change 'Count' because property 'Fixed' has no setter",
            "SILK2105 9:16: Cannot call 'mutating' method 'Counter.Double' because property 'Fixed' has no setter",
            "SILK2087 10:15: Cannot change 'Count' because the setter of property 'Seen' is internal",
            "SILK2055 11:5: No overload of 'Till' accepts these arguments",
            "SILK2020 12:10: Operator '===' cannot be applied to operands of type 'Till' and 'Slot'");
    }

    private static SilkLibrary NewStore() => new("Store", """
        namespace Store

        public struct Counter(var Count: Int) { mutating func Double() { Count *= 2 } }
        public class Till(let Name: String, var Limit: Int = 5) {
            var Coins: Int = 0
                private set
            var Notes: Int = 0
                internal set
            var Gift: Counter = Counter(1)
            let Fixed: Counter = Counter(1)
            var Seen: Counter = Counter(1)
                internal set
            init { Opened += 1 }
            init(other: Till) : self(other.Name + " copy", other.Limit) { }
            private init(coins: Int) : self("hidden") { Coins = coins }
            func Add(n: Int = 1): Int {
                if Coins + n > Limit { return Coins }
                Coins += n
                return n
            }
            class Slot { let Size: Int
                init(size: Int = 8) { Size = size }
            }
        }
        public var Opened: Int = 0
            private set
        func Main() { }
        """);

    /// <summary>
    /// The metadata of a setter says whether it changes the struct, and that of <c>Copy</c> that it is hidden (rule 4.4.8).
    /// </summary>
    [Fact]
    public Task SetterThatIsNotMutating_CanBeUsedOnAnyStruct() => AssertRunsAsync("""
        import Shapes

        class Holder(var Item: Gauge) {
            let Fixed: Gauge = Gauge(9)
        }
        func Main() {
            let g = Gauge("2", 1)
            g.Alarm = 5
            let h = Holder(g)
            h.Item.Percent = 80
            h.Item.Alarm = 6
            h.Fixed.Alarm = 7
            Print(h.Item)
        }
        """, "g: alarm 5 at 3\ng: alarm 6 at 8\ng: alarm 7 at 9\nGauge(Level=8, Name=g)\n", _shapes.Options);

    /// <summary>
    /// A default setter of an interface is not <c>mutating</c>, so it can be used on any struct, <c>readonly</c> or not, and
    /// no copy of the struct is stored back (rule 4.4).
    /// </summary>
    [Fact]
    public async Task DefaultSetterOfAnInterface_CanBeUsedOnAnyStruct()
    {
        using var library = new SilkLibrary("Dials", """
            namespace Dials

            public struct Mark(var At: Int)
            public interface Dial {
                var Level: Int
                    get() = 1
                    set(v) { Print("set $v") }
                var Top: Mark
                    get() = Mark(2)
                    set(v) { Print("top ${v.At}") }
            }
            func Main() { }
            """);
        await AssertRunsAsync("""
            import Dials

            struct Fixed(let Z: Int) : Dial {
                func Use() { Level = Z; self.Level += 1; super.Level = 9; Top.At = 8 }
            }
            struct Changing(var Z: Int) : Dial {
                func Use() { Level = Z }
            }
            class Box(f: Fixed, c: Changing) {
                var F: Fixed = f
                    set(value) { Print("F"); field = value }
                var C: Changing = c
                    set(value) { Print("C"); field = value }
            }
            func Change(f: Fixed, c: Changing) { f.Level = 3; c.Level = 4 }
            func Main() {
                let f = Fixed(6)
                f.Level = 5
                f.Level += 5
                f.Top.At = 7
                f.Use()
                let c = Changing(10)
                c.Level = 11
                c.Top.At += 10
                c.Use()
                Change(f, c)
                Fixed(1).Level = 12
                let box = Box(f, c)
                box.F.Level = 13
                box.C.Level += 13
                box.C.Top.At = 15
                box.C.Z = 16
            }
            """, """
            set 5
            set 6
            top 7
            set 6
            set 2
            set 9
            top 8
            set 11
            top 12
            set 10
            set 3
            set 4
            set 12
            set 13
            set 14
            top 15
            C

            """, library.Options);
    }

    [Fact]
    public void MutatingSetterAndHiddenCopy_AreErrorsWhereTheyCannotBeUsed() => AssertDiagnostics(_shapes.Options, """
        import Shapes

        func Main() {
            let g = Gauge(1)
            g.Percent = 80
            g.Copy(Level: 2)
        }
        """,
        "SILK2087 5:7: Cannot change 'Percent' because 'g' is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2066 6:7: 'Copy' is private and cannot be used here");
}
