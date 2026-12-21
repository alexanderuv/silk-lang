using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Emit;
using Silk.Compiler.Symbols;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// <see cref="MetadataLayout"/> gives every type, field, method and parameter its
/// definition handle before any row is written, and writes the rows at those handles.
/// </summary>
public sealed class MetadataLayoutTests
{
    private const MethodAttributes Static = MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig;

    private readonly EmittedField _count = new("count", TypeSymbol.Int, FieldAttributes.Public | FieldAttributes.Static);
    private readonly EmittedField _name = new("name", TypeSymbol.String, FieldAttributes.Private | FieldAttributes.Static);
    private readonly EmittedField _ratio = new("ratio", TypeSymbol.Double, FieldAttributes.Public | FieldAttributes.Static);
    private readonly EmittedMethod _add;
    private readonly EmittedMethod _reset;
    private readonly EmittedMethod _scale;
    private readonly EmittedType _first;
    private readonly EmittedType _second;

    public MetadataLayoutTests()
    {
        _add = new EmittedMethod("Add", Static,
            [new EmittedParameter("left", TypeSymbol.Int), new EmittedParameter("right", TypeSymbol.Int, ConstantValue.Create(1))],
            TypeSymbol.Int);
        _reset = new EmittedMethod("Reset", Static, [], TypeSymbol.Unit);
        _scale = new EmittedMethod("Scale", Static, [new EmittedParameter("factor", TypeSymbol.Double)], TypeSymbol.Double);
        _first = new EmittedType("Shapes", "First", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            [_count, _name], [_add, _reset]);
        _second = new EmittedType("Shapes", "Second", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            [_ratio], [_scale]);
    }

    [Fact]
    public void Create_GivesHandlesInDefinitionOrder_AfterTheModuleType()
    {
        var layout = MetadataLayout.Create([_first, _second]);

        Assert.Equal(MetadataTokens.TypeDefinitionHandle(2), layout.GetHandle(_first));
        Assert.Equal(MetadataTokens.TypeDefinitionHandle(3), layout.GetHandle(_second));
        Assert.Equal(MetadataTokens.FieldDefinitionHandle(1), layout.GetHandle(_count));
        Assert.Equal(MetadataTokens.FieldDefinitionHandle(2), layout.GetHandle(_name));
        Assert.Equal(MetadataTokens.FieldDefinitionHandle(3), layout.GetHandle(_ratio));
        Assert.Equal(MetadataTokens.MethodDefinitionHandle(1), layout.GetHandle(_add));
        Assert.Equal(MetadataTokens.MethodDefinitionHandle(2), layout.GetHandle(_reset));
        Assert.Equal(MetadataTokens.MethodDefinitionHandle(3), layout.GetHandle(_scale));
        Assert.Equal(MetadataTokens.ParameterHandle(1), layout.GetFirstParameter(_add));
        Assert.Equal(MetadataTokens.ParameterHandle(3), layout.GetFirstParameter(_reset));
        Assert.Equal(MetadataTokens.ParameterHandle(3), layout.GetFirstParameter(_scale));
    }

    [Fact]
    public void Write_AddsEachRowAtItsHandle()
    {
        using var pe = Write(MetadataLayout.Create([_first, _second]));
        var reader = pe.GetMetadataReader();

        Assert.Equal(
            [("<Module>", Array.Empty<string>(), Array.Empty<string>()),
             ("First", ["count", "name"], ["Add", "Reset"]),
             ("Second", ["ratio"], ["Scale"])],
            reader.TypeDefinitions.Select(reader.GetTypeDefinition).Select(type => (
                reader.GetString(type.Name),
                type.GetFields().Select(field => reader.GetString(reader.GetFieldDefinition(field).Name)).ToArray(),
                type.GetMethods().Select(method => reader.GetString(reader.GetMethodDefinition(method).Name)).ToArray())));
    }

    [Fact]
    public void Write_AddsTheParamRowsOfEachMethod_WithTheirNamesOrdinalsAndDefaults()
    {
        var layout = MetadataLayout.Create([_first, _second]);
        using var pe = Write(layout);
        var reader = pe.GetMetadataReader();

        Assert.Equal(
            [("left", 1, false), ("right", 2, true)],
            ParametersOf(reader, layout.GetHandle(_add)));
        Assert.Empty(ParametersOf(reader, layout.GetHandle(_reset)));
        Assert.Equal([("factor", 1, false)], ParametersOf(reader, layout.GetHandle(_scale)));

        var right = reader.GetParameter(MetadataTokens.ParameterHandle(2));
        Assert.Equal(ParameterAttributes.Optional | ParameterAttributes.HasDefault, right.Attributes);
        Assert.Equal(1, reader.GetBlobReader(reader.GetConstant(right.GetDefaultValue()).Value).ReadInt32());
    }

    [Fact]
    public void Write_EncodesFieldAndMethodSignatures()
    {
        var layout = MetadataLayout.Create([_first, _second]);
        using var pe = Write(layout);
        var reader = pe.GetMetadataReader();

        var name = reader.GetFieldDefinition(layout.GetHandle(_name));
        Assert.Equal(FieldAttributes.Private | FieldAttributes.Static, name.Attributes);
        Assert.Equal("String", name.DecodeSignature(new TypeNames(), genericContext: null));

        var scale = reader.GetMethodDefinition(layout.GetHandle(_scale));
        var signature = scale.DecodeSignature(new TypeNames(), genericContext: null);
        Assert.Equal("Double", signature.ReturnType);
        Assert.Equal<string>(["Double"], signature.ParameterTypes);
    }

    [Fact]
    public void GetCallTarget_PopsTheParametersAndPushesAnyResult()
    {
        var layout = MetadataLayout.Create([_first, _second]);

        Assert.Equal(new CallTarget(layout.GetHandle(_add), 2, ReturnsValue: true), layout.GetCallTarget(_add));
        Assert.Equal(new CallTarget(layout.GetHandle(_reset), 0, ReturnsValue: false), layout.GetCallTarget(_reset));
    }

    [Fact]
    public void InstanceMethod_TakesItsInstance_InItsSignatureAndCalls()
    {
        var area = new EmittedMethod("Area", MethodAttributes.Public | MethodAttributes.HideBySig,
            [new EmittedParameter("scale", TypeSymbol.Double)], TypeSymbol.Double);
        var shape = new EmittedType("Shapes", "Shape", TypeAttributes.Public | TypeAttributes.Abstract, [], [area]);
        var layout = MetadataLayout.Create([shape]);
        using var pe = Write(layout);
        var reader = pe.GetMetadataReader();

        Assert.Equal(new CallTarget(layout.GetHandle(area), 2, ReturnsValue: true), layout.GetCallTarget(area));
        var signature = reader.GetMethodDefinition(layout.GetHandle(area)).DecodeSignature(new TypeNames(), genericContext: null);
        Assert.True(signature.Header.IsInstance);
        Assert.Equal<string>(["Double"], signature.ParameterTypes);
    }

    [Fact]
    public void Create_RejectsAMemberDefinedTwice()
    {
        var twice = new EmittedType("", "Twice", TypeAttributes.Public, [], [_reset, _reset]);

        Assert.Throws<ArgumentException>(() => MetadataLayout.Create([twice]));
    }

    [Fact]
    public void Write_RejectsABuilderThatAlreadyHasDefinitions()
    {
        var metadata = new MetadataBuilder();
        MetadataLayout.Create([_first]).Write(metadata, new MetadataReferences(metadata, TestReferences.Core), static _ => -1);

        Assert.Throws<InvalidOperationException>(() => MetadataLayout.Create([_second]).Write(metadata, new MetadataReferences(metadata, TestReferences.Core), static _ => -1));
    }

    /// <summary>
    /// Writes <paramref name="layout"/>, with methods without bodies, into an image.
    /// </summary>
    private static PEReader Write(MetadataLayout layout)
    {
        var metadata = new MetadataBuilder();
        metadata.AddModule(0, metadata.GetOrAddString("test.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        layout.Write(metadata, new MetadataReferences(metadata, TestReferences.Core), static _ => -1);

        var image = new BlobBuilder();
        new ManagedPEBuilder(new PEHeaderBuilder(imageCharacteristics: Characteristics.Dll), new MetadataRootBuilder(metadata), new BlobBuilder())
            .Serialize(image);

        return new PEReader(image.ToImmutableArray());
    }

    private static IEnumerable<(string Name, int Ordinal, bool HasDefault)> ParametersOf(MetadataReader reader, MethodDefinitionHandle method)
        => reader.GetMethodDefinition(method).GetParameters()
            .Select(reader.GetParameter)
            .Select(parameter => (reader.GetString(parameter.Name), parameter.SequenceNumber, !parameter.GetDefaultValue().IsNil));

    /// <summary>
    /// Names the primitive types of a decoded signature.
    /// </summary>
    private sealed class TypeNames : ISignatureTypeProvider<string, object?>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetArrayType(string elementType, ArrayShape shape) => throw new NotSupportedException();
        public string GetByReferenceType(string elementType) => throw new NotSupportedException();
        public string GetFunctionPointerType(MethodSignature<string> signature) => throw new NotSupportedException();
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => throw new NotSupportedException();
        public string GetGenericMethodParameter(object? genericContext, int index) => throw new NotSupportedException();
        public string GetGenericTypeParameter(object? genericContext, int index) => throw new NotSupportedException();
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => throw new NotSupportedException();
        public string GetPinnedType(string elementType) => throw new NotSupportedException();
        public string GetPointerType(string elementType) => throw new NotSupportedException();
        public string GetSZArrayType(string elementType) => throw new NotSupportedException();
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => throw new NotSupportedException();
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => throw new NotSupportedException();
        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => throw new NotSupportedException();
    }
}
