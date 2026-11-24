using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Diagnostics;

public sealed class DiagnosticFormatterTests
{
    private static readonly DiagnosticDescriptor TestError = DiagnosticDescriptors.Lexer.InvalidCharacter;

    private static Diagnostic MakeDiagnostic(TextSpan span, params ReadOnlySpan<object> args)
        => new DiagnosticBag().Report(TestError, span, args);

    [Fact]
    public void Format_UsesLineAndColumnOfSpanStart()
    {
        var text = SourceText.From("""
            func Main() {
                Print(x)
            }
            """);
        var offset = text.Text.IndexOf('x');

        var formatted = DiagnosticFormatter.Format(MakeDiagnostic(new TextSpan(offset, 1), "x"), text, "prog.silk");

        Assert.Equal("prog.silk:2:11: error: Invalid character 'x'", formatted);
    }

    [Fact]
    public void Format_FirstCharacter_IsLine1Column1()
    {
        var text = SourceText.From("abc");

        var formatted = DiagnosticFormatter.Format(MakeDiagnostic(new TextSpan(0, 1), "a"), text, "f.silk");

        Assert.Equal("f.silk:1:1: error: Invalid character 'a'", formatted);
    }

    [Fact]
    public void Format_CrLfSource_CountsLinesCorrectly()
    {
        var text = SourceText.From("a\r\nb\r\n  c");
        var offset = text.Text.IndexOf('c');

        var formatted = DiagnosticFormatter.Format(MakeDiagnostic(new TextSpan(offset, 1), "c"), text, "f.silk");

        Assert.Equal("f.silk:3:3: error: Invalid character 'c'", formatted);
    }

    [Fact]
    public void Format_SpanAtEndOfText_DoesNotThrow()
    {
        var text = SourceText.From("ab\n");

        var formatted = DiagnosticFormatter.Format(MakeDiagnostic(new TextSpan(text.Length, 0), "eof"), text, "f.silk");

        Assert.Equal("f.silk:2:1: error: Invalid character 'eof'", formatted);
    }

    [Fact]
    public void Format_DiagnosticWithNotes_AddsANoteLineForEach()
    {
        var text = SourceText.From("""
            func F(a: Int) {}
            func F(b: Int) {}
            """);
        var first = text.Text.IndexOf('a');
        var second = text.Text.IndexOf('b');
        var diagnostic = new DiagnosticBag().Report(
            TestError,
            new TextSpan(first, 1),
            notes: [new DiagnosticNote(new TextSpan(first, 1), "first"), new DiagnosticNote(new TextSpan(second, 1), "second")],
            "a");

        var formatted = DiagnosticFormatter.Format(diagnostic, text, "f.silk");

        Assert.Equal("""
            f.silk:1:8: error: Invalid character 'a'
            f.silk:1:8: note: first
            f.silk:2:8: note: second
            """, formatted);
    }

    [Fact]
    public void FormatLines_DiagnosticWithNotes_GivesItsLineThenALineForEachNote()
    {
        var text = SourceText.From("func F(a: Int) {}\nfunc F(b: Int) {}");
        var first = text.Text.IndexOf('a');
        var second = text.Text.IndexOf('b');
        var diagnostic = new DiagnosticBag().Report(
            TestError,
            new TextSpan(first, 1),
            notes: [new DiagnosticNote(new TextSpan(second, 1), "second")],
            "a");

        Assert.Equal(
            ["f.silk:1:8: error: Invalid character 'a'", "f.silk:2:8: note: second"],
            DiagnosticFormatter.FormatLines(diagnostic, text, "f.silk"));
    }

    [Fact]
    public void Diagnostic_WithoutNotes_HasEmptyNotes()
    {
        Assert.Empty(MakeDiagnostic(new TextSpan(0, 1), "a").Notes);
    }
}
