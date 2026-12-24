using Silk.Compiler;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes that extend a .NET class and override its members (rules 4.8 to 4.9.6 and 10.5.4).
/// </summary>
public sealed class DotNetOverrideTests
{
    /// <summary>
    /// A class extends <c>Exception</c>, overrides <c>Message</c> with <c>super.Message</c> in it, and .NET uses the override.
    /// </summary>
    [Fact]
    public Task Exception_IsExtendedAndItsMessageOverridden()
        => AssertRunsAsync(
            """
            import System
            open class MyError(message: String, let Code: Int) : Exception(message)
            class Detailed(message: String, code: Int) : MyError(message, code) {
                override var Message: String
                    get() = "${super.Message} ($Code)"
            }
            func Main() {
                let plain = MyError("a", 1)
                let any: Any = plain
                Print("${plain.Message} ${plain.Code} ${any is Exception} ${any is Detailed}")
                let detailed: Exception = Detailed("b", 2)
                Print("${detailed.Message} ${detailed is MyError}")
                Print(detailed.ToString())
            }
            """,
            """
            a 1 true false
            b (2) true
            Detailed: b (2)

            """,
            WithLibrary);

    /// <summary>
    /// The methods of <c>TextWriter</c> that a subclass leaves alone call its overrides, and a <c>protected</c> member can be
    /// overridden and call the one of the base class.
    /// </summary>
    [Fact]
    public Task TextWriter_WritesThroughTheOverrides()
        => AssertRunsAsync(
            """
            import System
            import System.IO
            import System.Text
            class Upper(let Target: StringBuilder) : TextWriter() {
                override var Encoding: Encoding
                    get() = Encoding.UTF8
                override func Write(value: Char) { Target.Append(Char.ToUpperInvariant(value)) }
                override protected func Dispose(disposing: Bool) {
                    Print("disposing $disposing")
                    super.Dispose(disposing)
                }
            }
            func Main() {
                let text = StringBuilder()
                let writer = Upper(text)
                writer.WriteLine("abc")
                let base: TextWriter = writer
                base.Write(12)
                Print("${text.ToString() == "ABC" + Environment.NewLine + "12"} ${base.Encoding.WebName}")
                Clients.Use(writer)
            }
            """,
            """
            true utf-8
            using
            disposing true

            """,
            WithLibrary);

    /// <summary>
    /// Members of every kind are overridden, with other parameter names, more specific types and a new setter visibility, and
    /// are called by C# code of the base class. A <c>protected internal</c> one is overridden as a <c>protected</c> one.
    /// </summary>
    [Fact]
    public Task MembersOfEveryKind_AreCalledByTheBaseClass()
        => AssertRunsAsync(
            """
            import System
            abstract class Base(override let Title: String) : Recorder() {
                override func Count(what: String): Int = what.Length
            }
            class Tape(title: String) : Base(title) {
                override var Volume: Int
                    get() = super.Volume * 2
                    set(value) { super.Volume = value }
                override let Source: String = "deck"
                override func Record(time: Int, name: String, day: DayOfWeek, side: Char, speed: Double): String
                    = "<" + super.Record(time, name, day, side, speed) + ">"
                override func Pay(price: Decimal, day: DateTime): String = "paid " + super.Pay(price, day)
                override protected func Mark(): String = "tape " + super.Mark()
                override func Copy(): Tape = Tape("$Title copy")
                func Marks(): String = "${Mark()} ${self.Mark()}"
            }
            func Main() {
                let tape = Tape("t")
                Print(tape.Report())
                Print("${tape.Marks()} ${tape.Copy().Marks()} ${tape.Source.Length} ${tape.Volume}")
                let base: Recorder = tape
                Print("${base.Source} ${base.Copy().Title} ${base.Volume}")
            }
            """,
            """
            t 24 deck <30 take Friday A 1.5> paid 2.5 1 1 tape recorder t copy
            tape recorder tape recorder tape recorder tape recorder 4 24
            deck t copy 24

            """,
            WithLibrary);

    /// <summary>
    /// A call of an override may leave out what the overridden method has a default value for, which is the constant in the
    /// metadata of that, also when it is overridden again (rule 4.9.3).
    /// </summary>
    [Fact]
    public Task DefaultValues_AreThoseOfTheOverriddenMethod()
        => AssertRunsAsync(
            """
            import System
            open class Tape : Recorder() {
                override let Title: String = "tape"
                override func Count(what: String): Int = 0
                override func Record(time: Int, name: String, day: DayOfWeek, side: Char, speed: Double): String = "$time $name $day $side $speed"
                override func Pay(price: Decimal, day: DateTime): String = "$price ${day.Year}"
                func Own(): String = Record(name: "own")
            }
            class Disc : Tape() {
                override func Record(a: Int, b: String, c: DayOfWeek, d: Char, e: Double): String = "disc " + super.Record(a, side: d)
                override func Count(what: String): Int = 1
            }
            func Main() {
                let tape = Tape()
                Print("${tape.Record()} | ${tape.Record(5)} | ${tape.Record(name: "n", side: 'B')} | ${tape.Pay()} | ${tape.Own()}")
                Print("${Disc().Record(e: 2.0)} | ${(Disc() as Tape).Record(speed: 3.0)}")
            }
            """,
            """
            30 take Friday A 1.5 | 5 take Friday A 1.5 | 30 n Friday B 1.5 | 2.5 1 | 30 own Friday A 1.5
            disc 30 take Friday A 1.5 | disc 30 take Friday A 1.5

            """,
            WithLibrary);

    /// <summary>
    /// A property without a getter in .NET gets one from the override, whose setter still overrides the other.
    /// </summary>
    [Fact]
    public Task PropertyThatCannotBeRead_IsOverriddenAndImplemented()
        => AssertRunsAsync(
            """
            import System
            class Box : Mailbox() { override var Letter: String = "" }
            class Bin : Mailbox(), ISlot {
                var Count: Int = 0
                override var Letter: String
                    get() = "$Count"
                    set(value) { Count += 1; super.Letter = value }
            }
            class Old : Mailbox(), ISlot
            struct Hole(override var Letter: String) : ISlot
            func Main() {
                let box = Box()
                box.Deliver("a")
                let bin = Bin()
                bin.Deliver("b")
                bin.Drop("c")
                Print("${box.Letter} ${bin.Letter}")
                Old().Drop("d")
                let slot: ISlot = Hole("")
                slot.Drop("e")
                Print((slot as Hole).Letter)
            }
            """,
            """
            Mailbox got b
            Mailbox got c
            a 2
            Mailbox got d
            e

            """,
            WithLibrary);

    /// <summary>
    /// The accessors of a .NET property can have any name, by which the runtime would not find what an override overrides.
    /// </summary>
    [Fact]
    public async Task PropertyWhoseAccessorHasAnotherName_IsOverridden()
    {
        using var directory = new TemporaryDirectory();
        // The tests have the library already, so the changed copy has another name.
        var library = File.ReadAllBytes(typeof(Recorder).Assembly.Location);
        "ask"u8.CopyTo(library.AsSpan(library.AsSpan().IndexOf("\0get_Title\0"u8) + 1));
        "\0Moss"u8.CopyTo(library.AsSpan(library.AsSpan().IndexOf("\0Silk.TestLibrary\0"u8)));
        var path = directory.Combine("Moss.TestLibrary.dll");
        File.WriteAllBytes(path, library);

        await AssertRunsAsync(
            """
            class Tape(override let Title: String) : System.Recorder() { override func Count(what: String): Int = 0 }
            func Main() { Print(Tape("t").Report().Substring(0, 4)) }
            """,
            "t 11\n",
            CompilationOptions.Default with { ReferencePaths = [path] });
    }

    /// <summary>
    /// A class that is not <c>abstract</c> must override every abstract member of its .NET base class, itself or in a class
    /// between (rule 4.24).
    /// </summary>
    [Fact]
    public void AbstractMembersThatAreLeftOut_AreReportedAtTheClass()
        => AssertDiagnostics(
            WithLibrary,
            """
            import System.IO
            class Writer : TextWriter() { override func Write(value: Char) { } }
            abstract class Partial : System.Recorder() { override let Title: String = "" }
            class Full : Partial()
            class Square : System.PartialForm()
            class Closed : System.FullForm()
            func Main() { }
            """,
            "SILK2198 2:7: 'Writer' does not implement 'TextWriter.Encoding: Encoding'",
            "SILK2198 4:7: 'Full' does not implement 'Recorder.Count(String): Int'",
            "SILK2198 5:7: 'Square' does not implement 'Form.Corners: Int'");

    /// <summary>
    /// A C# class can override one accessor of an abstract property and leave the other to its subclasses.
    /// </summary>
    [Fact]
    public Task AbstractAccessorThatAClassBetweenLeavesOut_IsOverridden()
        => AssertRunsAsync(
            "import System\nclass A : FixedLamp() { override var Light: Int = 1 }\nfunc Main() { Print(A().Brighten()) }", "2\n", WithLibrary);

    /// <inheritdoc cref="AbstractAccessorThatAClassBetweenLeavesOut_IsOverridden"/>
    [Fact]
    public void AbstractAccessorThatIsLeftOut_IsReportedAtTheClass()
        => AssertDiagnostics(
            WithLibrary,
            "import System\nclass A : FixedLamp()\nclass B : FixedLamp() { override let Light: Int = 1 }\nfunc Main() { }",
            "SILK2198 2:7: 'A' does not implement 'Lamp.Light: Int'",
            "SILK2211 3:38: Property 'Light' must have a setter because 'FixedLamp.Light' has one");

    /// <summary>
    /// An override of a .NET member follows the same rules as one of a Silk member.
    /// </summary>
    [Theory]
    [InlineData("override let Title: Int = 1", "SILK2126 2:53: 'Title' returns 'Int', but 'Recorder.Title' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override func Copy(): Any = self", "SILK2126 2:55: 'Copy' returns 'Any', but 'Recorder.Copy' returns 'Recorder'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("func Copy(): Recorder = self", "SILK2122 2:38: 'Copy' must be marked 'override' because it overrides 'Recorder.Copy'")]
    [InlineData("let Source: String = \"\"", "SILK2122 2:37: 'Source' must be marked 'override' because it overrides 'Recorder.Source'")]
    [InlineData("override public func Mark(): String = \"\"", "SILK2163 2:42: 'Mark' must be 'protected' like 'Recorder.Mark'")]
    [InlineData("override let Volume: Int = 1", "SILK2211 2:46: Property 'Volume' must have a setter because 'Recorder.Volume' has one")]
    [InlineData("override var Volume: Int = 1\ninternal set", "SILK2213 3:1: The setter of 'Volume' must be 'protected' like that of 'Recorder.Volume'")]
    [InlineData("override func Copy(deep: Bool = true): Recorder = self", "SILK2125 2:47: 'Copy(Bool)' overrides nothing; 'Recorder' declares 'Copy()'")]
    [InlineData("override func Record(a: Int = 1, b: String, c: DayOfWeek, d: Char, e: Double): String = \"\"", "SILK2199 2:63: Parameter 'a' cannot have a default value in an override; the overridden member declares the defaults")]
    [InlineData("override func Report(): String = \"\"", "SILK2196 2:47: Cannot override 'Recorder.Report' because it is not virtual in .NET")]
    public void WrongOverride_IsReported(string member, string expected)
        => AssertDiagnostics(WithLibrary, $"import System\nabstract class C : Recorder() {{ {member} }}\nfunc Main() {{ }}", expected);

    /// <summary>
    /// A subclass in another assembly cannot see an <c>internal</c> or <c>private protected</c> member, so it overrides neither.
    /// </summary>
    [Fact]
    public void MemberThatOnlyItsAssemblySees_CannotBeOverridden()
        => AssertDiagnostics(
            WithLibrary,
            """
            class C : System.Vault() {
                override func Key(): String = ""
                override func Turn(times: Int): String = ""
            }
            func Main() { }
            """,
            "SILK2066 2:19: 'Key' is internal and cannot be used here",
            "SILK2066 3:19: 'Turn' is private protected and cannot be used here");

    /// <summary>
    /// The base class of the .NET one can be generic. Its members have the types that the .NET class gives them, and the
    /// overrides of that one can be overridden again.
    /// </summary>
    [Fact]
    public Task OverridesInASubclassOfAGenericClass_AreOverridden()
        => AssertRunsAsync(
            """
            import System.Net.Mail
            class Guests : MailAddressCollection() {
                override protected func InsertItem(at: Int, item: MailAddress) {
                    Print("insert ${item.Address} at $at")
                    super.InsertItem(at, item)
                }
            }
            func Main() {
                let guests = Guests()
                guests.Add("a@b.c")
                guests.Add("d@e.f")
                Print(guests)
            }
            """,
            "insert a@b.c at 0\ninsert d@e.f at 1\na@b.c, d@e.f\n");

    /// <summary>
    /// Compound assignments of an overridden property read and store it once, by name, on <c>self</c> and on <c>super</c>.
    /// </summary>
    [Fact]
    public Task OverriddenProperty_IsChangedByCompoundAssignments()
        => AssertRunsAsync(
            """
            import System
            class Radio(override let Title: String) : Recorder() {
                override var Volume: Int
                    get() = super.Volume
                    protected set(value) { Print("set $value"); super.Volume = value }
                override protected func Count(what: String): Int = 3
                func Turn() { Volume += 5; self.Volume += 2; super.Volume += 1 }
            }
            func Main() {
                let radio = Radio("r")
                radio.Turn()
                let recorder: Recorder = radio
                Print("${radio.Volume} ${recorder.Volume}")
            }
            """,
            "set 6\nset 8\n9 9\n",
            WithLibrary);

    /// <summary>
    /// No program can override a member of a kind that Silk cannot declare yet, and the error says why (rule 10.5.4).
    /// </summary>
    [Theory]
    [InlineData("var Changed: Int = 1", "Changed", "Silk cannot declare events yet")]
    [InlineData("var Start: Int = 1", "Start", "Silk cannot declare 'init' setters yet")]
    [InlineData("let Nick: String = \"\"", "Nick", "its signature has a nullable type, which is not yet supported")]
    [InlineData("func Echo(value: Int): Int = 1", "Echo", "Silk cannot declare generic methods yet")]
    [InlineData("func Find(key: String, value: Int): Bool = true", "Find", "Silk cannot declare 'out' parameters yet")]
    [InlineData("func Grow(value: Int) { }", "Grow", "Silk cannot declare 'ref' parameters yet")]
    [InlineData("func Peek(value: Int): Int = 1", "Peek", "Silk cannot declare 'in' parameters yet")]
    [InlineData("func Sum(value: Int): Int = 1", "Sum", "Silk cannot declare 'params' parameters yet")]
    [InlineData("func Quote(text: String): String = \"\"", "Quote", "its signature has a nullable type, which is not yet supported")]
    [InlineData("func Number(value: Int): String = \"\"", "Number", "its signature has a nullable type, which is not yet supported")]
    [InlineData("func Length(values: Any): Int = 1", "Length", "its signature has a generic type, which is not yet supported")]
    [InlineData("func Width(text: String): Int = 1", "Width", "its signature has a 'ref struct' type, which is not yet supported")]
    [InlineData("func Run(action: Any) { }", "Run", "its signature has a delegate type, which is not yet supported")]
    public void MemberThatSilkCannotDeclare_CannotBeOverridden(string member, string name, string reason)
        => AssertDiagnostics(
            WithLibrary,
            $"class C : System.Intricate() {{\noverride {member}\n}}\nfunc Main() {{ }}",
            $"SILK2196 2:{(member.StartsWith("func", StringComparison.Ordinal) ? 15 : 14)}: Cannot override 'Intricate.{name}' because {reason}");
}
