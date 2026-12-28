using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Compiles Silk source and decodes the IL of an emitted method into a readable
/// instruction list, so emitter tests can assert on properties of the code produced.
/// </summary>
/// <remarks>
/// Each instruction is its mnemonic followed by a rendered operand: integer and
/// floating-point constants, the string of <c>ldstr</c>, <c>Type::Name</c> for
/// calls (<c>Type&lt;Argument&gt;::Name</c> for one of a constructed type), the local
/// or argument index, and <c>label</c> for branch targets (branch offsets are not
/// stable enough to assert on).
/// <para>
/// Emitter tests assert exact instructions only where the IL is the rule: the <c>.un</c>
/// forms of unsigned operations, comparisons that stay false for NaN, the <c>ldnull; throw</c>
/// after a call that never returns, the end of a body whose end can't be reached, and the
/// arguments a caller passes to a <c>$default</c> stub.
/// Elsewhere they assert properties (an instruction is used or absent, instructions come in an
/// order), never the position of an instruction, and the integration tests run the programs
/// for their behavior.
/// </para>
/// </remarks>
internal static class ILReader
{
    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => f.GetValue(null))
        .OfType<OpCode>()
        .ToDictionary(op => op.Value);

    /// <summary>
    /// Compiles <paramref name="source"/> (which must have no errors) as module
    /// <paramref name="moduleName"/> through the harness, which checks that the assembly passes
    /// <see cref="IlVerifier"/>, and returns its bytes. The options are the default ones unless
    /// <paramref name="options"/> are given.
    /// </summary>
    public static byte[] CompileToBytes(string source, string moduleName = "il", CompilationOptions? options = null)
        => ProgramRunner.CompileToBytes(source, moduleName, options);

    /// <summary>
    /// Asserts that <paramref name="run"/> appears in <paramref name="instructions"/> as
    /// consecutive instructions, wherever it starts.
    /// </summary>
    public static void AssertContainsRun(IReadOnlyList<string> instructions, params string[] run)
    {
        for (var start = 0; start + run.Length <= instructions.Count; start++)
        {
            if (instructions.Skip(start).Take(run.Length).SequenceEqual(run))
                return;
        }

        Assert.Fail($"Expected the run [{string.Join(", ", run)}] in [{string.Join(", ", instructions)}]");
    }

    /// <summary>
    /// Asserts that <paramref name="expected"/> appear in <paramref name="instructions"/> in
    /// that order, with any other instructions between them.
    /// </summary>
    public static void AssertInOrder(IReadOnlyList<string> instructions, params string[] expected)
    {
        var next = 0;
        foreach (var instruction in instructions)
        {
            if (next < expected.Length && instruction == expected[next])
                next++;
        }

        Assert.True(
            next == expected.Length,
            $"Expected [{string.Join(", ", expected)}] in that order in [{string.Join(", ", instructions)}]");
    }

    /// <summary>
    /// Whether <paramref name="instruction"/> branches, conditionally or not.
    /// </summary>
    public static bool IsBranch(string instruction) => instruction.EndsWith(" label", StringComparison.Ordinal);

    /// <summary>
    /// Compiles <paramref name="source"/> (which must have no errors) and returns the
    /// instructions of the method named <paramref name="methodName"/>.
    /// </summary>
    public static IReadOnlyList<string> Instructions(string source, string methodName = "Main", CompilationOptions? options = null)
        => Instructions(CompileToBytes(source, options: options), methodName);

    /// <summary>
    /// Returns the instructions of the method of <paramref name="image"/>, an assembly, named
    /// <paramref name="methodName"/>.
    /// </summary>
    public static IReadOnlyList<string> Instructions(byte[] image, string methodName)
        => ReadMethodBody(image, methodName, (reader, body) => Decode(reader, body.GetILContent().AsSpan()));

    /// <summary>
    /// Returns the instructions of the method of <paramref name="image"/>, an assembly, that
    /// <paramref name="typeName"/> declares as <paramref name="methodName"/> with parameters of the
    /// names <paramref name="parameterNames"/>, separated by commas.
    /// </summary>
    public static IReadOnlyList<string> Instructions(byte[] image, string typeName, string methodName, string parameterNames)
        => ReadMethodBody(
            image,
            (reader, method) => MemberName(reader, method.GetDeclaringType()) == typeName && Signature(reader, method) == $"{methodName}({parameterNames})",
            (reader, body) => Decode(reader, body.GetILContent().AsSpan()));

    /// <summary>
    /// Compiles <paramref name="source"/> (which must have no errors) and returns the
    /// <c>maxstack</c> of the method named <paramref name="methodName"/>.
    /// </summary>
    public static int MaxStack(string source, string methodName = "Main")
        => ReadMethodBody(CompileToBytes(source), methodName, (_, body) => body.MaxStack);

    /// <summary>
    /// Compiles <paramref name="source"/> and describes the exception regions of <paramref name="methodName"/> in the order they are listed:
    /// the kind, the caught type, and the offsets where the <c>try</c> block and the handler start and end.
    /// </summary>
    public static IReadOnlyList<(ExceptionRegionKind Kind, string CaughtType, Range Try, Range Handler)> ExceptionRegions(string source, string methodName = "Main")
        => ReadMethodBody(CompileToBytes(source), methodName, static (reader, body) => body.ExceptionRegions
            .Select(region => (
                region.Kind,
                region.CatchType.IsNil ? "" : reader.GetString(reader.GetTypeReference((TypeReferenceHandle)region.CatchType).Name),
                region.TryOffset..(region.TryOffset + region.TryLength),
                region.HandlerOffset..(region.HandlerOffset + region.HandlerLength)))
            .ToList());

    private static T ReadMethodBody<T>(byte[] image, string methodName, Func<MetadataReader, MethodBodyBlock, T> read)
        => ReadMethodBody(image, (reader, method) => reader.GetString(method.Name) == methodName, read);

    private static T ReadMethodBody<T>(byte[] image, Func<MetadataReader, MethodDefinition, bool> isMethod, Func<MetadataReader, MethodBodyBlock, T> read)
    {
        using var pe = new PEReader(new MemoryStream(image));
        var reader = pe.GetMetadataReader();

        var method = reader.MethodDefinitions
            .Select(reader.GetMethodDefinition)
            .Single(m => isMethod(reader, m));
        return read(reader, pe.GetMethodBody(method.RelativeVirtualAddress));
    }

    /// <summary>
    /// Returns the instructions of <c>Main</c> for a program whose Main body is
    /// <paramref name="body"/>, without the trailing <c>ret</c>, if it has one: a body whose end
    /// can't be reached may not.
    /// </summary>
    public static IReadOnlyList<string> MainBody(string body, CompilationOptions? options = null)
    {
        var instructions = Instructions($$"""
            func Main() {
            {{body}}
            }
            """, options: options);
        return instructions is [.., "ret"] ? [.. instructions.SkipLast(1)] : instructions;
    }

    private static List<string> Decode(MetadataReader reader, ReadOnlySpan<byte> il)
    {
        List<string> result = [];
        var position = 0;

        while (position < il.Length)
        {
            short value = il[position++];
            if (value == 0xFE)
                value = (short)(0xFE00 | il[position++]);

            var opCode = OpCodesByValue[value];
            var operandBytes = il[position..];
            var operand = opCode.OperandType switch
            {
                OperandType.InlineNone => null,
                OperandType.ShortInlineI => Invariant((sbyte)operandBytes[0]),
                OperandType.ShortInlineVar => Invariant(operandBytes[0]),
                OperandType.InlineVar => Invariant(BitConverter.ToUInt16(operandBytes)),
                OperandType.InlineI => Invariant(BitConverter.ToInt32(operandBytes)),
                OperandType.InlineI8 => Invariant(BitConverter.ToInt64(operandBytes)),
                OperandType.ShortInlineR => Invariant(BitConverter.ToSingle(operandBytes)),
                OperandType.InlineR => Invariant(BitConverter.ToDouble(operandBytes)),
                OperandType.ShortInlineBrTarget or OperandType.InlineBrTarget => "label",
                OperandType.InlineString => $"\"{reader.GetUserString(MetadataTokens.UserStringHandle(BitConverter.ToInt32(operandBytes) & 0xFFFFFF))}\"",
                OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType or OperandType.InlineField
                    => MemberName(reader, MetadataTokens.EntityHandle(BitConverter.ToInt32(operandBytes))),
                _ => throw new NotSupportedException($"Operand type {opCode.OperandType} of {opCode.Name}"),
            };

            position += OperandSize(opCode.OperandType);
            result.Add(operand is null ? opCode.Name ?? throw new UnreachableException() : $"{opCode.Name} {operand}");
        }

        return result;
    }

    private static string Invariant(IFormattable value) => value.ToString(null, CultureInfo.InvariantCulture);

    private static int OperandSize(OperandType type) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineI or OperandType.ShortInlineVar or OperandType.ShortInlineBrTarget => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        _ => 4,
    };

    private static string MemberName(MetadataReader reader, EntityHandle handle) => handle.Kind switch
    {
        HandleKind.MethodDefinition => MethodDefinitionName(reader, (MethodDefinitionHandle)handle),
        HandleKind.MemberReference => MemberReferenceName(reader, reader.GetMemberReference((MemberReferenceHandle)handle)),
        HandleKind.MethodSpecification => ConstructedMethodName(reader, reader.GetMethodSpecification((MethodSpecificationHandle)handle)),
        HandleKind.TypeReference => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)handle).Name),
        HandleKind.TypeDefinition => reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)handle).Name),
        HandleKind.FieldDefinition => reader.GetString(reader.GetFieldDefinition((FieldDefinitionHandle)handle).Name),
        _ => handle.Kind.ToString(),
    };

    /// <summary>
    /// Renders a method by its name, followed by its parameter names when other methods
    /// of its type share that name (overloads), so a call shows which overload it targets.
    /// </summary>
    private static string MethodDefinitionName(MetadataReader reader, MethodDefinitionHandle handle)
    {
        var method = reader.GetMethodDefinition(handle);
        var name = reader.GetString(method.Name);
        var isOverloaded = reader.GetTypeDefinition(method.GetDeclaringType()).GetMethods()
            .Count(other => reader.GetString(reader.GetMethodDefinition(other).Name) == name) > 1;
        return isOverloaded ? Signature(reader, method) : name;
    }

    /// <summary>Renders <c>Name(param, names)</c>.</summary>
    private static string Signature(MetadataReader reader, MethodDefinition method)
        => $"{reader.GetString(method.Name)}({string.Join(", ", method.GetParameters().Select(p => reader.GetString(reader.GetParameter(p).Name)))})";

    /// <summary>
    /// Compiles <paramref name="source"/> (which must have no errors) and returns the
    /// names of its methods in definition order, each with its parameter names.
    /// </summary>
    public static IReadOnlyList<string> MethodSignatures(string source)
    {
        using var pe = new PEReader(new MemoryStream(CompileToBytes(source)));
        var reader = pe.GetMetadataReader();
        return [.. reader.MethodDefinitions.Select(reader.GetMethodDefinition).Select(method => Signature(reader, method))];
    }

    private static string MemberReferenceName(MetadataReader reader, MemberReference member)
    {
        var parent = member.Parent.Kind switch
        {
            HandleKind.TypeReference => MemberName(reader, member.Parent),
            HandleKind.TypeSpecification => ConstructedTypeName(reader, (TypeSpecificationHandle)member.Parent),
            _ => "?",
        };
        return $"{parent}::{reader.GetString(member.Name)}";
    }

    /// <summary>Renders a generic type with one type argument, such as <c>EqualityComparer&lt;Guid&gt;</c>.</summary>
    private static string ConstructedTypeName(MetadataReader reader, TypeSpecificationHandle handle)
    {
        var signature = reader.GetBlobReader(reader.GetTypeSpecification(handle).Signature);
        Assert.Equal(SignatureTypeCode.GenericTypeInstance, signature.ReadSignatureTypeCode());
        Assert.True((SignatureTypeKind)signature.ReadByte() is SignatureTypeKind.Class or SignatureTypeKind.ValueType);
        var definition = MemberName(reader, signature.ReadTypeHandle()).Split('`')[0];
        return $"{definition}<{ReadSingleArgument(reader, ref signature)}>";
    }

    /// <summary>Renders a call of a generic method with one type argument, such as <c>HashCode::Add&lt;Guid&gt;</c>.</summary>
    private static string ConstructedMethodName(MetadataReader reader, MethodSpecification method)
    {
        var signature = reader.GetBlobReader(method.Signature);
        Assert.Equal(SignatureKind.MethodSpecification, signature.ReadSignatureHeader().Kind);
        return $"{MemberName(reader, method.Method)}<{ReadSingleArgument(reader, ref signature)}>";
    }

    /// <summary>Reads a list of type arguments that has one.</summary>
    private static string ReadSingleArgument(MetadataReader reader, ref BlobReader signature)
    {
        Assert.Equal(1, signature.ReadCompressedInteger());
        var code = signature.ReadSignatureTypeCode();
        return code == SignatureTypeCode.TypeHandle ? MemberName(reader, signature.ReadTypeHandle()) : code.ToString();
    }
}
