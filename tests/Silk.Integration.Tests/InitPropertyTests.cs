using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The C# <c>init</c> properties that a class inherits from a .NET class, which the code that creates its object can set
/// (rule 4.7.3).
/// </summary>
public sealed class InitPropertyTests
{
    [Fact]
    public Task InitBlock_SetsThem() => AssertRunsAsync("""
        class Small : Settings() { init { Size = 7 } }
        func Main() { Print(Small().Size) }
        """, "7\n", WithLibrary);

    [Fact]
    public Task Constructors_SetThem() => AssertRunsAsync("""
        class Small : Settings {
            init { Size = 2 }
            init(size: Int) { Print(Size); Size = size }
            init(a: Int, b: Int) : super() { self.Size = a; super.Size += b }
            init(text: String) : self(5) { Print(Size); Size *= 2; if text == "stop" { return }; Size = 0 }
        }
        class Wide() : Settings() { init(size: Int) : self() { Size = size } }
        func Main() {
            Print(Small(3).Size)
            Print(Small(3, 4).Size)
            Print(Small("stop").Size)
            Print(Wide(6).Size)
            Print(Wide().Size)
        }
        """, "2\n3\n7\n2\n5\n10\n6\n1\n", WithLibrary);

    [Fact]
    public Task EveryFormOfAssignment_SetsThem() => AssertRunsAsync("""
        class Small(size: Int) : Settings() {
            init {
                Size = size
                Size += 2
                self.Size *= 3
                super.Size -= 1
                (self).Size %= 100
                Size++
                Print(++self.Size)
                Print(super.Size--)
                var i = 0
                while i < 3 { Size = if i == 1 { 40 } else { 50 }; i++ }
                Secret = 8
                self[0] = 5
                self[1] += 5
                self[2]++
            }
        }
        func Main() {
            let small = Small(1)
            Print("${small.Size} ${small.Describe()} ${small[0]} ${small[1]} ${small[2]}")
        }
        """, "10\n10\n50 8 1 5 7 4\n", WithLibrary);

    [Fact]
    public Task StructInOne_IsChangedInACopyThatIsStoredBack() => AssertRunsAsync("""
        class Placed : Settings {
            init { Place.X = 5; self.Place.X += 2 }
            init() { }
            init(y: Int) { super.Place.Y = y; Place.X++; Place = Spot(Place.X * 10) }
            init(x: Int, y: Int) { Place.X = x; Place.Y = y }
        }
        func Main() {
            Print(Placed().Place.X)
            Print(Placed(3).Place.X)
            let placed = Placed(1, 2)
            Print("${placed.Place.X} ${placed.Place.Y}")
        }
        """, "7\n80\n1 2\n", WithLibrary);

    [Fact]
    public Task ProtectedSetter_IsUsedInASubclass() => AssertRunsAsync("""
        open class Deep : Settings() { init { Depth = 2 } }
        class Deeper : Deep() { init { Depth += 1; self.Depth *= 10; super.Depth++ } }
        func Main() { Print("${Deep().Depth} ${Deeper().Depth}") }
        """, "2 31\n", WithLibrary);

    [Fact]
    public Task Super_SkipsTheOverride() => AssertRunsAsync("""
        open class Middle : WideSettings()
        class Low : Middle {
            init(level: Int) { Level = level }
            init() { super.Level = 3 }
        }
        class Override : Settings() { init { Level = 4 } }
        func Main() {
            Print(Low(2).Level)
            Print(Low().Level)
            Print(Override().Level)
        }
        """, """
        WideSettings.Level = 2
        Settings.Level = 2
        2
        WideSettings.Level = 3
        Settings.Level = 3
        3
        Settings.Level = 4
        4

        """, WithLibrary);

    [Fact]
    public Task HidingProperty_IsTheOneThatIsSet() => AssertRunsAsync("""
        class Wide : WideSettings() { init { Width = 5000000000; self.Width++; super.Width += 1 } }
        func Main() {
            let wide = Wide()
            let settings: Settings = wide
            Print("${wide.Width} ${settings.Width}")
        }
        """, "5000000002 1\n", WithLibrary);

    [Fact]
    public void Elsewhere_TheyCannotBeSet() => AssertDiagnostics(WithLibrary, """
        class Small : Settings {
            let Other: Settings = Settings()
            let Number: Int = if (true) { Size = 7; 1 } else { 2 }
            var Computed: Int
                get() { Size = 7; return 1 }
                set(value) { self.Size = value }
            init(other: Small) {
                other.Size = 7
                other.Place.X = 7
                Other.Size = 7
                Settings().Size = 7
                (self as Settings).Size = 7
                Serial = 7
                other.Depth++
            }
            func Change() {
                Size = 7
                self.Size += 7
                super.Size++
                Place.X = 7
                self[0] = 7
            }
            class Nested { init(small: Small) { small.Size = 7 } }
        }
        class Defaults(size: Int = if (true) { Size = 7; 1 } else { 2 }) : Settings()
        class Preset : IPresetting { init { self.Preset = 7 } }
        open class Open() : Settings() { init { Level = 7 } }
        class Method() : Settings() { func Take(n: Int = if (true) { Size = 7; 1 } else { 2 }) { } }
        func Main() { Settings().Size = 7 }
        """,
        "SILK2085 3:35: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 5:17: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 6:27: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 8:15: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2087 9:21: Cannot change 'X' because property 'Place' can only be set while the object is created",
        "SILK2085 10:15: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 11:20: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 12:28: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 13:9: Cannot assign to 'Settings.Serial' because its setter is internal",
        "SILK2085 14:15: Cannot assign to 'Settings.Depth' because it can only be set while the object is created",
        "SILK2085 17:9: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 18:14: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 19:15: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2087 20:15: Cannot change 'X' because property 'Place' can only be set while the object is created",
        "SILK2085 21:13: Cannot assign to 'Settings.subscript' because it can only be set while the object is created",
        "SILK2085 23:47: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2120 25:40: The default value of constructor parameter 'size' cannot use 'self'",
        "SILK2085 26:42: Cannot assign to 'IPresetting.Preset' because it can only be set while the object is created",
        "SILK2245 27:41: Using 'Level' during construction runs a subclass's override before the subclass's own properties are assigned",
        "SILK2085 28:62: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 29:26: Cannot assign to 'Settings.Size' because it can only be set while the object is created");

    /// <summary>
    /// The setter is one of .NET, which could use the whole object, so it waits for the properties of the class as any other does.
    /// </summary>
    [Fact]
    public void PropertiesOfTheClass_AreAssignedFirst() => AssertDiagnostics(WithLibrary, """
        class Small : Settings() { let Own: Int; init { Size = 7; Own = 1; Size = 8 } }
        class Ordinary : Vehicle() { let Own: Int; init { Speed = 7; Own = 1; Speed = 8 } }
        func Main() { }
        """,
        "SILK2144 1:49: 'Size' cannot be used until property 'Own' is assigned",
        "SILK2144 2:51: 'Speed' cannot be used until property 'Own' is assigned");

    [Fact]
    public async Task ClassOfASilkLibraryBetween_LeavesThemToItsSubclasses()
    {
        using var library = new SilkLibrary(
            "Middles",
            "namespace Middles\npublic open class Middle() : Settings() { init { Size = 2; Depth = 3 } }\nfunc Main() { }",
            WithLibrary);
        await AssertRunsAsync("""
            import Middles
            class Low() : Middle() { init { Size += 5; super.Depth *= 2 } }
            func Main() { Print("${Middle().Size} ${Middle().Depth} ${Low().Size} ${Low().Depth}") }
            """, "2 3 7 6\n", library.Options);
    }
}
