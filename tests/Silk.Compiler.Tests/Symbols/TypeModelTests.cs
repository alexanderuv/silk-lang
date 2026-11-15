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
            Assert.True(scope.TryLookup(name, out var symbol), $"'{name}' is not registered");
            Assert.Same(type, symbol);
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
    [InlineData("Int8", "SByte")]
    [InlineData("Int16", "Int16")]
    [InlineData("Int", "Int32")]
    [InlineData("Long", "Int64")]
    [InlineData("UInt8", "Byte")]
    [InlineData("UInt16", "UInt16")]
    [InlineData("UInt32", "UInt32")]
    [InlineData("UInt64", "UInt64")]
    [InlineData("Float", "Single")]
    [InlineData("Double", "Double")]
    [InlineData("Char", "Char")]
    [InlineData("String", "String")]
    [InlineData("Bool", "Boolean")]
    public void EveryBuiltInTypeWithAValue_IsRepresentedByASystemType(string typeName, string metadataName)
    {
        var type = BuiltInType(typeName);
        var encoder = new System.Reflection.Metadata.Ecma335.BlobEncoder(new System.Reflection.Metadata.BlobBuilder()).FieldSignature();

        Assert.Equal(("System", metadataName), TypeMapper.GetMetadataName(type));
        TypeMapper.Encode(encoder, type);
    }

    [Fact]
    public void NamedType_IsRepresentedByItsMetadataName()
    {
        Assert.Equal(("System.Collections.Generic", "List`1"),
            TypeMapper.GetMetadataName(new NamedTypeSymbol("System.Collections.Generic", "List", arity: 1)));
        Assert.Equal(("Acme", "Point"), TypeMapper.GetMetadataName(new NamedTypeSymbol("Acme", "Point")));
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
            var encoder = new System.Reflection.Metadata.Ecma335.BlobEncoder(new System.Reflection.Metadata.BlobBuilder()).FieldSignature();
            Assert.Throws<NotSupportedException>(() => TypeMapper.Encode(encoder, type));
        }
    }

    [Fact]
    public void ErrorType_CannotBeEncoded()
    {
        var builder = new System.Reflection.Metadata.BlobBuilder();
        var encoder = new System.Reflection.Metadata.Ecma335.BlobEncoder(builder).FieldSignature();

        Assert.Throws<ArgumentException>(() => TypeMapper.Encode(encoder, TypeSymbol.Error));
    }

    [Fact]
    public void Unit_HasNoValue_AndCannotBeEncodedAsAValueType()
    {
        var builder = new System.Reflection.Metadata.BlobBuilder();
        var encoder = new System.Reflection.Metadata.Ecma335.BlobEncoder(builder).FieldSignature();

        Assert.False(TypeSymbol.Unit.HasValue);
        Assert.Throws<ArgumentException>(() => TypeMapper.Encode(encoder, TypeSymbol.Unit));
    }
}
