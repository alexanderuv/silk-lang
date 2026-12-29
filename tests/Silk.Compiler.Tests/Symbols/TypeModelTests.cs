using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Emit;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Symbols;

/// <summary>
/// How the type model maps onto the global scope and onto metadata: primitives are
/// registered and encoded from the model, types without a value have no metadata
/// form, and other kinds of type are not yet encodable.
/// </summary>
public sealed class TypeModelTests
{
    public static TheoryData<string> BuiltInTypeNames() => new(TypeSymbol.BuiltInTypes.Select(type => type.Name));

    // One type of each kind other than primitive.
    private static readonly TypeSymbol[] NonPrimitiveTypes =
    [
        new PlainType("Acme", "Point"),
        new ConstructedTypeSymbol(new PlainType("System.Collections.Generic", "List", arity: 1), [TypeSymbol.Int]),
        new NullableTypeSymbol(TypeSymbol.Int),
        new FunctionTypeSymbol([TypeSymbol.Int], TypeSymbol.Unit),
        new ArrayTypeSymbol(TypeSymbol.Int),
        SignatureType.Unrepresentable,
    ];

    private static readonly TypeSymbol[] TypesWithoutAValue = [TypeSymbol.Unit, TypeSymbol.Nothing, TypeSymbol.Error];

    private static PrimitiveTypeSymbol BuiltInType(string name) => TypeSymbol.BuiltInTypes.Single(t => t.Name == name);

    [Theory]
    [MemberData(nameof(BuiltInTypeNames))]
    public void GlobalScope_RegistersEveryBuiltInTypeUnderItsNameAndAliases(string typeName)
    {
        var type = BuiltInType(typeName);
        var scope = new GlobalScope();

        foreach (var name in type.Aliases.Prepend(type.Name))
        {
            Assert.Same(type, scope.LookupType(name));
        }
    }

    [Theory]
    [MemberData(nameof(BuiltInTypeNames))]
    public void EveryBuiltInType_IsTheOnePrimitiveOfItsSpecialType(string typeName)
    {
        var type = BuiltInType(typeName);

        Assert.Same(type, TypeSymbol.FromSpecialType(type.SpecialType));
    }

    [Theory]
    [InlineData("Any", "Object", SignatureTypeCode.Object)]
    [InlineData("Int8", "SByte", SignatureTypeCode.SByte)]
    [InlineData("Int16", "Int16", SignatureTypeCode.Int16)]
    [InlineData("Int", "Int32", SignatureTypeCode.Int32)]
    [InlineData("Long", "Int64", SignatureTypeCode.Int64)]
    [InlineData("UInt8", "Byte", SignatureTypeCode.Byte)]
    [InlineData("UInt16", "UInt16", SignatureTypeCode.UInt16)]
    [InlineData("UInt32", "UInt32", SignatureTypeCode.UInt32)]
    [InlineData("UInt64", "UInt64", SignatureTypeCode.UInt64)]
    [InlineData("NInt", "IntPtr", SignatureTypeCode.IntPtr)]
    [InlineData("NUInt", "UIntPtr", SignatureTypeCode.UIntPtr)]
    [InlineData("Float", "Single", SignatureTypeCode.Single)]
    [InlineData("Double", "Double", SignatureTypeCode.Double)]
    [InlineData("Char", "Char", SignatureTypeCode.Char)]
    [InlineData("String", "String", SignatureTypeCode.String)]
    [InlineData("Bool", "Boolean", SignatureTypeCode.Boolean)]
    public void EveryBuiltInTypeWithAValue_IsRepresentedByASystemType(string typeName, string metadataName, SignatureTypeCode code)
    {
        var type = BuiltInType(typeName);
        var builder = new BlobBuilder();

        TypeMapper.Encode(new BlobEncoder(builder).FieldSignature(), type);

        Assert.Equal(("System", metadataName), CoreTypes.GetMetadataName(type));
        Assert.Equal((byte)code, builder.ToArray()[^1]);
    }

    [Fact]
    public void TypesWithoutAValue_HaveNoMetadataName()
    {
        foreach (var type in TypesWithoutAValue.OfType<PrimitiveTypeSymbol>())
            Assert.Throws<ArgumentException>(() => CoreTypes.GetMetadataName(type));
    }

    [Fact]
    public void TypesOtherThanPrimitives_CannotBeEncodedYet()
    {
        foreach (var type in NonPrimitiveTypes)
        {
            var encoder = new BlobEncoder(new BlobBuilder()).FieldSignature();
            Assert.Throws<NotSupportedException>(() => TypeMapper.Encode(encoder, type));
        }
    }

    [Fact]
    public void TypesWithoutAValue_CannotBeEncoded()
    {
        foreach (var type in TypesWithoutAValue)
        {
            var encoder = new BlobEncoder(new BlobBuilder()).FieldSignature();
            Assert.False(type.HasValue);
            Assert.Throws<ArgumentException>(() => TypeMapper.Encode(encoder, type));
        }
    }
}
