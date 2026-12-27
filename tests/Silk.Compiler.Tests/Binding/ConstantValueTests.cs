using System.Globalization;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A <see cref="ConstantValue"/> is a compile-time value of a primitive type. It
/// converts to wider numeric types exactly, and refuses conversions that would lose data.
/// </summary>
public sealed class ConstantValueTests
{
    public static TheoryData<string, long, object> IntegerConversions => new()
    {
        { "Int8", -128, (sbyte)-128 },
        { "Int16", -32768, (short)-32768 },
        { "Int", int.MinValue, int.MinValue },
        { "Long", long.MinValue, long.MinValue },
        { "UInt8", 255, (byte)255 },
        { "UInt16", 65535, (ushort)65535 },
        { "UInt32", uint.MaxValue, uint.MaxValue },
        { "UInt64", long.MaxValue, (ulong)long.MaxValue },
        { "Float", -16777216, -16777216f },
        { "Double", 9007199254740992, 9007199254740992d },
    };

    [Theory]
    [MemberData(nameof(IntegerConversions))]
    public void LongConstant_ConvertsToEveryNumericTypeThatHoldsIt(string targetName, long value, object expected)
    {
        var target = Enum.Parse<SpecialType>(targetName);
        var converted = ConstantValue.Create(value).ConvertTo(target);

        Assert.Equal(target, converted.Type);
        Assert.Equal(expected, converted.BoxedValue);
        Assert.Equal(expected.GetType(), converted.BoxedValue?.GetType());
    }

    [Theory]
    [InlineData("Int8", 128)]
    [InlineData("Int16", -32769)]
    [InlineData("Int", 2147483648)]
    [InlineData("UInt8", 256)]
    [InlineData("UInt16", -1)]
    [InlineData("UInt32", 4294967296)]
    [InlineData("UInt64", -1)]
    public void IntegerConstant_DoesNotConvertToATypeThatCannotHoldIt(string targetName, long value)
    {
        var target = Enum.Parse<SpecialType>(targetName);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(value).ConvertTo(target));
    }

    [Theory]
    [InlineData("Float", 16777217)]
    [InlineData("Double", 9007199254740993)]
    [InlineData("Double", long.MaxValue)]
    public void IntegerConstant_DoesNotConvertToAFloatingPointTypeThatRoundsIt(string targetName, long value)
    {
        var target = Enum.Parse<SpecialType>(targetName);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(value).ConvertTo(target));
    }

    [Fact]
    public void IntegerPart_IsTheValueWithoutItsFraction()
    {
        Assert.Equal(-5, ConstantValue.Create(-5).IntegerPart);
        Assert.Equal('a', ConstantValue.Create('a').IntegerPart);
        Assert.Equal(ulong.MaxValue, ConstantValue.CreateFromBoxed(ulong.MaxValue).IntegerPart);
        Assert.Equal(255, ConstantValue.Create(255.9).IntegerPart);
        Assert.Equal(-2, ConstantValue.Create(-2.9f).IntegerPart);
        Assert.Equal(0, ConstantValue.Create(-0.9).IntegerPart);
        Assert.Equal(Int128.One << 63, ConstantValue.Create(9223372036854775808.0).IntegerPart);
        Assert.Equal(Int128.MaxValue, ConstantValue.Create(1e300).IntegerPart);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(true).IntegerPart);
    }

    [Fact]
    public void Negate_KeepsTheTypeAndWrapsAround()
    {
        Assert.Equal(-5, ConstantValue.Create(5).Negate().BoxedValue);
        Assert.Equal(int.MinValue, ConstantValue.Create(int.MinValue).Negate().BoxedValue);
        Assert.Equal(long.MinValue, ConstantValue.Create(long.MinValue).Negate().BoxedValue);
        Assert.Equal(1.5f, ConstantValue.Create(-1.5f).Negate().BoxedValue);
        Assert.Equal(-1.5, ConstantValue.Create(1.5).Negate().BoxedValue);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create('a').Negate());
    }

    [Fact]
    public void UInt64Constant_ConvertsToFloatingPointWhenExact()
    {
        var value = ConstantValue.Create(1L << 40).ConvertTo(SpecialType.UInt64);

        Assert.Equal(1099511627776d, value.ConvertTo(SpecialType.Double).DoubleValue);
        Assert.Equal(1099511627776f, value.ConvertTo(SpecialType.Float).SingleValue);
    }

    [Fact]
    public void NarrowSignedConstant_IsSignExtended()
    {
        var minusOne = ConstantValue.Create(-1).ConvertTo(SpecialType.Int8);

        Assert.Equal(-1L, minusOne.ConvertTo(SpecialType.Long).Int64Value);
        Assert.Equal(-1d, minusOne.ConvertTo(SpecialType.Double).DoubleValue);
    }

    [Fact]
    public void UnsignedConstant_IsZeroExtended()
    {
        var max = ConstantValue.Create(4294967295L).ConvertTo(SpecialType.UInt32);

        Assert.Equal(4294967295L, max.ConvertTo(SpecialType.Long).Int64Value);
        Assert.Equal(4294967295L, max.ConvertTo(SpecialType.UInt64).Int64Value);
        Assert.Equal(4294967295d, max.ConvertTo(SpecialType.Double).DoubleValue);
        Assert.Throws<InvalidOperationException>(() => max.ConvertTo(SpecialType.Int));
    }

    [Fact]
    public void UInt64Constant_ReadsBackAsInt64AndBoxesAsUInt64()
    {
        var constant = ConstantValue.Create(long.MaxValue).ConvertTo(SpecialType.UInt64);

        Assert.Equal(long.MaxValue, constant.Int64Value);
        Assert.Equal((ulong)long.MaxValue, constant.BoxedValue);
    }

    [Fact]
    public void Char_ConvertsToItsCodeUnit()
    {
        Assert.Equal(97L, ConstantValue.Create('a').ConvertTo(SpecialType.Long).BoxedValue);
        Assert.Equal(97, ConstantValue.Create('a').ConvertTo(SpecialType.Int).BoxedValue);
        Assert.Equal(97d, ConstantValue.Create('a').ConvertTo(SpecialType.Double).BoxedValue);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create('\uFFFF').ConvertTo(SpecialType.Int8));
    }

    [Fact]
    public void Float_ConvertsToDoubleExactly()
    {
        var converted = ConstantValue.Create(0.1f).ConvertTo(SpecialType.Double);

        Assert.Equal((double)0.1f, converted.DoubleValue);
    }

    [Theory]
    [InlineData("Int")]
    [InlineData("Float")]
    [InlineData("Char")]
    public void BoolOrStringConstant_DoesNotConvertToAnotherType(string targetName)
    {
        var target = Enum.Parse<SpecialType>(targetName);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(true).ConvertTo(target));
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create("1").ConvertTo(target));
    }

    [Fact]
    public void Double_DoesNotNarrowToFloat()
    {
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(1.5).ConvertTo(SpecialType.Float));
    }

    [Fact]
    public void Conversion_ToItsOwnType_IsTheSameConstant()
    {
        var constant = ConstantValue.Create("s");

        Assert.Same(constant, constant.ConvertTo(SpecialType.String));
    }

    [Fact]
    public void Constant_OfEveryPrimitive_KnowsItsTypeAndBoxesAsItsValue()
    {
        (ConstantValue Constant, SpecialType Type, object Boxed)[] cases =
        [
            (ConstantValue.Create(1).ConvertTo(SpecialType.Int8), SpecialType.Int8, (sbyte)1),
            (ConstantValue.Create(1).ConvertTo(SpecialType.Int16), SpecialType.Int16, (short)1),
            (ConstantValue.Create(1), SpecialType.Int, 1),
            (ConstantValue.Create(1L), SpecialType.Long, 1L),
            (ConstantValue.Create(1).ConvertTo(SpecialType.UInt8), SpecialType.UInt8, (byte)1),
            (ConstantValue.Create(1).ConvertTo(SpecialType.UInt16), SpecialType.UInt16, (ushort)1),
            (ConstantValue.Create(1).ConvertTo(SpecialType.UInt32), SpecialType.UInt32, 1u),
            (ConstantValue.Create(1).ConvertTo(SpecialType.UInt64), SpecialType.UInt64, 1UL),
            (ConstantValue.Create(1.5f), SpecialType.Float, 1.5f),
            (ConstantValue.Create(1.5), SpecialType.Double, 1.5),
            (ConstantValue.Create('c'), SpecialType.Char, 'c'),
            (ConstantValue.Create("s"), SpecialType.String, "s"),
            (ConstantValue.Create(true), SpecialType.Bool, true),
        ];

        foreach (var (constant, type, boxed) in cases)
        {
            Assert.Equal(type, constant.Type);
            Assert.Equal(boxed, constant.BoxedValue);
            Assert.Equal(boxed.GetType(), constant.BoxedValue?.GetType());
        }
    }

    [Fact]
    public void ValueAccessors_RejectAConstantOfAnotherType()
    {
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create("s").Int64Value);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create('c').Int64Value);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(1.5).SingleValue);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(1.5f).DoubleValue);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(97).CharValue);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(1).BooleanValue);
        Assert.Throws<InvalidOperationException>(() => ConstantValue.Create(1).StringValue);
    }

    [Fact]
    public void Constants_AreEqualWhenTheirTypesAndValuesAre()
    {
        Assert.Equal(ConstantValue.Create(1), ConstantValue.Create(1));
        Assert.Equal(ConstantValue.Create(1).GetHashCode(), ConstantValue.Create(1).GetHashCode());
        Assert.Equal(ConstantValue.Create("a"), ConstantValue.Create("a"));
        Assert.NotEqual(ConstantValue.Create(1), ConstantValue.Create(1L));
        Assert.NotEqual(ConstantValue.Create(1), ConstantValue.Create(2));
        Assert.NotEqual(ConstantValue.Create(0.0), ConstantValue.Create(-0.0));
        Assert.Equal(ConstantValue.Create(double.NaN), ConstantValue.Create(double.NaN));
    }

    [Theory]
    [InlineData(-5L, "-5")]
    [InlineData(long.MinValue, "-9223372036854775808")]
    public void Long_ReadsBackAsInt64(long value, string text)
    {
        var constant = ConstantValue.Create(value);

        Assert.Equal(value, constant.Int64Value);
        Assert.Equal(text, constant.ToString());
    }

    public static TheoryData<object, string> BoxedValues => new()
    {
        { sbyte.MinValue, "Int8" },
        { short.MinValue, "Int16" },
        { int.MinValue, "Int" },
        { long.MinValue, "Long" },
        { byte.MaxValue, "UInt8" },
        { ushort.MaxValue, "UInt16" },
        { uint.MaxValue, "UInt32" },
        { ulong.MaxValue, "UInt64" },
        { 0.1f, "Float" },
        { double.NaN, "Double" },
        { 'c', "Char" },
        { true, "Bool" },
        { "s", "String" },
    };

    [Theory]
    [MemberData(nameof(BoxedValues))]
    public void CreateFromBoxed_KeepsTheTypeAndTheValue(object boxed, string type)
    {
        var constant = ConstantValue.CreateFromBoxed(boxed);

        Assert.Equal(type, constant.Type.ToString());
        Assert.Equal(boxed, constant.BoxedValue);
    }

    [Fact]
    public void CreateFromBoxed_OfAnotherType_Throws()
        => Assert.Throws<ArgumentException>("value", static () => ConstantValue.CreateFromBoxed(1m));

    [Fact]
    public void UInt64ThatNoLongHolds_DoesNotConvertAsItsBits()
    {
        var constant = ConstantValue.CreateFromBoxed(ulong.MaxValue);
        Assert.Throws<InvalidOperationException>(() => constant.ConvertTo(SpecialType.Long));
        Assert.Throws<InvalidOperationException>(() => constant.ConvertTo(SpecialType.Double));

        Assert.Equal(9223372036854775808d, ConstantValue.CreateFromBoxed(1UL << 63).ConvertTo(SpecialType.Double).DoubleValue);
    }

    [Fact]
    public void ToString_FormatsTheValueInvariantly()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NegativeSign = "~";
        var previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = culture;

            Assert.Equal("1.5", ConstantValue.Create(1.5).ToString());
            Assert.Equal("-1.5", ConstantValue.Create(-1.5f).ToString());
            Assert.Equal("-5", ConstantValue.Create(-5L).ToString());
            Assert.Equal("true", ConstantValue.Create(true).ToString());
            Assert.Equal("'c'", ConstantValue.Create('c').ToString());
            Assert.Equal("\"s\"", ConstantValue.Create("s").ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Null_IsAConstantOfItsOwn()
    {
        Assert.Same(ConstantValue.Null, ConstantValue.CreateFromBoxed(null));
        Assert.True(ConstantValue.Null.IsNull);
        Assert.Null(ConstantValue.Null.BoxedValue);
        Assert.Equal("null", ConstantValue.Null.ToString());
        Assert.False(ConstantValue.Create(0).IsNull);
        Assert.NotEqual(ConstantValue.Null, ConstantValue.Create(0));
    }

    [Theory]
    [InlineData(5, "Long", 5L)]
    [InlineData((byte)5, "Int", 5)]
    [InlineData((sbyte)-5, "Int16", (short)-5)]
    [InlineData('a', "Int", 97)]
    [InlineData(5, "Int", 5)]
    [InlineData("a", "String", "a")]
    [InlineData(1.5f, "Double", 1.5)]
    [InlineData(16777217, "Float", 16777216f)] // The nearest one
    [InlineData(ulong.MaxValue, "Double", 18446744073709551616.0)]
    [InlineData(ulong.MaxValue, "Long", null)]
    [InlineData(-1, "UInt32", null)]
    [InlineData(1.5, "Float", null)]
    [InlineData(1.5, "Int", null)]
    [InlineData(97, "Char", null)]
    [InlineData("a", "Int", null)]
    [InlineData(1, "Bool", null)]
    public void Widen_ConvertsAsCSharpDoes(object value, string target, object? expected)
        => Assert.Equal(expected, ConstantValue.CreateFromBoxed(value).Widen(Enum.Parse<SpecialType>(target))?.BoxedValue);
}
