using Silk.Compiler.Binding;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A bound expression has a constant value when it is a literal, or a literal
/// converted implicitly to a numeric or nullable type.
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
        { "let x: String? = \"s\"", "s" },
        { "let x: Int? = -7", -7 },
        { "let x: UInt8? = 255", (byte)255 },
        { "let x: Long? = 'a'", 97L },
        { "let x: Double? = 1.5f", 1.5 },
        { "let x: Bool? = true", true },
    };

    [Theory]
    [MemberData(nameof(Constants))]
    public void Literal_OrLiteralConvertedToANumericOrNullableType_HasAConstantValue(string body, object expected)
    {
        var value = BindLastInitializer(body).ConstantValue?.BoxedValue;

        Assert.Equal(expected, value);
        Assert.Equal(expected.GetType(), value?.GetType());
    }

    [Theory]
    [InlineData("String?")]
    [InlineData("Any?")]
    [InlineData("Int?")]
    [InlineData("DayOfWeek?")]
    public void Null_IsAConstant(string type)
        => Assert.Same(ConstantValue.Null, BindLastInitializer($"let x: {type} = null").ConstantValue);

    [Theory]
    [InlineData("let x = 1 + 2")]
    [InlineData("let x = \"n${1}\"")]
    [InlineData("let a = 1\nlet x = a")]
    [InlineData("let x = if true { 1 } else { 2 }")]
    [InlineData("let x = !true")]
    [InlineData("let x = 200.ToUInt8()")]
    [InlineData("let x: Int? = 1 + 2")]
    [InlineData("let x: Any? = 1")]
    [InlineData("let x: Any? = \"s\"")]
    [InlineData("let x = null as String?")]
    [InlineData("let x = \"s\" as String?")]
    [InlineData("let x = 5 as Int?")]
    [InlineData("let x = 5 as? Int")]
    [InlineData("let x: Int? = true ? null : 1")]
    public void OtherExpressions_HaveNoConstantValue(string body)
    {
        Assert.Null(BindLastInitializer(body).ConstantValue);
    }
}
