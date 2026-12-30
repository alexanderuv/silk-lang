using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Smart casts of the properties of a struct that is held as an object, where a member of an interface can replace it between the
/// test and the use: that is an error, and what its note says gives a program that runs. The others are smart-cast.
/// </summary>
public sealed class SmartCastReplacementTests
{
    private const string Types = """
        interface Resettable { func Reset() }
        interface Again : Resettable { func Twice() { Reset(); Reset() } }
        interface Sized { var Size: Int }
        struct Leaf(let Text: String?)
        struct Box(let Name: String?, let What: Any, let Inner: Leaf) : Again { override mutating func Reset() { self = Box(null, 1, Leaf(null)) } }
        struct Explicit(let Name: String?) : Again { override mutating func Resettable.Reset() { self = Explicit(null) } }
        struct Setter(let Name: String?) : Sized { override var Size: Int get() = 1
            mutating set(value) { self = Setter(null) } }
        struct Steps(let Name: String?) : System.Collections.IEnumerator { override var Current: Any? get() = null
            override mutating func MoveNext(): Bool { self = Steps(null); return false }; override func Reset() { } }
        struct Kept(let Name: String?) : Resettable { override func Reset() { Print("kept") }; mutating func Clear() { self = Kept(null) } }
        struct Stored(let Name: String?) : Sized { override var Size: Int = 1 }
        func Boxed(): Box = Box("abc", "what", Leaf("leaf"))

        """;

    /// <summary>
    /// The unit tests of the binder have the notes themselves.
    /// </summary>
    /// <param name="type">The declared type of <c>r</c> and <c>q</c>, which are the same object.</param>
    /// <param name="value">The value that is in it.</param>
    /// <param name="statement">What has the error.</param>
    /// <param name="error">The error.</param>
    /// <param name="copied">The statement with a copy of the property, which stays the same.</param>
    /// <param name="output">What it prints then.</param>
    [Theory]
    [InlineData("Resettable", "Boxed()", "if r is Box && r.Name != null { q.Reset(); Print(r.Name.Length) }", 57,
        "if r is Box { let name = r.Name; if name != null { q.Reset(); Print(name.Length); Print(r.Name) } }", "3\nnull\n")]
    [InlineData("Again", "Boxed()", "if r is Box && r.Inner.Text != null { q.Twice(); Print(r.Inner.Text.Length) }", 69,
        "if r is Box { let text = r.Inner.Text; if text != null { q.Twice(); Print(text.Length); Print(r.Inner.Text) } }", "4\nnull\n")]
    [InlineData("Any", "Boxed()", "if r is Box && r.Name != null { (q as Resettable).Reset(); Print(r.Name.Length) }", 73,
        "if r is Box { let name = r.Name; if name != null { (q as Resettable).Reset(); Print(name.Length) } }", "3\n")]
    [InlineData("Any?", "Boxed()", "if r is Box { while r.Name != null { (q as Resettable).Reset(); Print(r.Name.Length) } }", 78,
        "if r is Box { let name = r.Name; if name != null { (q as Resettable).Reset(); Print(name.Length) } }", "3\n")]
    [InlineData("Again", "Explicit(\"abcd\")", "if r is Explicit && r.Name != null { q.Reset(); Print(r.Name.Length) }", 62,
        "if r is Explicit { let name = r.Name; if name != null { q.Reset(); Print(name.Length); Print(r.Name) } }", "4\nnull\n")]
    [InlineData("Sized", "Setter(\"ab\")", "if r is Setter && r.Name != null { q.Size = 2; Print(r.Name.Length) }", 61,
        "if r is Setter { let name = r.Name; if name != null { q.Size = 2; Print(name.Length); Print(r.Name) } }", "2\nnull\n")]
    [InlineData("System.Collections.IEnumerator", "Steps(\"ab\")", "if r is Steps && r.Name != null { q.MoveNext(); Print(r.Name.Length) }", 62,
        "if r is Steps { let name = r.Name; if name != null { q.MoveNext(); Print(name.Length); Print(r.Name) } }", "2\nnull\n")]
    [InlineData("Resettable", "Boxed()", "if r is Box && r.Name != null { r.Reset(); Print(r.Name.Length) }", 57,
        "if r is Box { let name = r.Name; if name != null { r.Reset(); Print(name.Length); Print(r.Name) } }", "3\nnull\n")]
    [InlineData("Again", "Boxed()", "if r is Box && r.Name != null { r.Twice(); Print(r.Name.Length) }", 57,
        "if r is Box { let name = r.Name; if name != null { r.Twice(); Print(name.Length); Print(r.Name) } }", "3\nnull\n")]
    [InlineData("Sized", "Setter(\"ab\")", "if r is Setter && r.Name != null { r.Size = 2; Print(r.Name.Length) }", 61,
        "if r is Setter { let name = r.Name; if name != null { r.Size = 2; Print(name.Length); Print(r.Name) } }", "2\nnull\n")]
    [InlineData("Sized", "Setter(\"ab\")", "if r is Setter && r.Name != null { r.Size += 2; Print(r.Name.Length) }", 62,
        "if r is Setter { let name = r.Name; if name != null { r.Size += 2; Print(name.Length); Print(r.Name) } }", "2\nnull\n")]
    public async Task PropertyOfAReplacedStruct_HasToBeCopied(string type, string value, string statement, int column, string copied, string output)
    {
        AssertDiagnostics(InUse(type, value, statement),
            $"SILK2351 15:{column}: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy");
        await AssertRunsAsync(InUse(type, value, copied), output);
    }

    /// <summary>
    /// A struct in no object, or without a member that replaces it there, is the same until the use.
    /// </summary>
    [Theory]
    [InlineData("Resettable", "Boxed()", "if r is Box { let b = r; if b.Name != null { q.Reset(); Print(b.Name.Length) } }", "3\n")]
    [InlineData("Any", "Boxed()", "let b = r as Box; if b.What is String && b.Inner.Text != null { (q as Again).Twice(); Print(b.What.Length + b.Inner.Text.Length) }", "8\n")]
    [InlineData("Resettable", "Kept(\"abc\")", "if r is Kept && r.Name != null { q.Reset(); Print(r.Name.Length) }", "kept\n3\n")]
    [InlineData("Sized", "Stored(\"abc\")", "if r is Stored && r.Name != null { q.Size = 5; Print(r.Name.Length + r.Size) }", "8\n")]
    [InlineData("Sized", "Stored(\"abc\")", "if r is Stored && r.Name != null { r.Size += 5; Print(r.Name.Length + q.Size) }", "9\n")]
    [InlineData("Any?", "Leaf(\"abc\")", "if r is Leaf && r.Text != null { Print(r.Text.Length) }", "3\n")]
    [InlineData("Box?", "Boxed()", "if r != null && r.Name != null { Print(r.Name.Length) }", "3\n")]
    [InlineData("Resettable", "Boxed()", "if r is Box { q.Reset(); let b: Box = r; Print(b.What) }", "1\n")]
    public Task PropertyOfAStructThatStays_IsSmartCast(string type, string value, string statement, string output)
        => AssertRunsAsync(InUse(type, value, statement), output);

    private static string InUse(string type, string value, string statement)
        => $"{Types}func Use(r: {type}, q: {type}) {{\n{statement}\n}}\nfunc Main() {{ let v: {type} = {value}; Use(v, v) }}";
}
