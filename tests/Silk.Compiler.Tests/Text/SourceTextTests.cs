using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Text;

public sealed class SourceTextTests
{
    [Fact]
    public void From_CreatesSourceText()
    {
        var source = SourceText.From("hello");

        Assert.Equal("hello", source.Text);
        Assert.Equal(5, source.Length);
    }

    [Fact]
    public void From_WithFileName_StoresFileName()
    {
        var source = SourceText.From("hello", "test.silk");

        Assert.Equal("test.silk", source.FileName);
    }

    [Fact]
    public void Indexer_ReturnsCharacterAtPosition()
    {
        var source = SourceText.From("hello");

        Assert.Equal('h', source[0]);
        Assert.Equal('e', source[1]);
        Assert.Equal('o', source[4]);
    }

    [Fact]
    public void GetText_ReturnsSpanContent()
    {
        var source = SourceText.From("hello world");
        var span = new TextSpan(6, 5);

        Assert.Equal("world", source.GetText(span));
    }

    [Fact]
    public void GetLineAndColumn_FirstCharacter_ReturnsLine1Column1()
    {
        var source = SourceText.From("hello");

        var (line, column) = source.GetLineAndColumn(0);

        Assert.Equal(1, line);
        Assert.Equal(1, column);
    }

    [Fact]
    public void GetLineAndColumn_SecondLine_ReturnsCorrectPosition()
    {
        var source = SourceText.From("hello\nworld");

        var (line, column) = source.GetLineAndColumn(6);

        Assert.Equal(2, line);
        Assert.Equal(1, column);
    }

    [Fact]
    public void GetLineAndColumn_MiddleOfSecondLine_ReturnsCorrectColumn()
    {
        var source = SourceText.From("hello\nworld");

        var (line, column) = source.GetLineAndColumn(8);

        Assert.Equal(2, line);
        Assert.Equal(3, column);
    }

    [Fact]
    public void LineCount_SingleLine_Returns1()
    {
        var source = SourceText.From("hello");

        Assert.Equal(1, source.LineCount);
    }

    [Fact]
    public void LineCount_MultipleLines_ReturnsCorrectCount()
    {
        var source = SourceText.From("line1\nline2\nline3");

        Assert.Equal(3, source.LineCount);
    }

    [Fact]
    public void EmptySource_HasLength0()
    {
        var source = SourceText.From("");

        Assert.Equal(0, source.Length);
        Assert.Equal(1, source.LineCount);
    }

    [Fact]
    public void WindowsLineEndings_NormalizedToLf()
    {
        var source = SourceText.From("hello\r\nworld");

        var (line, column) = source.GetLineAndColumn(7);

        Assert.Equal(2, line);
        Assert.Equal(2, column);
    }
}
