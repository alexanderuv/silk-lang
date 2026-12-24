using System.Reflection;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Properties at the top level (rule 4.22.7): when their initializers run, what their accessors do and
/// what other assemblies see of them.
/// </summary>
public sealed class TopLevelPropertyTests
{
    [Fact]
    public Task ExampleOfTheSpec() => AssertRunsAsync("""
        let Version = "1.0"
        var Calls: Int = 0

        func Main() {
            Calls += 1
            Print("$Version $Calls")
        }
        """, "1.0 1\n");

    [Fact]
    public Task Initializers_RunOnceInSourceOrder_BeforeMain_WhereverTheyAre() => AssertRunsAsync("""
        let A = Trace("A", 1)
        func Main() { Print("Main") }
        var B: Int = Trace("B", A + 1)
        class C { let N = Trace("N", B) }
        private let Unused = C()
        func Trace(name: String, value: Int): Int { Print("$name $value"); return value }
        """, "A 1\nB 2\nN 2\nMain\n");

    [Fact]
    public Task FunctionThatAnInitializerCalls_ReadsALaterPropertyAsZeroOrNull() => AssertRunsAsync("""
        let Early = Describe()
        let Number = 5
        var Text = "text"
        let Place = Point(1, 2)
        let Later: String = Describe()
        struct Point(let X: Int, let Y: Int)
        func Describe(): String = "$Number $Text ${Place.X}"
        func Main() {
            Print(Early)
            Print(Later)
        }
        """, "0 null 0\n5 text 1\n");

    [Fact]
    public Task Accessors_WorkAsInAClass() => AssertRunsAsync("""
        var Limit: Int = 1
            set(value) { if value > 10 { Limit = 10 } else { field = value } }
        var Double: Int
            get() = Limit * 2
            set(value) { Limit = value / 2 }
        let Shown: Int = 3
            get() {
                Print("get")
                return field + Limit
            }
        var Hidden: Int = 7
            private set
        func Main() {
            Limit = 99
            Print(Limit)
            Double = 8
            Print("$Limit $Double")
            Print(Shown)
            Hidden++
            Print(Hidden)
        }
        """, "10\n4 8\nget\n7\n8\n");

    [Fact]
    public Task EveryFormOfAssignment_RunsTheSetterOnce() => AssertRunsAsync("""
        var N: Int = 0
            set(value) { Print("set $value"); field = value }
        var Wide: Long = 1
        func Main() {
            N = 1
            N += 2
            Print(N++)
            Print(--N)
            Wide = N
            Wide *= Wide > 2L ? 5 : 6
            Print(Wide)
        }
        """, "set 1\nset 3\nset 4\n3\nset 3\n3\n15\n");

    [Fact]
    public Task StructInAProperty_ChangesAndIsStoredBack() => AssertRunsAsync("""
        struct Counter(var Count: Int) {
            mutating func Add(n: Int): Int { Count += n; return Count }
        }
        struct Pair(var Left: Counter, var Right: Counter)
        var Both = Pair(Counter(1), Counter(2))
        var Kept: Counter = Counter(0)
            set(value) { Print("kept ${value.Count}"); field = value }
        var InPlace: Counter = Counter(0)
            get() {
                field.Count += 1
                return field
            }
        let Fixed = Counter(9)
        var Area = System.Numerics.Vector2(1f, 2f)
        func Main() {
            Both.Left.Count = 10
            Print(Both.Right.Add(Both.Left.Count))
            Print(Both)
            Kept.Count += 5
            Kept.Count++
            Print(Kept.Add(4))
            Print(InPlace.Count + InPlace.Count)
            var copy = Fixed
            copy.Count = 1
            Print(Fixed.Count)
            Area.X = 7f
            Float.TryParse("8", &Area.Y)
            Print("${Area.X} ${Area.Y}")
        }
        """, "12\nPair(Left=Counter(Count=10), Right=Counter(Count=12))\nkept 5\nkept 6\nkept 10\n10\n3\n9\n7 8\n");

    [Fact]
    public Task NameMeansTheProperty_WhereverNothingNearerHasIt() => AssertRunsAsync("""
        let Name = "top"
        let Size = 2
        func FromDefault(name: String = Name + "!"): String = name
        class Base(let N: Int = Size) {
            let Own = Name
            var Twice: Int
                get() = N * Size
            init(text: String) { self.init(Size + 1) }
            class Nested(let Size: String) { func Text(): String = "$Name $Size" }
        }
        class Hides(let Name: String) { func Text(): String = "$Name $Size" }
        class Plain(Name: String) { let Kept = Name }
        func Local(Size: Int): String {
            let Name = Name + "-local"
            for Size in 0..<1 { Print(Size) }
            return "$Name $Size"
        }
        func Main() {
            Print(FromDefault())
            Print("${Base().Own} ${Base().Twice} ${Base("").Twice}")
            Print(Base.Nested("s").Text())
            Print(Hides("member").Text())
            Print(Plain("plain").Kept)
            Print(Local(5))
            Print(when 2 { Size -> "size"; else -> "other" })
        }
        """, "top!\ntop 4 6\ntop s\nmember 2\nplain\n0\ntop-local 5\nsize\n");

    [Fact]
    public Task NameOfATypeOrBuiltIn_CanBeThatOfAProperty() => AssertRunsAsync("""
        let Print = "p"
        let Version = "1"
        let Guid = System.Guid.Empty
        let Box = 3
        class Box(let N: Int)
        func Main() {
            Print(Print)
            Print(Version.Length)
            Print(Guid == Guid.Empty)
            Print(Box(4).N + Box)
        }
        """, "p\n1\ntrue\n7\n");

    [Fact]
    public Task Initializer_CanBranchAndNest() => AssertRunsAsync("""
        let Args = 3
        let Kind: Byte = if Args > 2 { 1 } else { 2 }
        let Sum = if Args > 1 {
            var total = 0
            for i in 1...Args { total += i }
            total
        } else { 0 }
        let Label = when Sum { 6 -> "six"; else -> "other" }
        func Main() { Print("$Kind $Sum $Label") }
        """, "1 6 six\n");

    [Fact]
    public async Task InitializerThatThrows_SurfacesAsATypeInitializationException()
    {
        var result = await RunAsync("""
            let Before = Trace()
            let N = Int.Parse("x")
            let After = Trace()
            func Trace(): Int { Print("trace"); return 1 }
            func Main() { Print("Main") }
            """);

        Assert.Equal("trace\n", result.Output);
        var exception = Assert.IsType<TypeInitializationException>(result.Exception);
        Assert.Equal("Program", exception.TypeName);
        Assert.IsType<FormatException>(exception.InnerException);
    }

    [Fact]
    public void OtherAssemblies_SeeStaticPropertiesOfProgram() => WithLoadedProgram("""
        public let Version: String = "1.0"
        public var Calls: Int = 1
            private set
        public var Next: Int
            get() = Calls + 1
            set(v) { Calls = v - 1 }
        internal let Hidden: Int = 2
        func Main() { }
        """, static program =>
    {
        Assert.True(program.IsPublic);
        Assert.Equal(["Version", "Calls", "Next"], program.GetProperties(BindingFlags.Public | BindingFlags.Static).Select(static property => property.Name));
        Assert.Equal("1.0", program.GetProperty("Version")!.GetValue(null));
        var next = program.GetProperty("Next")!;
        next.SetValue(null, 5);
        Assert.Equal(5, next.GetValue(null));
        var calls = program.GetProperty("Calls")!;
        Assert.Equal(4, calls.GetValue(null));
        Assert.Null(calls.GetSetMethod());
        Assert.True(calls.GetSetMethod(nonPublic: true)!.IsAssembly);
    });

    [Fact]
    public async Task AnotherSilkProgram_UsesThePropertiesOfALibrary()
    {
        using var library = new SilkLibrary("Shop", """
            namespace Shop

            public let Name = "corner"
            public var Visits: Int = 1
            public var Total: Int
                get() = Visits * 10
            func Main() { }
            """);

        await AssertRunsAsync("""
            let Visits = 7
            func Main() {
                Shop.Program.Visits += Visits
                Print("${Shop.Program.Name} ${Shop.Program.Visits} ${Shop.Program.Total}")
            }
            """, "corner 8 80\n", library.Options);
    }

    /// <summary>
    /// No code outside the static constructor can take the address of a read-only static field, so the
    /// getter of a <c>let</c> uses a member of <c>field</c> on a copy.
    /// </summary>
    [Fact]
    public async Task GetterOfALet_UsesMembersOfItsField()
        => await AssertRunsAsync("""
            import System
            struct T(let X: Int) { func Twice(): Int = X * 2 }
            struct Pair(let A: T, let B: Int)
            let Number: Int = 5
                get() = field.CompareTo(3) + field.ToString().Length
            let Value: Pair = Pair(T(4), 1)
                get() {
                    Print(field.A.X)
                    Print("$field ${field.A}")
                    return field
                }
            let Day: DateTime = DateTime(2024, 2, 28)
                get() = field.AddDays(1.0)
            let Text: String = "abc"
                get() = "$field${field.Length}"
            func Main() {
                Print(Number)
                Print(Value.B)
                Print(Day.Day)
                Print(Text)
            }
            """, "2\n4\nPair(A=T(X=4), B=1) T(X=4)\n1\n29\nabc3\n");

    [Fact]
    public void TwoPropertiesOfOneName_AreAnErrorAtTheSecond() => AssertDiagnostics(
        "let P = 1\nvar P = 2\nfunc Main() { }",
        "SILK2003 2:5: A symbol named 'P' is already defined in this scope");
}
