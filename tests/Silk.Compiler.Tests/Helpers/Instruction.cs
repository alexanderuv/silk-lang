using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Emit;

namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// An IL instruction that names a type, method or field, for tests that count what the code of Silk's compiler does.
/// Unlike a search in the text, it knows the type of everything and does not depend on names or formatting.
/// </summary>
/// <param name="Method">The method, constructor or lambda that has the instruction.</param>
/// <param name="Code">What the instruction does.</param>
/// <param name="Operand">The type, method or field that it does it with.</param>
internal readonly record struct Instruction(MethodBase Method, OpCode Code, MemberInfo Operand)
{
    /// <summary>
    /// Finds every member that a type declares itself, and none that it inherits.
    /// </summary>
    public const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly FrozenDictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToFrozenDictionary(static code => code.Value);

    /// <summary>
    /// Every such instruction of <paramref name="type"/>. The code of its nested types is not included, and the C# compiler
    /// also puts lambdas and iterators into these.
    /// </summary>
    public static IEnumerable<Instruction> In(Type type)
        => type.GetMethods(Declared).Concat<MethodBase>(type.GetConstructors(Declared)).SelectMany(In);

    private static IEnumerable<Instruction> In(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        var typeArguments = method.DeclaringType!.GetGenericArguments();
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : [];
        for (var position = 0; position < il.Length;)
        {
            var isLong = il[position] == OpCodes.Prefix1.Value;
            var code = OpCodesByValue[isLong ? BinaryPrimitives.ReadInt16BigEndian(il.AsSpan(position)) : il[position]];
            position += code.Size;
            if (code.OperandType is OperandType.InlineType or OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineTok)
            {
                var token = BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(position));
                yield return new Instruction(method, code, method.Module.ResolveMember(token, typeArguments, methodArguments)!);
            }

            position += OperandSize(code.OperandType, il, position);
        }
    }

    private static int OperandSize(OperandType type, byte[] il, int position) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => 4 + 4 * BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(position)),
        _ => 4,
    };
}
