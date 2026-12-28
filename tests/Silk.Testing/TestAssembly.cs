using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Silk.Testing;

/// <summary>
/// An assembly to reference in a test, with public classes, methods of the last one, and types
/// it forwards to other assemblies.
/// </summary>
/// <param name="name">The name of the assembly.</param>
internal sealed class TestAssembly(string name)
{
    /// <summary>The version of the assembly.</summary>
    public Version Version { get; init; } = new(1, 0, 0, 0);

    /// <summary>The culture of the assembly, empty for a neutral one.</summary>
    public string Culture { get; init; } = "";

    /// <summary>The public key of the assembly, empty for none.</summary>
    public ImmutableArray<byte> PublicKey { get; init; } = [];

    /// <summary>Whether the file is a module without an assembly of its own.</summary>
    public bool IsModule { get; init; }

    /// <summary>The classes the assembly declares, whose TypeDef rows start at 2.</summary>
    public ImmutableArray<(string Namespace, string Name)> Types { get; init; } = [];

    /// <summary>Whether the last class is sealed.</summary>
    public bool IsSealed { get; init; }

    /// <summary>Whether the last class is an interface instead.</summary>
    public bool IsInterface { get; init; }

    /// <summary>The base type of the last class.</summary>
    public EntityHandle BaseType { get; init; }

    /// <summary>The interface that the last class implements, if any.</summary>
    public EntityHandle Interface { get; init; }

    /// <summary>The TypeDef rows of a class that is nested and of the one around it.</summary>
    public (int Nested, int Enclosing)? Nesting { get; init; }

    /// <summary>The public methods of the last class, each with its signature as in metadata. All but a <c>.ctor</c> are static.</summary>
    public ImmutableArray<(string Name, ImmutableArray<byte> Signature)> Methods { get; init; } = [];

    /// <summary>
    /// The text that every method throws as a <c>String</c> object, which C# cannot do, or <see langword="null"/> for methods without a body.
    /// </summary>
    public string? ThrownText { get; init; }

    /// <summary>The default value of the first parameter of the last method, if it has one.</summary>
    public object? DefaultValue { get; init; }

    /// <summary>
    /// The types of other assemblies the assembly refers to, whose TypeRef rows start at 1. One
    /// without an assembly is nested in itself, which no valid assembly has.
    /// </summary>
    public ImmutableArray<(string Assembly, string Namespace, string Name)> TypeReferences { get; init; } = [];

    /// <summary>
    /// A compiler feature required by the method or type named first, or else by
    /// <see cref="AssemblyOwner"/>, <see cref="ModuleOwner"/> or <see cref="ParameterOwner"/>.
    /// </summary>
    public (string Owner, string Feature, bool IsOptional)? RequiredFeature { get; init; }

    /// <summary>The assembly, as the owner of a <see cref="RequiredFeature"/>.</summary>
    public const string AssemblyOwner = "<assembly>";

    /// <summary>The module, as the owner of a <see cref="RequiredFeature"/>.</summary>
    public const string ModuleOwner = "<module>";

    /// <summary>The first parameter of the last method, as the owner of a <see cref="RequiredFeature"/>.</summary>
    public const string ParameterOwner = "<parameter>";

    /// <summary>
    /// The owner of an <c>[Experimental]</c>, named as for <see cref="RequiredFeature"/>, and its diagnostic id.
    /// </summary>
    public (string Owner, string Id)? Experimental { get; init; }

    /// <summary>
    /// The owners of a <c>[NullableContext]</c>, named as for <see cref="RequiredFeature"/>, each with its value.
    /// </summary>
    public ImmutableArray<(string Owner, byte Value)> NullableContexts { get; init; } = [];

    /// <summary>The types the assembly forwards, each to the assembly named last.</summary>
    public ImmutableArray<(string Namespace, string Name, string Assembly)> Forwarders { get; init; } = [];

    /// <summary>The types the assembly exports from another module of its own.</summary>
    public ImmutableArray<(string Namespace, string Name)> ModuleTypes { get; init; } = [];

    /// <summary>
    /// Returns the PE image of the assembly.
    /// </summary>
    public byte[] Build()
    {
        var metadata = new MetadataBuilder();
        if (!IsModule)
        {
            metadata.AddAssembly(
                metadata.GetOrAddString(name), Version, metadata.GetOrAddString(Culture), metadata.GetOrAddBlob(PublicKey), flags: default, AssemblyHashAlgorithm.None);
        }

        metadata.AddModule(0, metadata.GetOrAddString($"{name}.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);

        AddType(default, "", "<Module>");
        var owners = new Dictionary<string, EntityHandle>
        {
            [AssemblyOwner] = EntityHandle.AssemblyDefinition,
            [ModuleOwner] = EntityHandle.ModuleDefinition,
            [ParameterOwner] = MetadataTokens.ParameterHandle(1),
        };
        foreach (var (index, type) in Types.Index())
        {
            var attributes = index + 2 == Nesting?.Nested ? TypeAttributes.NestedPublic : TypeAttributes.Public;
            if (IsSealed && index == Types.Length - 1)
                attributes |= TypeAttributes.Sealed;
            if (IsInterface && index == Types.Length - 1)
                attributes |= TypeAttributes.Interface | TypeAttributes.Abstract;
            owners[type.Name] = AddType(attributes, type.Namespace, type.Name, index == Types.Length - 1 ? BaseType : default);
        }

        if (Nesting is { } nesting)
            metadata.AddNestedType(MetadataTokens.TypeDefinitionHandle(nesting.Nested), MetadataTokens.TypeDefinitionHandle(nesting.Enclosing));

        if (!Interface.IsNil)
            metadata.AddInterfaceImplementation(MetadataTokens.TypeDefinitionHandle(Types.Length + 1), Interface);

        var bodies = new MethodBodyStreamEncoder(new BlobBuilder());
        var bodyOffset = -1;
        if (ThrownText is not null)
        {
            var il = new InstructionEncoder(new BlobBuilder());
            il.LoadString(metadata.GetOrAddUserString(ThrownText));
            il.OpCode(ILOpCode.Throw);
            bodyOffset = bodies.AddMethodBody(il);
        }

        foreach (var method in Methods)
        {
            owners[method.Name] = metadata.AddMethodDefinition(
                MethodAttributes.Public | (method.Name == ".ctor" ? MethodAttributes.SpecialName | MethodAttributes.RTSpecialName : MethodAttributes.Static),
                MethodImplAttributes.IL,
                metadata.GetOrAddString(method.Name), metadata.GetOrAddBlob(method.Signature), bodyOffset, MetadataTokens.ParameterHandle(1));
        }

        foreach (var reference in TypeReferences)
            AddTypeReference(reference.Assembly, reference.Namespace, reference.Name);

        if (RequiredFeature?.Owner == ParameterOwner)
            metadata.AddParameter(ParameterAttributes.None, metadata.GetOrAddString("value"), sequenceNumber: 1);
        if (DefaultValue is not null)
        {
            var parameter = metadata.AddParameter(ParameterAttributes.Optional | ParameterAttributes.HasDefault, metadata.GetOrAddString("value"), sequenceNumber: 1);
            metadata.AddConstant(parameter, DefaultValue);
        }

        if (RequiredFeature is { } required)
            AddAttribute(owners[required.Owner], "System.Runtime.CompilerServices", "CompilerFeatureRequiredAttribute", required.Feature, required.IsOptional);
        if (Experimental is { } experimental)
            AddAttribute(owners[experimental.Owner], "System.Diagnostics.CodeAnalysis", "ExperimentalAttribute", experimental.Id);
        foreach (var context in NullableContexts)
            AddNullableContext(owners[context.Owner], context.Value);

        foreach (var forwarder in Forwarders)
        {
            var target = metadata.AddAssemblyReference(
                metadata.GetOrAddString(forwarder.Assembly), Version, culture: default, publicKeyOrToken: default, flags: default, hashValue: default);
            // 0x00200000 is IsTypeForwarder, which TypeAttributes does not name.
            metadata.AddExportedType(
                (TypeAttributes)0x00200000, metadata.GetOrAddString(forwarder.Namespace), metadata.GetOrAddString(forwarder.Name), target, typeDefinitionId: 0);
        }

        foreach (var type in ModuleTypes)
        {
            var module = metadata.AddAssemblyFile(metadata.GetOrAddString("other.netmodule"), hashValue: default, containsMetadata: true);
            metadata.AddExportedType(
                TypeAttributes.Public, metadata.GetOrAddString(type.Namespace), metadata.GetOrAddString(type.Name), module, typeDefinitionId: 0);
        }

        var image = new BlobBuilder();
        new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), bodies.Builder).Serialize(image);
        return image.ToArray();

        TypeReferenceHandle AddTypeReference(string assembly, string @namespace, string typeName) => metadata.AddTypeReference(
            assembly.Length == 0
                ? MetadataTokens.TypeReferenceHandle(metadata.GetRowCount(TableIndex.TypeRef) + 1)
                : metadata.AddAssemblyReference(
                    metadata.GetOrAddString(assembly), Version, culture: default, publicKeyOrToken: default, flags: default, hashValue: default),
            metadata.GetOrAddString(@namespace),
            metadata.GetOrAddString(typeName));

        // [name(text)], or [name(text, IsOptional = true)]
        void AddAttribute(EntityHandle owner, string @namespace, string attributeName, string text, bool isOptional = false)
        {
            var signature = new BlobBuilder();
            new BlobEncoder(signature).MethodSignature(isInstanceMethod: true)
                .Parameters(1, static returnType => returnType.Void(), static parameters => parameters.AddParameter().Type().String());
            var attribute = AddTypeReference("System.Runtime", @namespace, attributeName);
            var constructor = metadata.AddMemberReference(attribute, metadata.GetOrAddString(".ctor"), metadata.GetOrAddBlob(signature));

            var value = new BlobBuilder();
            new BlobEncoder(value).CustomAttributeSignature(
                fixedArguments => fixedArguments.AddArgument().Scalar().Constant(text),
                namedArguments =>
                {
                    var encoder = namedArguments.Count(isOptional ? 1 : 0);
                    if (isOptional)
                    {
                        encoder.AddArgument(isField: false, static type => type.ScalarType().Boolean(),
                            static name => name.Name("IsOptional"), static literal => literal.Scalar().Constant(true));
                    }
                });
            metadata.AddCustomAttribute(owner, constructor, metadata.GetOrAddBlob(value));
        }

        // [NullableContext(value)]
        void AddNullableContext(EntityHandle owner, byte value)
        {
            var signature = new BlobBuilder();
            new BlobEncoder(signature).MethodSignature(isInstanceMethod: true)
                .Parameters(1, static returnType => returnType.Void(), static parameters => parameters.AddParameter().Type().Byte());
            var attribute = AddTypeReference("System.Runtime", "System.Runtime.CompilerServices", "NullableContextAttribute");
            var constructor = metadata.AddMemberReference(attribute, metadata.GetOrAddString(".ctor"), metadata.GetOrAddBlob(signature));

            var arguments = new BlobBuilder();
            new BlobEncoder(arguments).CustomAttributeSignature(
                fixedArguments => fixedArguments.AddArgument().Scalar().Constant(value),
                static namedArguments => namedArguments.Count(0));
            metadata.AddCustomAttribute(owner, constructor, metadata.GetOrAddBlob(arguments));
        }

        TypeDefinitionHandle AddType(TypeAttributes attributes, string @namespace, string typeName, EntityHandle baseType = default) => metadata.AddTypeDefinition(
            attributes,
            metadata.GetOrAddString(@namespace),
            metadata.GetOrAddString(typeName),
            baseType,
            MetadataTokens.FieldDefinitionHandle(1),
            MetadataTokens.MethodDefinitionHandle(1));
    }
}
