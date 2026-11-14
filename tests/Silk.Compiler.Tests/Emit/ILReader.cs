using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Compiles Silk source and decodes the IL of an emitted method into a readable
/// instruction list, so emitter tests can assert on the exact code produced.
/// </summary>
/// <remarks>
/// Each instruction is its mnemonic followed by a rendered operand: integer and
/// floating-point constants, the string of <c>ldstr</c>, <c>Type::Name</c> for
/// calls, the local or argument index, and <c>label</c> for branch targets
/// (branch offsets are not stable enough to assert on).
/// </remarks>
internal static class ILReader
{
    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(op => op.Value);

    /// <summary>
    /// Compiles <paramref name="source"/> (which must have no errors) as module
    /// <paramref name="moduleName"/> and returns the bytes of the emitted assembly.
    /// </summary>
    public static byte[] CompileToBytes(string source, string moduleName = "il")
    {
        var outputPath = Path.Combine(Path.GetTempPath(), $"il_{Guid.NewGuid():N}.dll");
        try
        {
            var diagnostics = new Compilation(SourceText.From(source), moduleName).Compile(outputPath);
            Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
            return File.ReadAllBytes(outputPath);
        }
        finally
        {
            File.Delete(outputPath);
            File.Delete(Path.ChangeExtension(outputPath, ".runtimeconfig.json"));
        }
    }

    /// <summary>
    /// Compiles <paramref name="source"/> (which must have no errors) and returns the
    /// instructions of the method named <paramref name="methodName"/>.
    /// </summary>
    public static IReadOnlyList<string> Instructions(string source, string methodName = "Main")
        => ReadMethodBody(source, methodName, (reader, body) => Decode(reader, body.GetILBytes()!));

    /// <summary>
    /// Compiles <paramref name="source"/> (which must have no errors) and returns the
    /// <c>maxstack</c> of the method named <paramref name="methodName"/>.
    /// </summary>
    public static int MaxStack(string source, string methodName = "Main")
        => ReadMethodBody(source, methodName, (_, body) => body.MaxStack);

    private static T ReadMethodBody<T>(string source, string methodName, Func<MetadataReader, MethodBodyBlock, T> read)
    {
        using var pe = new PEReader(new MemoryStream(CompileToBytes(source)));
        var reader = pe.GetMetadataReader();

        var method = reader.MethodDefinitions
            .Select(reader.GetMethodDefinition)
            .Single(m => reader.GetString(m.Name) == methodName);
        return read(reader, pe.GetMethodBody(method.RelativeVirtualAddress));
    }

    /// <summary>
    /// Returns the instructions of <c>Main</c> for a program whose Main body is
    /// <paramref name="body"/>, without the trailing <c>ret</c>.
    /// </summary>
    public static IReadOnlyList<string> MainBody(string body)
    {
        var instructions = Instructions($$"""
            func Main() {
            {{body}}
            }
            """);
        Assert.Equal("ret", instructions[^1]);
        return instructions.Take(instructions.Count - 1).ToList();
    }

    private static List<string> Decode(MetadataReader reader, byte[] il)
    {
        var result = new List<string>();
        var position = 0;

        while (position < il.Length)
        {
            short value = il[position++];
            if (value == 0xFE)
                value = (short)(0xFE00 | il[position++]);

            var opCode = OpCodesByValue[value];
            var operand = opCode.OperandType switch
            {
                OperandType.InlineNone => null,
                OperandType.ShortInlineI => ((sbyte)il[position]).ToString(),
                OperandType.ShortInlineVar => il[position].ToString(),
                OperandType.InlineVar => BitConverter.ToUInt16(il, position).ToString(),
                OperandType.InlineI => BitConverter.ToInt32(il, position).ToString(),
                OperandType.InlineI8 => BitConverter.ToInt64(il, position).ToString(),
                OperandType.ShortInlineR => BitConverter.ToSingle(il, position).ToString(System.Globalization.CultureInfo.InvariantCulture),
                OperandType.InlineR => BitConverter.ToDouble(il, position).ToString(System.Globalization.CultureInfo.InvariantCulture),
                OperandType.ShortInlineBrTarget or OperandType.InlineBrTarget => "label",
                OperandType.InlineString => $"\"{reader.GetUserString(MetadataTokens.UserStringHandle(BitConverter.ToInt32(il, position) & 0xFFFFFF))}\"",
                OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType or OperandType.InlineField
                    => MemberName(reader, MetadataTokens.EntityHandle(BitConverter.ToInt32(il, position))),
                _ => throw new NotSupportedException($"Operand type {opCode.OperandType} of {opCode.Name}"),
            };

            position += OperandSize(opCode.OperandType);
            result.Add(operand is null ? opCode.Name! : $"{opCode.Name} {operand}");
        }

        return result;
    }

    private static int OperandSize(OperandType type) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineI or OperandType.ShortInlineVar or OperandType.ShortInlineBrTarget => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        _ => 4,
    };

    private static string MemberName(MetadataReader reader, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.MethodDefinition:
                return reader.GetString(reader.GetMethodDefinition((MethodDefinitionHandle)handle).Name);

            case HandleKind.MemberReference:
                var member = reader.GetMemberReference((MemberReferenceHandle)handle);
                var parent = member.Parent.Kind == HandleKind.TypeReference
                    ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)member.Parent).Name)
                    : "?";
                return $"{parent}::{reader.GetString(member.Name)}";

            case HandleKind.TypeReference:
                return reader.GetString(reader.GetTypeReference((TypeReferenceHandle)handle).Name);

            default:
                return handle.Kind.ToString();
        }
    }
}
