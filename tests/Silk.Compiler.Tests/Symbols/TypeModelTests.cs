using Silk.Compiler.Emit;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Symbols;

/// <summary>
/// The primitive type model is the single source of truth for built-in types:
/// the global scope and the emitter both read it.
/// </summary>
public class TypeModelTests
{
    public static TheoryData<string> BuiltInTypeNames()
    {
        var data = new TheoryData<string>();
        foreach (var type in TypeSymbol.BuiltInTypes)
            data.Add(type.Name);
        return data;
    }

    private static TypeSymbol BuiltInType(string name) => TypeSymbol.BuiltInTypes.Single(t => t.Name == name);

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
    public void EveryBuiltInType_MapsToAClrType(string typeName)
    {
        Assert.NotNull(BuiltInType(typeName).ClrType);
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
