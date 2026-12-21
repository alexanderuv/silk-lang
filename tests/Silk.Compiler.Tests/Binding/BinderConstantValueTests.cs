using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A bound expression has a constant value when it is a literal, or a literal
/// converted implicitly to a numeric type.
/// </summary>
public sealed class BinderConstantValueTests
{
    public static TheoryData<string, object> Constants => new()
    {
        { "let x = 42", 42 },
        { "let x = -7", -7 },
        { "let x: UInt8 = 255", (byte)255 },
        { "let x = -0.5", -0.5 },
        { "let x = -1.5f", -1.5f },
        { "let x = true", true },
        { "let x = 'z'", 'z' },
        { "let x = \"s\"", "s" },
        { "let x: Long = 'a'", 97L },
        { "let x: Double = 1.5f", 1.5 },
        { "let x: Int = 'a'", 97 },
    };

    [Theory]
    [MemberData(nameof(Constants))]
    public void Literal_OrLiteralConvertedToANumericType_HasAConstantValue(string body, object expected)
    {
        var value = BindLastInitializer(body).ConstantValue?.BoxedValue;

        Assert.Equal(expected, value);
        Assert.Equal(expected.GetType(), value?.GetType());
    }

    [Theory]
    [InlineData("let x = 1 + 2")]
    [InlineData("let x = \"n${1}\"")]
    [InlineData("let a = 1\nlet x = a")]
    [InlineData("let x = if true { 1 } else { 2 }")]
    [InlineData("let x = !true")]
    [InlineData("let x = 200.ToUInt8()")]
    public void OtherExpressions_HaveNoConstantValue(string body)
    {
        Assert.Null(BindLastInitializer(body).ConstantValue);
    }
}
