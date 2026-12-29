using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Text;

public sealed class SimilarNameTests
{
    [Theory]
    [InlineData("Totl", "Total")]
    [InlineData("Totaal", "Total")]
    [InlineData("Totel", "Total")]
    [InlineData("Lenght", "Length")]
    [InlineData("total", "Total")]
    [InlineData("ID", "Id")]
    [InlineData("tostrign", "ToString")]
    [InlineData("Concatnaet", "Concatenate")]
    public void SimilarName_IsFound(string written, string expected)
        => Assert.Equal(expected, Find(written, "Unrelated", expected, "X"));

    /// <summary>
    /// One letter in four may be wrong, of the shorter name and at most three, and none in a name of three letters or fewer.
    /// </summary>
    [Theory]
    [InlineData("Mix", "Max")]
    [InlineData("Maxx", "Max")]
    [InlineData("Ma", "Max")]
    [InlineData("Tptel", "Total")]
    [InlineData("Lenhgtt", "Length")]
    [InlineData("Conctnetae", "Concatenate")]
    [InlineData("AbcdefghijklmnopqrstWXYZ", "AbcdefghijklmnopqrstUVUV")]
    [InlineData("", "Total")]
    [InlineData("Total", "")]
    public void NameThatIsNotCloseEnough_IsNotFound(string written, string name)
        => Assert.Null(Find(written, name));

    [Fact]
    public void ClosestName_IsFound()
    {
        Assert.Equal("Quantity", Find("Quanttiy", "Quantities", "Quantity"));
        Assert.Equal("total", Find("totl", "Total", "total"));
    }

    [Fact]
    public void NamesThatAreEquallyClose_GiveNone()
    {
        Assert.Null(Find("Hight", "Eight", "Light"));
        Assert.Null(Find("Hight", "Light", "Eight"));
    }

    [Fact]
    public void SameNameTwice_IsFound() => Assert.Equal("Total", Find("Totl", "Total", "Total"));

    [Fact]
    public void WrittenNameItself_IsNotFound() => Assert.Null(Find("Total", "Total"));

    /// <summary>
    /// What cannot be used neither is found nor makes another name ambiguous, and nothing asks about a name that is not close.
    /// </summary>
    [Fact]
    public void NameThatCannotBeUsed_DoesNotCount()
    {
        List<string> asked = [];
        var found = SimilarName.Find("Hight", ["Eight", "Light", "Width"], name =>
        {
            asked.Add(name);
            return name != "Eight";
        });

        Assert.Equal("Light", found);
        Assert.Equal(["Eight", "Light"], asked);
    }

    [Fact]
    public void VeryLongNames_AreCompared()
    {
        var name = new string('a', 1_000_000);
        Assert.Equal($"{name}bc", Find($"{name}cb", $"{name}bc"));
        Assert.Null(Find(name, new string('b', 1_000_000)));
    }

    private static string? Find(string written, params string[] names) => SimilarName.Find(written, names, static _ => true);
}
