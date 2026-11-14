using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Text;

public sealed class TextSpanTests
{
    [Fact]
    public void Constructor_SetsStartAndLength()
    {
        var span = new TextSpan(5, 10);

        Assert.Equal(5, span.Start);
        Assert.Equal(10, span.Length);
    }

    [Fact]
    public void End_ReturnsStartPlusLength()
    {
        var span = new TextSpan(5, 10);

        Assert.Equal(15, span.End);
    }

    [Fact]
    public void FromBounds_CreatesCorrectSpan()
    {
        var span = TextSpan.FromBounds(5, 15);

        Assert.Equal(5, span.Start);
        Assert.Equal(10, span.Length);
        Assert.Equal(15, span.End);
    }

    [Fact]
    public void Equals_ReturnsTrueForEqualSpans()
    {
        var span1 = new TextSpan(5, 10);
        var span2 = new TextSpan(5, 10);

        Assert.True(span1.Equals(span2));
        Assert.True(span1 == span2);
    }

    [Fact]
    public void Equals_ReturnsFalseForDifferentSpans()
    {
        var span1 = new TextSpan(5, 10);
        var span2 = new TextSpan(5, 11);

        Assert.False(span1.Equals(span2));
        Assert.True(span1 != span2);
    }

    [Fact]
    public void GetHashCode_ReturnsSameValueForEqualSpans()
    {
        var span1 = new TextSpan(5, 10);
        var span2 = new TextSpan(5, 10);

        Assert.Equal(span1.GetHashCode(), span2.GetHashCode());
    }

    [Fact]
    public void ToString_ReturnsReadableFormat()
    {
        var span = new TextSpan(5, 10);

        Assert.Equal("[5..15)", span.ToString());
    }

    [Fact]
    public void ZeroLengthSpan_IsValid()
    {
        var span = new TextSpan(5, 0);

        Assert.Equal(5, span.Start);
        Assert.Equal(0, span.Length);
        Assert.Equal(5, span.End);
    }
}
