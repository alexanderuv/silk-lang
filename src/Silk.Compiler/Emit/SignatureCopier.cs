using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Silk.Compiler.Emit;

/// <summary>
/// Copies the signature of a member of another assembly. Only the handles in it change, because the runtime compares
/// all of it to find the member.
/// </summary>
/// <remarks>Only the types that a program can use are expected, because it uses no member with another one.</remarks>
internal static class SignatureCopier
{
    /// <param name="translate">Gets the handle that the emitted module has for a type of the other assembly.</param>
    public static BlobBuilder CopyMethod(ref BlobReader source, Func<EntityHandle, EntityHandle> translate)
    {
        var target = new BlobBuilder();
        target.WriteByte(source.ReadSignatureHeader().RawValue);
        var parameterCount = source.ReadCompressedInteger();
        target.WriteCompressedInteger(parameterCount);

        // The return type comes first.
        for (var i = 0; i <= parameterCount; i++)
            CopyType(ref source, target, translate);

        return target;
    }

    public static BlobBuilder CopyField(ref BlobReader source, Func<EntityHandle, EntityHandle> translate)
    {
        var target = new BlobBuilder();
        target.WriteByte(source.ReadSignatureHeader().RawValue);
        CopyType(ref source, target, translate);
        return target;
    }

    private static void CopyType(ref BlobReader source, BlobBuilder target, Func<EntityHandle, EntityHandle> translate)
    {
        while (true)
        {
            var code = source.ReadByte();
            target.WriteByte(code);
            switch ((SignatureTypeCode)code)
            {
                case <= SignatureTypeCode.String or SignatureTypeCode.IntPtr or SignatureTypeCode.UIntPtr or SignatureTypeCode.Object:
                    return;
                case (SignatureTypeCode)SignatureTypeKind.Class or (SignatureTypeCode)SignatureTypeKind.ValueType:
                    target.WriteCompressedInteger(CodedIndex.TypeDefOrRefOrSpec(translate(source.ReadTypeHandle())));
                    return;
                case SignatureTypeCode.RequiredModifier or SignatureTypeCode.OptionalModifier:
                    // The modified type follows.
                    target.WriteCompressedInteger(CodedIndex.TypeDefOrRefOrSpec(translate(source.ReadTypeHandle())));
                    break;
                case SignatureTypeCode.GenericTypeInstance:
                    // The type and the number of its arguments. Those follow.
                    target.WriteByte(source.ReadByte());
                    target.WriteCompressedInteger(CodedIndex.TypeDefOrRefOrSpec(translate(source.ReadTypeHandle())));
                    target.WriteCompressedInteger(source.ReadCompressedInteger());
                    break;
                case SignatureTypeCode.SZArray or SignatureTypeCode.ByReference:
                    // The type of the elements or of the variable follows.
                    break;
                default:
                    throw new UnreachableException($"A member that a program can use has no type with the code 0x{code:X2}.");
            }
        }
    }
}
