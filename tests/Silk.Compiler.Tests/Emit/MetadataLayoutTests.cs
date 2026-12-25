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
/// definition handle before any row is written, and writes the rows at those handles, with the
/// properties and interfaces of each type.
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
            [_count, _name], [_add, _reset], properties: []);
        _second = new EmittedType("Shapes", "Second", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            [_ratio], [_scale], properties: []);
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
        var shape = new EmittedType("Shapes", "Shape", TypeAttributes.Public | TypeAttributes.Abstract, [], [area], properties: []);
        var layout = MetadataLayout.Create([shape]);
        using var pe = Write(layout);
        var reader = pe.GetMetadataReader();

        Assert.Equal(new CallTarget(layout.GetHandle(area), 2, ReturnsValue: true), layout.GetCallTarget(area));
        var signature = reader.GetMethodDefinition(layout.GetHandle(area)).DecodeSignature(new TypeNames(), genericContext: null);
        Assert.True(signature.Header.IsInstance);
        Assert.Equal<string>(["Double"], signature.ParameterTypes);
    }

    [Fact]
    public void Write_AddsThePropertiesOfEachType_WithTheirAccessors()
    {
        const MethodAttributes Accessor = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName;
        var getX = new EmittedMethod("get_X", Accessor, [], TypeSymbol.Int);
        var getY = new EmittedMethod("get_Y", Accessor, [], TypeSymbol.String);
        var setY = new EmittedMethod("set_Y", Accessor, [new EmittedParameter("value", TypeSymbol.String)], TypeSymbol.Unit);
        var getZ = new EmittedMethod("get_Z", Accessor | MethodAttributes.Static, [], TypeSymbol.Double);
        var two = new EmittedType("Shapes", "Two", TypeAttributes.Public, [], [getX, getY, setY],
            [new EmittedProperty("X", TypeSymbol.Int, getX, Setter: null), new EmittedProperty("Y", TypeSymbol.String, getY, setY)]);
        var one = new EmittedType("Shapes", "One", TypeAttributes.Public, [], [getZ], [new EmittedProperty("Z", TypeSymbol.Double, getZ, Setter: null)]);

        // A type without properties stands between those that have some.
        var layout = MetadataLayout.Create([two, _first, one]);
        using var pe = Write(layout);
        var reader = pe.GetMetadataReader();

        Assert.Equal(["X", "Y"], PropertiesOf(two).Select(property => reader.GetString(property.Name)));
        Assert.Empty(PropertiesOf(_first));
        Assert.Equal(["Z"], PropertiesOf(one).Select(property => reader.GetString(property.Name)));

        var (x, y, z) = (PropertiesOf(two)[0], PropertiesOf(two)[1], PropertiesOf(one)[0]);
        Assert.Equal(layout.GetHandle(getX), x.GetAccessors().Getter);
        Assert.True(x.GetAccessors().Setter.IsNil);
        Assert.Equal(layout.GetHandle(getY), y.GetAccessors().Getter);
        Assert.Equal(layout.GetHandle(setY), y.GetAccessors().Setter);
        Assert.Equal(layout.GetHandle(getZ), z.GetAccessors().Getter);

        var signature = y.DecodeSignature(new TypeNames(), genericContext: null);
        Assert.Equal("String", signature.ReturnType);
        Assert.True(signature.Header.IsInstance);
        Assert.False(z.DecodeSignature(new TypeNames(), genericContext: null).Header.IsInstance);

        PropertyDefinition[] PropertiesOf(EmittedType type)
            => [.. reader.GetTypeDefinition(layout.GetHandle(type)).GetProperties().Select(reader.GetPropertyDefinition)];
    }

    /// <summary>
    /// The rows of a type keep the order that they are given in, and those that the source does not list are marked.
    /// </summary>
    [Fact]
    public void Write_AddsTheInterfacesOfEachType_InTheGivenOrder()
    {
        var layout = MetadataLayout.Create([_first, _second]);

        using var pe = Write(layout, (references, type) =>
        {
            // The rows of the references are in the opposite order.
            var provider = references.GetType(TestReferences.Core.FormatProvider);
            return type == _first ? [(references.GetType(TestReferences.Core.Formattable), true), (provider, false)] : [(layout.GetHandle(_first), true)];
        });
        var reader = pe.GetMetadataReader();

        Assert.Equal([("IFormattable", 0), ("IFormatProvider", 1)], InterfacesOf(_first)
            .Select(row => (reader.GetString(reader.GetTypeReference((TypeReferenceHandle)row.Interface).Name), row.GetCustomAttributes().Count)));
        Assert.Equal(layout.GetHandle(_first), Assert.Single(InterfacesOf(_second)).Interface);

        IEnumerable<InterfaceImplementation> InterfacesOf(EmittedType type)
            => reader.GetTypeDefinition(layout.GetHandle(type)).GetInterfaceImplementations().Select(reader.GetInterfaceImplementation);
    }

    [Fact]
    public void GetCreationTarget_PopsOnlyTheArguments_AndPushesTheNewValue()
    {
        var constructor = new EmittedMethod(".ctor", MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
            [new EmittedParameter("x", TypeSymbol.Int)], TypeSymbol.Unit);
        var layout = MetadataLayout.Create([new EmittedType("Shapes", "Shape", TypeAttributes.Public, [], [constructor], properties: [])]);

        Assert.Equal(new CallTarget(layout.GetHandle(constructor), 1, ReturnsValue: true), layout.GetCreationTarget(constructor));
        Assert.Equal(new CallTarget(layout.GetHandle(constructor), 2, ReturnsValue: false), layout.GetCallTarget(constructor));
    }

    [Fact]
    public void Create_RejectsAMemberDefinedTwice()
    {
        var twice = new EmittedType("", "Twice", TypeAttributes.Public, [], [_reset, _reset], properties: []);

        Assert.Throws<ArgumentException>(() => MetadataLayout.Create([twice]));
    }

    [Fact]
    public void Write_RejectsABuilderThatAlreadyHasDefinitions()
    {
        var metadata = new MetadataBuilder();
        MetadataLayout.Create([_first]).Write(metadata, new MetadataReferences(metadata, TestReferences.Core), interfaces: static _ => [], static _ => -1);

        Assert.Throws<InvalidOperationException>(() => MetadataLayout.Create([_second]).Write(metadata, new MetadataReferences(metadata, TestReferences.Core), interfaces: static _ => [], static _ => -1));
    }

    /// <summary>
    /// Writes <paramref name="layout"/>, with methods without bodies and the
    /// <paramref name="interfaces"/> of each type, if given, into an image.
    /// </summary>
    private static PEReader Write(MetadataLayout layout, Func<MetadataReferences, EmittedType, IEnumerable<(EntityHandle Type, bool IsListed)>>? interfaces = null)
    {
        var metadata = new MetadataBuilder();
        metadata.AddModule(0, metadata.GetOrAddString("test.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        var references = new MetadataReferences(metadata, TestReferences.Core);
        layout.Write(metadata, references, type => interfaces?.Invoke(references, type) ?? [], static _ => -1);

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
