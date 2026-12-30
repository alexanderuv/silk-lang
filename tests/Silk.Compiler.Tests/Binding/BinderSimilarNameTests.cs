using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// An error about a name that does not exist says which similar one the same lookup finds.
/// </summary>
public sealed class BinderSimilarNameTests
{
    private const string Declarations = """
        open class Base {
            protected let Inherited: Int = 1
            private let Concealed: Int = 1
            func Reset() { }
        }
        class Order(let Total: Int) : Base() {
            class Line { }
            private let Secret: Int = 1
            func Restart() { }
            func Test() {
                $TEST
            }
        }
        let Discount: Int = 5
        func Announce(message: String, volume: Int = 1) { }
        func F(order: Order, count: Int, text: String, maybe: Order?) {
            $CODE
        }
        """;

    private const string SmartCast = """
        interface ISized {
            let Volume: Int
            func Resize()
        }
        interface INamed {
            let Label: String
            let Vilume: Int
        }
        func F(a: ISized) {
            if a is INamed { $CODE }
        }
        """;

    /// <summary>
    /// Each <paramref name="name"/> is the misspelled one in <paramref name="statement"/>, where the note is.
    /// </summary>
    [Theory]
    // Variables, parameters and properties of the top level.
    [InlineData("Print(cuont)", "cuont", "count")]
    [InlineData("let price = 1; Print(prcie)", "prcie", "price")]
    [InlineData("Print(Discuont)", "Discuont", "Discount")]
    [InlineData("var price = 1; prcie = 2", "prcie", "price")]
    [InlineData("Print(ordr.Total)", "ordr", "order")]
    // Functions, and types that are created.
    [InlineData("Anounce(\"\")", "Anounce", "Announce")]
    [InlineData("Pritn(1)", "Pritn", "Print")]
    [InlineData("Print(Ordr(1).Total)", "Ordr", "Order")]
    // Types and namespaces.
    [InlineData("let a: Ordr = order", "Ordr", "Order")]
    [InlineData("let a: Sting = text", "Sting", "String")]
    [InlineData("let a: Order.Lien = Order.Line()", "Lien", "Line")]
    [InlineData("let a: System.Txet.StringBuilder? = null", "Txet", "Text")]
    [InlineData("let a: System.Text.StringBuidler? = null", "StringBuidler", "StringBuilder")]
    [InlineData("let a: Systme.Text.StringBuilder? = null", "Systme", "System")]
    [InlineData("Consoel.WriteLine(1)", "Consoel", "Console")]
    [InlineData("Systme.Console.WriteLine(1)", "Systme", "System")]
    [InlineData("System.Consoel.WriteLine(1)", "Consoel", "Console")]
    [InlineData("let a = System.Text.StringBuidler()", "StringBuidler", "StringBuilder")]
    // Members, declared or inherited, of a value or a type, of the program or of .NET.
    [InlineData("Print(order.Totl)", "Totl", "Total")]
    [InlineData("order.Restrat()", "Restrat", "Restart")]
    [InlineData("order.Resett()", "Resett", "Reset")]
    [InlineData("Print(order.ToSrting())", "ToSrting", "ToString")]
    [InlineData("Print(maybe?.Totl)", "Totl", "Total")]
    [InlineData("Print(text.Lenght)", "Lenght", "Length")]
    [InlineData("Print(text.tolower())", "tolower", "ToLower")]
    [InlineData("Print(count.ToLnog())", "ToLnog", "ToLong")]
    [InlineData("Print(Int.MaxVlaue)", "MaxVlaue", "MaxValue")]
    [InlineData("Console.WritLine(1)", "WritLine", "WriteLine")]
    [InlineData("let a = Order.Lien()", "Lien", "Line")]
    [InlineData("let a: DayOfWeek = .Mondya", "Mondya", "Monday")]
    // Arguments and labels.
    [InlineData("Announce(mesage: \"\")", "mesage", "message")]
    [InlineData("Announce(\"\", volum: 2)", "volum", "volume")]
    [InlineData("outer@ while true { while true { break@uoter } }", "uoter", "outer")]
    public void MisspelledName_IsNoted(string statement, string name, string similar)
        => AssertNote(Declarations.Replace("$TEST", ""), "$CODE", statement, name, similar);

    [Theory]
    [InlineData("Print(Totl)", "Totl", "Total")]
    [InlineData("Print(Secrte)", "Secrte", "Secret")]
    [InlineData("Print(self.Secrte)", "Secrte", "Secret")]
    [InlineData("Print(Inheritde)", "Inheritde", "Inherited")]
    [InlineData("Restrat()", "Restrat", "Restart")]
    [InlineData("let a = Lien()", "Lien", "Line")]
    [InlineData("super.Resett()", "Resett", "Reset")]
    [InlineData("Print(self@Ordr.Total)", "Ordr", "Order")]
    public void MisspelledNameInAType_IsNoted(string statement, string name, string similar)
        => AssertNote(Declarations.Replace("$CODE", ""), "$TEST", statement, name, similar);

    [Theory]
    [InlineData("System.Txet", "Txet", "Text")]
    [InlineData("Systme.Text", "Systme", "System")]
    [InlineData("System.Text.StringBuidler", "StringBuidler", "StringBuilder")]
    public void MisspelledImport_IsNoted(string import, string name, string similar)
        => AssertNote("import $CODE", "$CODE", import, name, similar);

    [Fact]
    public void KeywordAsAName_IsNotedAsItIsWritten()
        => AssertNote("func F(`while`: Int) { $CODE }", "$CODE", "Print(whlie)", "whlie", "`while`");

    /// <summary>
    /// What a value that may be null has is found out in a trial, whose error is the one that is reported.
    /// </summary>
    [Theory]
    [InlineData("Lenght")]
    [InlineData("Lenght()")]
    public void MemberOfAValueThatMayBeNull_IsNoted(string member)
        => AssertNote("func F(text: String?) { text.$CODE }", "$CODE", member, "Lenght", "Length");

    [Theory]
    [InlineData("Print(a.Voluem)", "Voluem", "Volume")]
    [InlineData("a.Resiez()", "Resiez", "Resize")]
    [InlineData("Print(a.Lable)", "Lable", "Label")]
    public void MemberOfAnyTypeOfASmartCast_IsNoted(string statement, string name, string similar)
        => AssertNote(SmartCast, "$CODE", statement, name, similar);

    [Fact]
    public void MembersOfTwoTypesOfASmartCast_AreEquallyClose() => AssertNoNote(SmartCast.Replace("$CODE", "Print(a.Valume)"));

    [Theory]
    [InlineData("Print(DayOfWeek.Mondya)", "Mondya", "Monday")]
    [InlineData("Print(DayOfWeek.ComparTo(DayOfWeek))", "ComparTo", "CompareTo")]
    public void MemberOfAValueWithTheNameOfItsType_IsNoted(string statement, string name, string similar)
        => AssertNote("func F(DayOfWeek: DayOfWeek) { $CODE }", "$CODE", statement, name, similar);

    /// <summary>
    /// The name still means the declared type, and not the one that a test proves.
    /// </summary>
    [Fact]
    public void MemberOfASmartCastValueWithTheNameOfItsType_IsNoted()
    {
        AssertNoNote("func F(IComparable: IComparable) { if IComparable is String { Print(IComparable.Emtpy) } }");
        AssertNote(
            "interface INamed { let Label: String }\nopen class Shape { class Corner { } }\nfunc F(Shape: Shape) { if Shape is INamed { let a = Shape.$CODE() } }",
            "$CODE", "Cornre", "Cornre", "Corner");
    }

    /// <summary>
    /// What an interface declares by mistake is not known where it is inherited, so it may be meant.
    /// </summary>
    [Theory]
    [InlineData("func F(a: $NAME)")]
    [InlineData("func F(a: IShape.$NAME)")]
    [InlineData("func F() { Print($NAME) }")]
    [InlineData("func F() { $NAME() }")]
    public void NameOfATypeInAnInterface_Counts(string member)
    {
        Assert.Equal("Did you mean 'Eight'?", Assert.Single(NotesOn("Eigth")).Message);
        if (!member.Contains("IShape", StringComparison.Ordinal))
            Assert.Empty(NotesOn("Hight"));

        IEnumerable<DiagnosticNote> NotesOn(string name)
            => Assert.Single(
                ErrorsIn($"interface IShape {{ class Eight {{ }} }}\nclass Light {{ }}\ninterface J : IShape {{ {member.Replace("$NAME", name)} }}"),
                error => error.Message.Contains($"{name}'", StringComparison.Ordinal)).Notes;
    }

    [Fact]
    public void TypeBesideANamespace_IsNoted()
        => AssertNote("func F(a: System.$CODE) { }", "$CODE", "Bufferr", "Bufferr", "Buffer");

    [Theory]
    // Nothing is close, or the name is too short.
    [InlineData("Print(price)")]
    [InlineData("let sum = 1; Print(sun)")]
    [InlineData("order.Finish()")]
    [InlineData("let a: Widget? = null")]
    [InlineData("Announce(sound: \"\")")]
    [InlineData("outer@ while true { break@loop }")]
    // Two are equally close.
    [InlineData("let eight = 1; let light = 2; Print(hight)")]
    // The similar one cannot be used there: it is not visible, not in scope, or it is static where the other is not.
    [InlineData("Print(order.Secrte)")]
    [InlineData("Print(order.Conceald)")]
    [InlineData("Print(order.Inheritde)")]
    [InlineData("Print(later1); let later = 1")]
    [InlineData("if true { let inner = 1 }; Print(innr)")]
    [InlineData("Print(Order.Totl)")]
    [InlineData("order.Lien()")]
    [InlineData("Print(Int.ToSrting())")]
    [InlineData("let a: Exception.Lien? = null")]
    // A namespace is no type.
    [InlineData("let a: Systme? = null")]
    [InlineData("let a: System.Colections? = null")]
    public void NameWithoutASimilarOne_HasNoNote(string statement)
        => AssertNoNote(Declarations.Replace("$TEST", "").Replace("$CODE", statement));

    /// <summary>
    /// What has an error in its declaration may be meant as well as anything else.
    /// </summary>
    [Theory]
    [InlineData("class C { let Eight: Foo = 1; let Light: Int = 1 }\nfunc F(c: C) { Print(c.Hight) }")]
    [InlineData("class C { let Eight: Foo = 1; let Light: Int = 1; func F() { Print(Hight) } }")]
    [InlineData("let Eight: Foo = 1\nlet Light: Int = 1\nfunc F() { Print(Hight) }")]
    [InlineData("import System.Foo as Eight\nclass Light { }\nfunc F() { let a: Hight? = null }")]
    public void NameThatIsAlsoLikeOneWithAnError_HasNoNote(string source)
    {
        var error = Assert.Single(ErrorsIn(source), static error => error.Message.Contains("'Hight'", StringComparison.Ordinal));
        Assert.Empty(error.Notes);
    }

    [Theory]
    [InlineData("class C { let Eight: Foo = 1 }\nfunc F(c: C) { Print(c.Eigth) }")]
    [InlineData("class C { object Eight }\nfunc F(c: C.Eigth) { }")]
    public void NameOfWhatHasAnError_IsNoted(string source)
        => Assert.Equal("Did you mean 'Eight'?", Assert.Single(ErrorsIn(source)[^1].Notes).Message);

    /// <summary>
    /// The value has the name of a type that has the member, which the error says: the name is right.
    /// </summary>
    [Fact]
    public void MemberOfTheHiddenType_HasNoNote()
        => AssertNoNote("class C(let Lines: Int) { }\nfunc F(Console: C) { Console.WriteLine(1) }");

    private static void AssertNote(string program, string place, string code, string name, string similar)
    {
        var source = program.Replace(place, code);
        var (error, text) = CompileWithError(source);
        var note = Assert.Single(error.Notes);
        Assert.Equal($"Did you mean '{similar}'?", note.Message);
        Assert.Equal((source.IndexOf(code, StringComparison.Ordinal) + code.LastIndexOf(name, StringComparison.Ordinal), name), (note.Span.Start, text.GetText(note.Span)));
    }

    private static void AssertNoNote(string source)
    {
        var (error, _) = CompileWithError(source);
        Assert.Matches("does not exist|could not be found|has no member|has no parameter|no enclosing loop", error.Message);
        Assert.Empty(error.Notes);
    }

    private static (Diagnostic Error, SourceText Text) CompileWithError(string source)
        => (Assert.Single(ErrorsIn(source)), SourceText.From(source));

    private static List<Diagnostic> ErrorsIn(string source)
        => [.. Analyze($"{source}\nfunc Main() {{ }}").Diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];
}
