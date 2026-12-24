using System.Globalization;
using System.Numerics;
using System.Reflection;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>ToInt()</c> and the other members that convert a number explicitly (rule 3.8.3).
/// </summary>
public sealed class NumericConversionTests
{
    // Each numeric type of Silk with the .NET type that represents it.
    private static readonly (string Name, Type Type)[] NumericTypes =
    [
        ("Int8", typeof(sbyte)), ("Int16", typeof(short)), ("Int", typeof(int)), ("Long", typeof(long)),
        ("UInt8", typeof(byte)), ("UInt16", typeof(ushort)), ("UInt32", typeof(uint)), ("UInt64", typeof(ulong)),
        ("Float", typeof(float)), ("Double", typeof(double)),
    ];

    public static TheoryData<string, string> TypePairs()
    {
        var pairs = new TheoryData<string, string>();
        foreach (var (source, _) in NumericTypes)
        {
            foreach (var (target, _) in NumericTypes)
                pairs.Add(source, target);
        }

        return pairs;
    }

    [Theory]
    [MemberData(nameof(TypePairs))]
    public Task ValueThatFits_IsKept(string source, string target) => AssertBodyRunsAsync($"""
        let value: {source} = {(source switch { "Float" => "100.0f", "Double" => "100.0", _ => "100" })}
        let converted = value.To{target}()
        Print("$converted")
        Print(converted.GetType().Name)
        let typed: {target} = converted
        """, $"100\n{TypeOf(target).Name}\n");

    /// <summary>
    /// The values next to each limit of an integer type convert as .NET's generic math does.
    /// </summary>
    [Theory]
    [MemberData(nameof(TypePairs))]
    public void ValueNearALimit_KeepsItsLowBitsOrStopsAtTheLimit(string source, string target)
        => WithLoadedProgram($"func Convert(value: {source}): {target} = value.To{target}()\nfunc Main() {{ }}", program =>
        {
            var convert = program.GetMethod("Convert", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
            typeof(NumericConversionTests)
                .GetMethod(nameof(CheckConversions), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(TypeOf(source), TypeOf(target))
                .Invoke(null, [convert]);
        });

    private static void CheckConversions<TSource, TTarget>(MethodInfo convert)
        where TSource : struct, INumber<TSource>, IMinMaxValue<TSource>
        where TTarget : struct, INumber<TTarget>
    {
        var isFloatingPoint = typeof(TSource) == typeof(float) || typeof(TSource) == typeof(double);
        List<TSource> values = [TSource.MinValue, TSource.MaxValue];
        foreach (var bits in (ReadOnlySpan<int>)[0, 7, 8, 15, 16, 31, 32, 63, 64])
        {
            // A Double cannot hold the integers next to the largest limits.
            foreach (var near in (ReadOnlySpan<int>)[-1, 0, 1])
            {
                values.Add(TSource.CreateSaturating((Int128.One << bits) + near));
                values.Add(TSource.CreateSaturating(-(Int128.One << bits) + near));
            }

            if (!isFloatingPoint)
                continue;

            foreach (var near in (ReadOnlySpan<double>)[-0.9, 0.9])
            {
                values.Add(TSource.CreateSaturating(Math.Pow(2, bits) + near));
                values.Add(TSource.CreateSaturating(-Math.Pow(2, bits) + near));
            }
        }

        if (isFloatingPoint)
        {
            values.AddRange(((ReadOnlySpan<double>)[double.NaN, double.PositiveInfinity, double.NegativeInfinity, -0.0, 1e20, -1e20, 1e300, 2.9, -2.9])
                .ToArray().Select(TSource.CreateSaturating));
        }

        foreach (var value in values)
        {
            var expected = isFloatingPoint ? TTarget.CreateSaturating(value) : TTarget.CreateTruncating(value);
            var actual = Assert.IsType<TTarget>(convert.Invoke(null, [value]));
            Assert.True(expected.Equals(actual), $"{value} gave {actual}, not {expected}.");
        }
    }

    [Theory]
    [InlineData("5L.ToInt()", "5")]
    [InlineData("200.ToUInt8()", "200")]
    [InlineData("5.ToLong()", "5")]
    [InlineData("5.ToLong().GetType().Name", "Int64")]
    [InlineData("5.ToInt()", "5")]
    [InlineData("UInt64.MaxValue.ToDouble()", "1.8446744073709552E+19")]
    [InlineData("2.9.ToInt()", "2")]
    [InlineData("(-2.9).ToInt()", "-2")]
    [InlineData("-2.9.ToInt()", "-2")] // -(2.9.ToInt())
    [InlineData("16777217.ToFloat()", "16777216")]
    [InlineData("1e300.ToFloat()", "Infinity")]
    [InlineData("Double.NaN.ToFloat()", "NaN")]
    [InlineData("255.9.ToUInt8()", "255")]
    [InlineData("(-0.9).ToUInt8()", "0")]
    [InlineData("(-128.9f).ToInt8()", "-128")]
    [InlineData("(+255).ToUInt8()", "255")]
    [InlineData("(-(+128)).ToInt8()", "-128")]
    [InlineData("(-(+(-2147483648))).ToInt()", "-2147483648")] // Negation wraps around
    [InlineData("9223372036854774784.0.ToLong()", "9223372036854774784")]
    [InlineData("0xFF.ToUInt8()", "255")]
    public Task Literal_IsConverted(string expression, string expected)
        => AssertBodyRunsAsync($"Print({expression})", $"{expected}\n");

    [Theory]
    [InlineData("Long", "5000000000L", "ToInt", "705032704")]
    [InlineData("Int", "300", "ToUInt8", "44")]
    [InlineData("Int", "-1", "ToUInt32", "4294967295")]
    [InlineData("Int", "-1", "ToUInt64", "18446744073709551615")]
    [InlineData("UInt32", "4294967295", "ToLong", "4294967295")]
    [InlineData("UInt32", "4294967295", "ToInt", "-1")]
    [InlineData("UInt64", "UInt64.MaxValue", "ToFloat", "1.8446744E+19")]
    [InlineData("Double", "1e20", "ToInt", "2147483647")]
    [InlineData("Double", "300.0", "ToUInt8", "255")]
    [InlineData("Double", "-1.0", "ToUInt8", "0")]
    [InlineData("Double", "1e20", "ToInt8", "127")]
    [InlineData("Double", "Double.PositiveInfinity", "ToLong", "9223372036854775807")]
    [InlineData("Double", "Double.NaN", "ToLong", "0")]
    [InlineData("Double", "Double.NaN", "ToUInt8", "0")]
    [InlineData("Float", "Float.NaN", "ToInt16", "0")]
    // One more than the middle of two values of Float: rounding to Double first would give the smaller one.
    [InlineData("Long", "4611686293305294849", "ToFloat", "4.6116866E+18")]
    [InlineData("UInt64", "4611686293305294849", "ToFloat", "4.6116866E+18")]
    public Task Variable_IsConverted_WhateverItsValue(string type, string value, string member, string expected)
        => AssertBodyRunsAsync($"let value: {type} = {value}\nPrint(value.{member}())", $"{expected}\n");

    [Theory]
    [InlineData("300.ToUInt8()", "SILK2088 2:1: The value 300 does not fit in 'UInt8'")]
    [InlineData("(-1).ToUInt32()", "SILK2088 2:2: The value -1 does not fit in 'UInt32'")]
    [InlineData("(+300).ToUInt8()", "SILK2088 2:2: The value 300 does not fit in 'UInt8'")]
    [InlineData("(-(+300)).ToUInt8()", "SILK2088 2:2: The value -300 does not fit in 'UInt8'")]
    [InlineData("(+(-(+300.5))).ToUInt8()", "SILK2088 2:2: The value -300.5 does not fit in 'UInt8'")]
    [InlineData("(-(-300L)).ToUInt8()", "SILK2088 2:2: The value 300 does not fit in 'UInt8'")]
    [InlineData("5000000000L.ToInt()", "SILK2088 2:1: The value 5000000000 does not fit in 'Int'")]
    [InlineData("3e10.ToInt()", "SILK2088 2:1: The value 30000000000 does not fit in 'Int'")]
    [InlineData("300.0.ToUInt8()", "SILK2088 2:1: The value 300 does not fit in 'UInt8'")]
    [InlineData("Print((-1.0f).ToUInt64())", "SILK2088 2:8: The value -1 does not fit in 'UInt64'")]
    [InlineData("9223372036854775808.0.ToLong()", "SILK2088 2:1: The value 9.223372036854776E+18 does not fit in 'Long'")]
    [InlineData("1e300.ToUInt64()", "SILK2088 2:1: The value 1E+300 does not fit in 'UInt64'")]
    public void LiteralThatDoesNotFit_IsAnError(string statement, string expected) => AssertErrors(statement, expected);

    [Fact]
    public Task Receiver_IsEvaluatedOnceBeforeTheConversion() => AssertRunsAsync("""
        func Next(value: Int): Int { Print("next"); return value }
        func Small(value: UInt8 = 1.9.ToUInt8()): Int = value.ToInt() * 2
        func Main() {
            Print(Next(300).ToUInt8())
            Print((if Next(1) == 1 { 2.5 } else { 3.5 }).ToInt())
            Print((1 + 2).ToDouble() / 2.0)
            Print(Int.MaxValue.ToInt8())
            Print("abc".Length.ToLong().ToUInt8().ToFloat())
            Print(Small() + Small(value: Next(258).ToUInt8()))
            Next(1).ToLong()
            var n = 1
            Print(n.ToInt().CompareTo(++n))
            Print(n.ToInt().ToString() + n++)
        }
        """, "next\n44\nnext\n2\n1.5\n-1\n3\nnext\n6\nnext\n-1\n22\n");

    [Theory]
    [InlineData("'a'.ToInt()", "SILK2065 2:5: The type 'Char' has no member named 'ToInt'")]
    [InlineData("true.ToInt()", "SILK2065 2:6: The type 'Bool' has no member named 'ToInt'")]
    [InlineData("\"1\".ToInt()", "SILK2065 2:5: The type 'String' has no member named 'ToInt'")]
    [InlineData("NInt(1).ToInt()", "SILK2065 2:9: The type 'NInt' has no member named 'ToInt'")]
    [InlineData("NUInt.Zero.ToLong()", "SILK2065 2:12: The type 'NUInt' has no member named 'ToLong'")]
    [InlineData("Decimal(1).ToInt()", "SILK2065 2:12: The type 'Decimal' has no member named 'ToInt'")]
    [InlineData("let a: Any = 1; a.ToInt()", "SILK2065 2:19: The type 'Any' has no member named 'ToInt'")]
    [InlineData("5.ToInt32()", "SILK2065 2:3: The type 'Int' has no member named 'ToInt32'")]
    [InlineData("5.ToByte()", "SILK2065 2:3: The type 'Int' has no member named 'ToByte'")]
    [InlineData("5.ToChar()", "SILK2065 2:3: The type 'Int' has no member named 'ToChar'")]
    [InlineData("5.ToInt(1)", "SILK2006 2:9: Too many arguments for 'Int.ToInt': it takes 0")]
    [InlineData("5.ToLong(radix: 1)", "SILK2047 2:10: 'Int.ToLong' has no parameter named 'radix'")]
    [InlineData("Int.ToLong()", "SILK2067 2:5: 'Int.ToLong' is not static; use it through a value of type 'Int'")]
    [InlineData("let f = 5.ToLong", "SILK2084 2:11: 'Int.ToLong' is a method and must be called")]
    [InlineData("let f = Int.ToLong", "SILK2067 2:13: 'Int.ToLong' is not static; use it through a value of type 'Int'")]
    [InlineData("var n = 5; n.ToLong = 6", "SILK2024 2:12: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("Print(1).ToInt()", "SILK2016 2:1: An expression of type 'Unit' does not produce a value")]
    public void OtherUse_IsAnError(string statement, string expected) => AssertErrors(statement, expected);

    [Fact]
    public Task PropertyNamedAsAType_HasTheMembers() => AssertRunsAsync("""
        struct S(let Int: Double) { func F(): Int = self.Int.ToInt() }
        func Main() { Print(S(2.5).F()) }
        """, "2\n");

    [Fact]
    public Task Convert_ConvertsWhatTheMembersDoNot() => AssertBodyRunsAsync("""
        Print(Convert.ToChar(65))
        Print(Convert.ToUInt16('A'))
        Print(Convert.ToInt32(2.9))
        """, "A\n65\n3\n");

    [Theory]
    [InlineData("let l = 5L; let i: Int = l", "SILK2026 2:26: Cannot implicitly convert type 'Long' to 'Int' because the conversion could lose data; use 'ToInt()' to convert it")]
    [InlineData("let i = 5; let u: Byte = i", "SILK2026 2:26: Cannot implicitly convert type 'Int' to 'UInt8' because the conversion could lose data; use 'ToUInt8()' to convert it")]
    [InlineData("let i = 5; let u: UInt64 = i", "SILK2026 2:28: Cannot implicitly convert type 'Int' to 'UInt64' because signed and unsigned integers do not mix; use 'ToUInt64()' to convert it")]
    [InlineData("let i = 5; let c: Char = i", "SILK2009 2:26: Cannot convert type 'Int' to 'Char'")]
    [InlineData("let l = 5L; Print(l + 1.5)", "SILK2027 2:21: Operator '+' cannot be applied to operands of type 'Long' and 'Double' because neither converts to the other without losing data; convert one operand explicitly")]
    public void ImplicitConversion_NamesTheMemberToUse(string statement, string expected) => AssertErrors(statement, expected);

    private static Type TypeOf(string name) => NumericTypes.Single(type => type.Name == name).Type;

    private static Task AssertBodyRunsAsync(string body, string expected) => AssertRunsAsync($"func Main() {{\n{body}\n}}", expected);

    private static void AssertErrors(string statement, string expected) => AssertDiagnostics($"func Main() {{\n{statement}\n}}", expected);
}
