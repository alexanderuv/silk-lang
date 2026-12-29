using Silk.Testing;

namespace Silk.Integration.Tests;

/// <summary>
/// The note about a similar name names what the program meant: with that name in place of the misspelled one, it runs.
/// </summary>
public sealed class SimilarNameTests
{
    private const string Library = """
        public class Shelf(let Capacity: Int) {
            internal let Capacite: Int = 0
            func Describe(): String = "holds ${Capacity}"
        }
        class Shelve { }
        func Main() { }
        """;

    [Theory]
    [InlineData("class Order(let Total: Int)\nfunc Main() { let order = Order(5); Print(order.Totl) }", "Totl", "5\n")]
    [InlineData("func Main() { let count = 5; Print(cuont) }", "cuont", "5\n")]
    [InlineData("func Double(n: Int): Int = n * 2\nfunc Main() { Print(Duoble(4)) }", "Duoble", "8\n")]
    [InlineData("func Main() { Print(\"abc\".Lenght) }", "Lenght", "3\n")]
    [InlineData("func Main() { Print(Math.Flor(1.5)) }", "Flor", "1\n")]
    [InlineData("import System.Text.StringBuidler\nfunc Main() { Print(1) }", "StringBuidler", "1\n")]
    [InlineData("func Main() { Print(DayOfWeek.Firday) }", "Firday", "Friday\n")]
    [InlineData("namespace App\nimport Shefl\nfunc Main() { Print(1) }", "Shefl", "1\n")]
    // What is internal to the library is no suggestion, although it is as close or closer.
    [InlineData("func Main() { Print(Shelf(3).Capacit) }", "Capacit", "3\n")]
    [InlineData("func Main() { Print(Shefl(3).Describe()) }", "Shefl", "holds 3\n")]
    public async Task SuggestedName_MakesTheProgramRun(string source, string name, string output)
    {
        using var library = new SilkLibrary("shelves", Library);
        var (diagnostics, _) = ProgramRunner.CompileWithErrors(source, library.Options);
        var note = Assert.Single(Assert.Single(diagnostics).Notes);
        Assert.Equal(name, source[note.Span.Start..note.Span.End]);
        var similar = note.Message["Did you mean '".Length..^"'?".Length];
        var result = await ProgramRunner.RunAsync(source.Replace(name, similar), options: library.Options);
        Assert.Equal((null, output), (result.Exception, result.Output));
    }
}
