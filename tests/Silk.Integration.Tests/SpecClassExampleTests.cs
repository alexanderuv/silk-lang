using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The examples of sections 4.2, 4.3 and 4.8 of the language specification that show classes, their
/// construction, visibility and properties, with calls that show what their comments say. The lines
/// marked <c>ERROR</c> are in tests of their own. Other tests run <c>Person</c> with two constructors,
/// <c>Temperature</c> and the top-level <c>Version</c>. The examples that are missing need features that
/// come later.
/// </summary>
public sealed class SpecClassExampleTests
{
    // "Structs Inside Properties and Subscripts"
    private const string Box = """
        struct Counter(var Count: Int) {
            mutating func Increment() {
                Count += 1
            }
        }
        class Box(var Item: Counter)
        """;

    // "Visibility Modifiers"
    private const string Row = "class Row(let Text: String)";

    // "Writing Accessors"
    private const string Account = """
        class Account {
            var Balance: Int = 0
                private set              // read anywhere, assigned only inside Account

            func Pay(amount: Int) { Balance += amount }
        }
        """;

    [Fact]
    public Task StructInAPropertyOfAnObject() => AssertRunsAsync($$"""
        {{Box}}
        func Main() {
            let box = Box(Counter(0))
            box.Item.Count = 5
            Print(box.Item)
            box.Item.Increment()
            Print(box.Item)
        }
        """, "Counter(Count=5)\nCounter(Count=6)\n");

    [Fact]
    public Task TypeThatIsAsVisibleAsTheFunction() => AssertRunsAsync($$"""
        {{Row}}
        func Last(): Row = Row("z")               // OK: both are internal
        func Main() { Print(Last().Text) }
        """, "z\n");

    [Fact]
    public void TypeThatIsLessVisibleThanTheFunction() => AssertDiagnostics($$"""
        {{Row}}
        public func First(): Row = Row("a")
        func Main() { }
        """, "SILK2160 2:22: 'First' is 'public' but shows the type 'Row', which is 'internal'");

    /// <summary>
    /// "Primary Constructor", with the class that has every kind of parameter and the one with defaults.
    /// </summary>
    [Fact]
    public Task PrimaryConstructor() => AssertRunsAsync("""
        class Person(
            let Name: String,        // Read-only property
            var Age: Int,            // Mutable property
            email: String            // Constructor parameter only (not a property)
        )
        class Citizen(
            let Name: String,
            var Age: Int = 0,
            let Country: String = "Unknown"
        )

        func Main() {
            let p = Person("Ann", 30, "ann@example.com")
            p.Age += 1
            Print("${p.Name} ${p.Age}")
            let c = Citizen("Bob", Country: "Peru")
            Print("${c.Name} ${c.Age} ${c.Country}")
        }
        """, "Ann 31\nBob 0 Peru\n");

    /// <summary>
    /// "Initializer Blocks and Additional Constructors", with <c>Print</c> in place of <c>Require</c>, which comes later.
    /// </summary>
    [Fact]
    public Task InitializerBlock() => AssertRunsAsync("""
        class Person(let Name: String) {
            let UpperName: String

            init {
                if Name.Length == 0 { Print("Name cannot be empty") }
                UpperName = Name.ToUpper()
            }
        }

        func Main() {
            Print(Person("Ann").UpperName)
            Person("")
        }
        """, "ANN\nName cannot be empty\n");

    [Fact]
    public Task ConstructionOrder() => AssertRunsAsync("""
        class Page(let Title: String) {
            let Slug: String

            init {
                Slug = Title.ToLower()
                Show()                   // OK: every property is assigned
            }

            func Show() { Print("$Title ($Slug)") }
        }

        func Main() { Page("Home") }
        """, "Home (home)\n");

    [Fact]
    public void ConstructionOrder_UseBeforeEveryPropertyIsAssigned() => AssertDiagnostics("""
        class Page(let Title: String) {
            let Slug: String

            init {
                Show()
                Slug = Title.ToLower()
            }

            func Show() { Print("$Title ($Slug)") }
        }

        func Main() { Page("Home") }
        """, "SILK2144 5:9: 'Show' cannot be used until property 'Slug' is assigned");

    [Fact]
    public Task NestedTypes() => AssertRunsAsync("""
        class Outer(let Name: String) {
            class Inner(let Count: Int)

            func Make(): Inner = Inner(1)
        }

        func Main() {
            let inner = Outer.Inner(2)
            Print(inner.Count + Outer("o").Make().Count)
        }
        """, "3\n");

    [Fact]
    public Task PropertyDeclaration() => AssertRunsAsync("""
        class Person {
            let Name: String = "Unknown"      // Read-only
            var Age: Int = 0                // Mutable
        }

        func Main() {
            let p = Person()
            p.Age = 7
            Print("${p.Name} ${p.Age}")
        }
        """, "Unknown 7\n");

    /// <summary>
    /// "Custom Accessors", with an <c>if</c> in place of <c>Require</c>, which comes later.
    /// </summary>
    [Fact]
    public Task CustomAccessors() => AssertRunsAsync("""
        class Rectangle(let Width: Int, let Height: Int) {
            var Area: Int
                get() = Width * Height

            var Scale: Double = 1.0
                set(value) {
                    if value > 0 { field = value }
                }
        }

        func Main() {
            let r = Rectangle(3, 4)
            r.Scale = 2.5
            r.Scale = -1.0
            Print("${r.Area} ${r.Scale}")
        }
        """, "12 2.5\n");

    [Fact]
    public Task PrivateSetter() => AssertRunsAsync($$"""
        {{Account}}
        func Main() {
            let account = Account()
            account.Pay(5)
            Print(account.Balance)
        }
        """, "5\n");

    [Fact]
    public void PrivateSetter_UsedOutsideTheClass() => AssertDiagnostics($$"""
        {{Account}}
        func Main() { Account().Balance = 5 }
        """, "SILK2085 7:25: Cannot assign to 'Account.Balance' because its setter is private");
}
