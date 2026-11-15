using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Emit;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Symbols;

/// <summary>
/// The primitive type model is the single source of truth for built-in types:
/// the global scope and the emitter both read it.
/// </summary>
public sealed class TypeModelTests
{
    public static TheoryData<string> BuiltInTypeNames() => new(TypeSymbol.BuiltInTypes.Select(type => type.Name));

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
        Assert.Equal(typeName, type.SpecialType.ToString());
    }

    [Theory]
    [InlineData("Int8", "SByte", SignatureTypeCode.SByte)]
    [InlineData("Int16", "Int16", SignatureTypeCode.Int16)]
    [InlineData("Int", "Int32", SignatureTypeCode.Int32)]
    [InlineData("Long", "Int64", SignatureTypeCode.Int64)]
    [InlineData("UInt8", "Byte", SignatureTypeCode.Byte)]
    [InlineData("UInt16", "UInt16", SignatureTypeCode.UInt16)]
    [InlineData("UInt32", "UInt32", SignatureTypeCode.UInt32)]
    [InlineData("UInt64", "UInt64", SignatureTypeCode.UInt64)]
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

        Assert.Equal(("System", metadataName), TypeMapper.GetMetadataName(type));
        Assert.Equal((byte)code, builder.ToArray()[^1]);
    }

    [Fact]
    public void TypesOtherThanPrimitives_CannotBeNamedYet()
    {
        var list = new NamedTypeSymbol("System.Collections.Generic", "List", arity: 1);
        TypeSymbol[] types =
        [
            new NamedTypeSymbol("Acme", "Point"),
            new ConstructedTypeSymbol(list, [TypeSymbol.Int]),
            new NullableTypeSymbol(TypeSymbol.Int),
            new FunctionTypeSymbol([TypeSymbol.Int], TypeSymbol.Unit),
        ];

        foreach (var type in types)
            Assert.Throws<NotSupportedException>(() => TypeMapper.GetMetadataName(type));
    }

    [Fact]
    public void TypesWithoutAValue_HaveNoMetadataName()
    {
        Assert.Throws<ArgumentException>(() => TypeMapper.GetMetadataName(TypeSymbol.Unit));
        Assert.Throws<ArgumentException>(() => TypeMapper.GetMetadataName(TypeSymbol.Nothing));
        Assert.Throws<ArgumentException>(() => TypeMapper.GetMetadataName(TypeSymbol.Error));
    }

    [Fact]
    public void TypesOtherThanPrimitives_CannotBeEncodedYet()
    {
        var list = new NamedTypeSymbol("System.Collections.Generic", "List", arity: 1);
        TypeSymbol[] types =
        [
            new NamedTypeSymbol("Acme", "Point"),
            new ConstructedTypeSymbol(list, [TypeSymbol.Int]),
            new NullableTypeSymbol(TypeSymbol.Int),
            new FunctionTypeSymbol([TypeSymbol.Int], TypeSymbol.Unit),
        ];

        foreach (var type in types)
        {
            var encoder = new BlobEncoder(new BlobBuilder()).FieldSignature();
            Assert.Throws<NotSupportedException>(() => TypeMapper.Encode(encoder, type));
        }
    }

    [Fact]
    public void ErrorType_CannotBeEncoded()
    {
        var builder = new BlobBuilder();
        var encoder = new BlobEncoder(builder).FieldSignature();

        Assert.Throws<ArgumentException>(() => TypeMapper.Encode(encoder, TypeSymbol.Error));
    }

    [Fact]
    public void Unit_HasNoValue_AndCannotBeEncodedAsAValueType()
    {
        var builder = new BlobBuilder();
        var encoder = new BlobEncoder(builder).FieldSignature();

        Assert.False(TypeSymbol.Unit.HasValue);
        Assert.Throws<ArgumentException>(() => TypeMapper.Encode(encoder, TypeSymbol.Unit));
    }
}
