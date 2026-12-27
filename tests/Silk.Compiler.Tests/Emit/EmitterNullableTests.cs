using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The signatures and the instructions of nullable types: a <c>?</c> on a value type is a <c>System.Nullable</c>, and on a
/// reference type it is nothing.
/// </summary>
public sealed class EmitterNullableTests
{
    [Fact]
    public void NullableType_InASignature()
        => MetadataTestHelper.Inspect("func F(a: String?, b: Int?): Int? = b\nfunc Main() { }", static reader =>
        {
            var method = reader.MethodDefinitions.Select(reader.GetMethodDefinition).Single(method => reader.GetString(method.Name) == "F");
            var nullable = MetadataTokens.TypeReferenceHandle(1 + reader.TypeReferences.ToList().FindIndex(
                type => reader.GetString(reader.GetTypeReference(type).Name) == "Nullable`1"));
            var scope = reader.GetTypeReference(nullable).ResolutionScope;
            Assert.Equal("System.Runtime", reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name));

            // GENERICINST VALUETYPE Nullable`1 with one argument, I4
            byte[] ofInt = [0x15, 0x11, (byte)CodedIndex.TypeDefOrRefOrSpec(nullable), 1, 0x08];
            Assert.Equal([0x00, 2, .. ofInt, 0x0E, .. ofInt], reader.GetBlobBytes(method.Signature));
        });

    /// <summary>
    /// The value that most members have is on the type, and one that most of a signature has on the method, so that only the
    /// others need an attribute of their own (runtime semantics 10.4).
    /// </summary>
    [Fact]
    public void NullabilityAttributes_AreOnlyWhereAValueDiffers()
        => MetadataTestHelper.Inspect(
            """
            class C(let A: String, let B: String?, let N: Int) {
                func Same(a: String, n: Int): String = a
                func Other(a: String?): String? = a
                func Mixed(a: String, b: String): String? = a
                func Number(n: Int?): Int = 1
            }
            interface Numbers { func Add(n: Int, m: Int?): Int?; let Sum: Int }
            func Main() { }
            """,
            static reader =>
            {
                var type = MetadataTestHelper.FindType(reader, "C");
                Assert.Equal("NullableContextAttribute 1", ValuesOf(type.GetCustomAttributes()));
                var numbers = MetadataTestHelper.FindType(reader, "Numbers");
                Assert.Equal("", ValuesOf(numbers.GetCustomAttributes()));
                Assert.All(numbers.GetMethods().Select(reader.GetMethodDefinition), method => Assert.Equal("", ValuesOf(method.GetCustomAttributes())));
                Assert.Equal(["A: ", "B: NullableAttribute 2", "N: "], type.GetProperties().Select(reader.GetPropertyDefinition)
                    .Select(property => $"{reader.GetString(property.Name)}: {ValuesOf(property.GetCustomAttributes())}"));
                Assert.Equal(
                    [
                        ".ctor: ", "A: ", "B: NullableAttribute 2", "N: ", "get_A: ", "get_B: NullableContextAttribute 2", "get_N: ",
                        "Same: ", "a: ", "n: ", "Other: NullableContextAttribute 2", "a: ", "Mixed: ", ": NullableAttribute 2", "a: ", "b: ", "Number: ", "n: ",
                    ],
                    type.GetMethods().Select(reader.GetMethodDefinition).SelectMany(method => method.GetParameters().Select(reader.GetParameter)
                        .Select(parameter => $"{reader.GetString(parameter.Name)}: {ValuesOf(parameter.GetCustomAttributes())}")
                        .Prepend($"{reader.GetString(method.Name)}: {ValuesOf(method.GetCustomAttributes())}")));

                string ValuesOf(CustomAttributeHandleCollection attributes) => string.Join(' ', attributes.Select(reader.GetCustomAttribute)
                    .Select(attribute => (
                        Name: reader.GetString(reader.GetTypeReference((TypeReferenceHandle)reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent).Name),
                        Value: reader.GetBlobBytes(attribute.Value)))
                    .Where(static attribute => attribute.Name.StartsWith("Nullable", StringComparison.Ordinal))
                    .Select(static attribute => $"{attribute.Name} {attribute.Value[2]}"));
            });

    [Theory]
    // No function checks its parameters for null.
    [InlineData("String?", "String?", "ldarg.0", "ret")]
    [InlineData("Int?", "Int?", "ldarg.0", "ret")]
    [InlineData("Int", "Int?", "ldarg.0", "newobj Nullable<Int32>::.ctor", "ret")]
    [InlineData("Int", "Long?", "ldarg.0", "conv.i8", "newobj Nullable<Int64>::.ctor", "ret")]
    [InlineData("Guid", "Guid?", "ldarg.0", "newobj Nullable<Guid>::.ctor", "ret")]
    // .NET boxes only the value in the '?'.
    [InlineData("Int", "Any?", "ldarg.0", "box Int32", "ret")]
    public void Conversion_ToANullableType(string from, string to, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions($"func F(value: {from}): {to} = value\nfunc Main() {{ }}", "F"));

    [Fact]
    public void Conversion_OfANullableNumber_SkipsNull()
    {
        var il = ILReader.Instructions("func F(value: Int?): Double? = value\nfunc Main() { }", "F");

        ILReader.AssertInOrder(
            il, "ldarg.0", "stloc.0", "ldloca.s 0", "call Nullable<Int32>::get_HasValue", "ldloca.s 0", "call Nullable<Int32>::GetValueOrDefault", "conv.r8",
            "newobj Nullable<Double>::.ctor", "ldloca.s 1", "initobj TypeSpecification", "ldloc.1", "ret");
    }

    [Fact]
    public void Text_IsThatOfTheValue_WithoutBoxing()
    {
        var il = ILReader.Instructions("func F(value: Double?) { Print(value) }\nfunc Main() { }", "F");

        ILReader.AssertInOrder(
            il, "ldarg.0", "call Nullable<Double>::get_HasValue", "call Nullable<Double>::GetValueOrDefault", "call CultureInfo::get_InvariantCulture",
            "call Convert::ToString", "ldstr \"null\"", "call Console::WriteLine");
        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("box", StringComparison.Ordinal));
    }

    [Fact]
    public void TextOfTheLiteralNull_IsAConstant()
        => ILReader.AssertContainsRun(ILReader.MainBody("Print(null)"), "ldstr \"null\"", "call Console::WriteLine");

    [Fact]
    public void TextOfANotNullString_IsNotTestedAgain()
        => Assert.Equal(
            ["ldarg.0", "dup", "brtrue label", "pop", "ldstr \"A value expected to be non-null was null.\"", "newobj NullReferenceException::.ctor", "throw",
                "call Console::WriteLine", "ret"],
            ILReader.Instructions("func F(value: String?) { Print(value!!) }\nfunc Main() { }", "F"));

    /// <summary>
    /// No check follows <c>ToString()</c> where no override can return null.
    /// </summary>
    [Theory]
    [InlineData("Int", "call Int32::ToString")]
    [InlineData("DayOfWeek", "constrained. DayOfWeek", "callvirt Enum::ToString")]
    [InlineData("Point", "call ToString")]
    public void ToStringThatNeverReturnsNull_IsNotChecked(string type, params string[] calls)
        => Assert.Equal(["ldarga.s 0", .. calls, "ret"], ILReader.Instructions($"struct Point(let X: Int)\nfunc F(value: {type}): String = value.ToString()\nfunc Main() {{ }}", "F"));

    /// <summary>
    /// The receiver is tested once, and a struct is used in a local, without a box.
    /// </summary>
    [Theory]
    [InlineData("String?", "Int?", "value?.CompareTo(\"a\")",
        "ldarg.0", "stloc.0", "ldloc.0", "brfalse label", "ldloc.0", "ldstr \"a\"", "callvirt String::CompareTo", "newobj Nullable<Int32>::.ctor", "br label",
        "ldloca.s 1", "initobj TypeSpecification", "ldloc.1", "ret")]
    [InlineData("Any?", "String?", "value?.ToString()",
        "ldarg.0", "stloc.0", "ldloc.0", "brfalse label", "ldloc.0", "callvirt Object::ToString", "dup", "brtrue label", "pop", "ldstr \"A value expected to be non-null was null.\"", "newobj NullReferenceException::.ctor", "throw",
        "br label", "ldnull", "ret")]
    [InlineData("Guid?", "String?", "value?.ToString(\"N\")",
        "ldarg.0", "stloc.0", "ldloca.s 0", "call Nullable<Guid>::get_HasValue", "brfalse label", "ldloca.s 0", "call Nullable<Guid>::GetValueOrDefault", "stloc.1",
        "ldloca.s 1", "ldstr \"N\"", "call Guid::ToString", "br label", "ldnull", "ret")]
    [InlineData("String?", "Char?", "value?[2]",
        "ldarg.0", "stloc.0", "ldloc.0", "brfalse label", "ldloc.0", "ldc.i4.2", "callvirt String::get_Chars", "newobj Nullable<Char>::.ctor", "br label",
        "ldloca.s 1", "initobj TypeSpecification", "ldloc.1", "ret")]
    // One without a value has nothing to do for null.
    [InlineData("System.IO.TextWriter?", "Unit", "value?.Flush()",
        "ldarg.0", "stloc.0", "ldloc.0", "brfalse label", "ldloc.0", "callvirt TextWriter::Flush", "ret")]
    public void SafeCall_TestsTheReceiverOnce(string receiver, string type, string call, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions($"func F(value: {receiver}): {type} = {call}\nfunc Main() {{ }}", "F"));

    /// <summary>
    /// A member of a struct that may be null runs on a copy of the value in a local.
    /// </summary>
    [Theory]
    [InlineData("Point?", "value?.Sum() ?? 0")]
    [InlineData("Point?", "value!!.Sum()")]
    [InlineData("Point?", "value != null ? value.Sum() : 0")]
    [InlineData("Point?", "(value ?? Point(1)).Sum()")]
    [InlineData("Any?", "value is Point ? value.Sum() : 0")]
    public void MemberOfAStructThatMayBeNull_IsCalledWithoutABox(string type, string call)
    {
        var il = ILReader.Instructions($"struct Point(let X: Int) {{ func Sum(): Int = X }}\nfunc F(value: {type}): Int = {call}\nfunc Main() {{ }}", "F");

        Assert.Contains("call Sum", il);
        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("box", StringComparison.Ordinal));
    }

    /// <summary>
    /// The receiver is tested once, and what is assigned only runs after that.
    /// </summary>
    [Theory]
    [InlineData("a?.Count = 5",
        "ldarg.0", "stloc.0", "ldloc.0", "brfalse label", "ldloc.0", "ldc.i4.5", "callvirt set_Count", "ret")]
    [InlineData("a?.Count += 5",
        "ldarg.0", "stloc.0", "ldloc.0", "brfalse label", "ldloc.0", "ldloc.0", "callvirt get_Count", "ldc.i4.5", "add",
        "callvirt set_Count", "ret")]
    [InlineData("a?.Next?.Count = 5",
        "ldarg.0", "stloc.1", "ldloc.1", "brfalse label", "ldloc.1", "callvirt get_Next", "br label", "ldnull", "stloc.0",
        "ldloc.0", "brfalse label", "ldloc.0", "ldc.i4.5", "callvirt set_Count", "ret")]
    public void SafeAssignment_TestsTheReceiverOnce(string statement, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions($"class A(var Count: Int, var Next: A?)\nfunc F(a: A?) {{ {statement} }}\nfunc Main() {{ }}", "F"));

    /// <summary>
    /// The left operand of <c>??</c>, or the one of <c>!!</c>, is tested once, and its value is only converted where there is one.
    /// </summary>
    [Theory]
    [InlineData("a: String?", "a ?? \"b\"",
        "ldarg.0", "stloc.0", "ldloc.0", "brfalse label", "ldloc.0", "br label", "ldstr \"b\"", "ret")]
    [InlineData("a: Version?", "a!!",
        "ldarg.0", "dup", "brtrue label", "pop", "ldstr \"A value expected to be non-null was null.\"", "newobj NullReferenceException::.ctor", "throw", "ret")]
    [InlineData("a: Int?", "a!!",
        "ldarga.s 0", "call Nullable<Int32>::get_HasValue", "brtrue label", "ldstr \"A value expected to be non-null was null.\"",
        "newobj NullReferenceException::.ctor", "throw", "ldarga.s 0", "call Nullable<Int32>::GetValueOrDefault", "ret")]
    [InlineData("a: Int?", "a ?? 5L",
        "ldarg.0", "stloc.0", "ldloca.s 0", "call Nullable<Int32>::get_HasValue", "brfalse label", "ldloca.s 0", "call Nullable<Int32>::GetValueOrDefault", "stloc.1",
        "ldloc.1", "conv.i8", "br label", "ldc.i8 5", "ret")]
    public void CoalesceAndNotNull_TestTheOperandOnce(string parameter, string expression, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions($"func F({parameter}) = {expression}\nfunc Main() {{ }}", "F"));

    /// <summary>
    /// A comparison with null calls no <c>Equals</c>, and two values are only compared where both are present.
    /// </summary>
    [Theory]
    [InlineData("a: String?", "a != null", "ldarg.0", "ldnull", "cgt.un", "ret")]
    [InlineData("a: Version?", "null === a", "ldarg.0", "ldnull", "cgt.un", "ldc.i4.0", "ceq", "ret")]
    [InlineData("a: Int?", "a != null", "ldarg.0", "stloc.0", "ldloca.s 0", "call Nullable<Int32>::get_HasValue", "ret")]
    [InlineData("a: String?, b: String", "a == b", "ldarg.0", "ldarg.1", "call String::op_Equality", "ret")]
    [InlineData("a: Version?, b: Version?", "a === b", "ldarg.0", "ldarg.1", "ceq", "ret")]
    public void EqualityWithoutABranch(string parameters, string comparison, params string[] expected)
        => Assert.Equal(expected, ILReader.Instructions($"func F({parameters}) = {comparison}\nfunc Main() {{ }}", "F"));

    [Fact]
    public void Equality_OfANullableNumberAndAWiderOne_ConvertsOnlyTheValue()
    {
        var il = ILReader.Instructions("func F(a: Int?, b: Long) = a == b\nfunc Main() { }", "F");

        ILReader.AssertInOrder(
            il, "ldarg.0", "stloc.0", "ldarg.1", "stloc.1", "ldloca.s 0", "call Nullable<Int32>::get_HasValue",
            "ldloca.s 0", "call Nullable<Int32>::GetValueOrDefault", "conv.i8", "ldloc.1", "ceq", "ret");
        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("newobj", StringComparison.Ordinal));
    }
}
