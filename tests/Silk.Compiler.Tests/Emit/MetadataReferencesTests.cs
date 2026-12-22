using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Emit;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The signatures that references to .NET methods are written with, and what calling them does to the stack.
/// </summary>
public sealed class MetadataReferencesTests
{
    [Theory]
    [InlineData("System", "Convert", "FromBase64String", "00-01-1D-05-0E", 1, true)] // byte[] (string)
    [InlineData("System", "Object", "ReferenceEquals", "00-02-02-1C-1C", 2, true)] // bool (object, object)
    [InlineData("System", "Guid", "NewGuid", "00-00-11-05", 0, true)] // valuetype Guid (), whose TypeRef is row 1
    [InlineData("System.Globalization", "CultureInfo", "get_InvariantCulture", "00-00-12-05", 0, true)] // class CultureInfo ()
    [InlineData("System.Text", "StringBuilder", "Clear", "20-00-12-05", 1, true)] // instance class StringBuilder ()
    [InlineData("System", "Console", "Clear", "00-00-01", 0, false)] // void ()
    public void MethodReference_HasTheSignatureAndStackEffectOfTheMethod(
        string @namespace, string typeName, string methodName, string signature, int popped, bool returnsValue)
    {
        var core = TestReferences.LoadCore(CompilationOptions.Default);
        var type = core.References.FindType(@namespace, typeName);
        Assert.NotNull(type);
        var metadata = new MetadataBuilder();

        var target = new MetadataReferences(metadata, core).GetMethodReference(Assert.Single(type.Methods, method => method.Name == methodName));

        Assert.Equal(signature, SignatureOf(metadata, target.Method));
        Assert.Equal(popped, target.ParameterCount);
        Assert.Equal(returnsValue, target.ReturnsValue);
    }

    [Fact]
    public void MethodReference_KeepsTheModifiersOfTheSignature()
    {
        // void M(int modopt(IsVolatile)[]), the modifier being the TypeRef in row 1 of the library
        using var directory = new TemporaryDirectory();
        var path = directory.Combine("Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("Lib", "Thing")],
            TypeReferences = [("System.Runtime", "System.Runtime.CompilerServices", "IsVolatile")],
            Methods = [("M", [0x00, 0x01, 0x01, 0x1d, 0x20, 0x05, 0x08])],
        }.Build());
        var core = TestReferences.LoadCore(CompilationOptions.Default with { ReferencePaths = [path] });
        var type = core.References.FindType("Lib", "Thing");
        Assert.NotNull(type);
        var metadata = new MetadataBuilder();
        var references = new MetadataReferences(metadata, core);

        // Object takes row 1, so the modifier takes row 2.
        references.GetObject();
        var target = references.GetMethodReference(Assert.Single(type.Methods));

        Assert.Equal("00-01-01-1D-20-09-08", SignatureOf(metadata, target.Method));
    }

    [Fact]
    public void MethodReference_IsOneForAMethodWithTheParametersOfAnOverride()
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);
        var performer = core.References.FindType("System", "Performer");
        var generic = core.References.FindType("System", "GenericPerformer`1");
        Assert.NotNull(performer);
        Assert.NotNull(generic);
        var method = Assert.Single(performer.Methods, method => method.Name == "Count");
        var named = method.WithParametersOf(Assert.Single(generic.Methods, method => method.Name == "Count"));
        var metadata = new MetadataBuilder();
        var references = new MetadataReferences(metadata, core);

        var target = references.GetMethodReference(method);

        Assert.Equal(target, references.GetMethodReference((MetadataMethod)named));
        Assert.Equal(1, metadata.GetRowCount(TableIndex.MemberRef));
    }

    [Fact]
    public void MethodReference_KeepsTheReferenceOfAParameter_WithItsModifier()
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);
        var type = core.References.FindType("System", "ByReadOnlyReference");
        Assert.NotNull(type);
        var metadata = new MetadataBuilder();
        var references = new MetadataReferences(metadata, core);

        // The type that declares the method takes row 1, so the modifier takes row 2.
        references.GetType(type);
        var target = references.GetMethodReference(Assert.Single(type.Methods, method => method.Name == "Pair"));

        // instance string Pair(int& modreq(InAttribute), int)
        Assert.Equal("20-02-0E-1F-09-10-08-08", SignatureOf(metadata, target.Method));
        Assert.Equal(3, target.ParameterCount);
    }

    [Fact]
    public void NestedType_IsReferredToInTheScopeOfTheTypeAroundIt()
    {
        var core = TestReferences.LoadCore(CompilationOptions.Default);
        var type = core.References.FindType("System", "Environment");
        Assert.NotNull(type);
        var metadata = new MetadataBuilder();

        // string GetFolderPath(Environment.SpecialFolder): Environment is row 1, and the nested type row 2.
        var method = type.Methods.First(method => method.Name == "GetFolderPath" && method.Parameters.Count == 1);
        var target = new MetadataReferences(metadata, core).GetMethodReference(method);

        Assert.Equal("00-01-0E-11-09", SignatureOf(metadata, target.Method, reader =>
        {
            var nested = reader.GetTypeReference(MetadataTokens.TypeReferenceHandle(2));
            Assert.Equal(MetadataTokens.TypeReferenceHandle(1), nested.ResolutionScope);
            Assert.True(nested.Namespace.IsNil);
            Assert.Equal("SpecialFolder", reader.GetString(nested.Name));
        }));
    }

    [Theory]
    [InlineData("Total", "06-0A")] // long
    [InlineData("Next", "06-12-05")] // class Fields, whose TypeRef is row 1
    [InlineData("Spot", "06-11-09")] // valuetype Spot
    [InlineData("Flag", "06-1F-09-08")] // int modreq(IsVolatile)
    public void FieldReference_HasTheSignatureOfTheField_WithItsModifiers(string name, string signature)
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);
        var field = Assert.IsType<MetadataField>(core.References.FindType("System", "Fields")?.FindValueMember(name));
        var metadata = new MetadataBuilder();
        var references = new MetadataReferences(metadata, core);

        // The type that declares the field takes row 1.
        references.GetType(field.DeclaringType);
        var handle = references.GetFieldReference(field);

        Assert.Equal(handle, references.GetFieldReference(field));
        Assert.Equal(signature, SignatureOf(metadata, handle));
    }

    [Fact]
    public void ArrayType_IsATypeSpecification_AddedOnceWhateverItSaysAboutNull()
    {
        var core = TestReferences.LoadCore(CompilationOptions.Default);
        var dayOfWeek = core.References.FindType("System", "DayOfWeek");
        Assert.NotNull(dayOfWeek);
        var metadata = new MetadataBuilder();
        var references = new MetadataReferences(metadata, core);

        var strings = references.GetType(new ArrayTypeSymbol(TypeSymbol.String));
        var days = references.GetType(new ArrayTypeSymbol(new ArrayTypeSymbol(dayOfWeek)));

        Assert.Equal(strings, references.GetType(new ArrayTypeSymbol(TypeSymbol.String, ElementNullability.Nullable)));
        Assert.Equal(2, metadata.GetRowCount(TableIndex.TypeSpec));
        Read(metadata, reader =>
        {
            Assert.Equal("1D-0E", SignatureOf(strings)); // string[]
            Assert.Equal("1D-1D-11-05", SignatureOf(days)); // valuetype DayOfWeek[][], whose TypeRef is row 1

            string SignatureOf(EntityHandle type)
                => BitConverter.ToString(reader.GetBlobBytes(reader.GetTypeSpecification((TypeSpecificationHandle)type).Signature));
        });
    }

    [Fact]
    public void EqualityComparer_HasTheSignaturesOfItsDefinition_AndIsAddedOnce()
    {
        var core = TestReferences.LoadCore(CompilationOptions.Default);
        var metadata = new MetadataBuilder();
        var references = new MetadataReferences(metadata, core);

        // The definition is the TypeRef in row 1.
        var comparer = references.GetEqualityComparer(TypeSymbol.Any);

        Assert.Equal(comparer, references.GetEqualityComparer(TypeSymbol.Any));
        Assert.Equal((0, true), (comparer.GetDefault.ParameterCount, comparer.GetDefault.ReturnsValue));
        Assert.Equal((3, true), (comparer.Compare.ParameterCount, comparer.Compare.ReturnsValue));
        Assert.Equal("20-02-02-13-00-13-00", SignatureOf(metadata, comparer.Compare.Method, reader => // instance bool (!0, !0)
        {
            Assert.Equal(1, reader.GetTableRowCount(TableIndex.TypeSpec));
            Assert.Equal(2, reader.GetTableRowCount(TableIndex.MemberRef));
            var getDefault = reader.GetMemberReference((MemberReferenceHandle)comparer.GetDefault.Method);
            Assert.Equal("00-00-15-12-05-01-13-00", BitConverter.ToString(reader.GetBlobBytes(getDefault.Signature))); // class EqualityComparer<!0> ()
            var constructed = reader.GetTypeSpecification((TypeSpecificationHandle)getDefault.Parent);
            Assert.Equal("15-12-05-01-1C", BitConverter.ToString(reader.GetBlobBytes(constructed.Signature))); // class EqualityComparer<object>
        }));
    }

    [Fact]
    public void HashCodeAdd_IsOneGenericMethod_WithATypeArgumentForEachType()
    {
        var metadata = new MetadataBuilder();
        var references = new MetadataReferences(metadata, TestReferences.LoadCore(CompilationOptions.Default));

        var add = references.GetHashCodeAdd(TypeSymbol.String);

        Assert.Equal(add, references.GetHashCodeAdd(TypeSymbol.String));
        Assert.NotEqual(add, references.GetHashCodeAdd(TypeSymbol.Int));
        Assert.Equal((2, false), (add.ParameterCount, add.ReturnsValue));
        Read(metadata, reader =>
        {
            Assert.Equal((1, 2), (reader.GetTableRowCount(TableIndex.MemberRef), reader.GetTableRowCount(TableIndex.MethodSpec)));
            var specification = reader.GetMethodSpecification((MethodSpecificationHandle)add.Method);
            Assert.Equal("0A-01-0E", BitConverter.ToString(reader.GetBlobBytes(specification.Signature))); // <string>
            var method = reader.GetMemberReference((MemberReferenceHandle)specification.Method);
            Assert.Equal("30-01-01-01-1E-00", BitConverter.ToString(reader.GetBlobBytes(method.Signature))); // instance void <T>(!!0)
        });
    }

    /// <summary>
    /// Returns the bytes of the signature of the MemberRef <paramref name="method"/> in
    /// <paramref name="metadata"/>, whose metadata <paramref name="inspect"/> receives.
    /// </summary>
    private static string SignatureOf(MetadataBuilder metadata, EntityHandle method, Action<MetadataReader>? inspect = null)
    {
        var signature = "";
        Read(metadata, reader =>
        {
            inspect?.Invoke(reader);
            signature = BitConverter.ToString(reader.GetBlobBytes(reader.GetMemberReference((MemberReferenceHandle)method).Signature));
        });
        return signature;
    }

    /// <summary>
    /// Writes <paramref name="metadata"/> as that of a module and gives it to <paramref name="inspect"/>.
    /// </summary>
    private static void Read(MetadataBuilder metadata, Action<MetadataReader> inspect)
    {
        metadata.AddModule(0, metadata.GetOrAddString("test"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        var image = new BlobBuilder();
        new MetadataRootBuilder(metadata).Serialize(image, methodBodyStreamRva: 0, mappedFieldDataStreamRva: 0);
        using var provider = MetadataReaderProvider.FromMetadataImage(image.ToImmutableArray());
        inspect(provider.GetMetadataReader());
    }
}
