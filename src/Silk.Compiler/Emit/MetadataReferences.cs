using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// What an emitted module refers to: assemblies, types and members of the references, and its own types. A row is added
/// when it is first asked for, so the module refers only to what it uses.
/// </summary>
internal sealed class MetadataReferences(MetadataBuilder metadata, CoreTypes core)
{
    /// <summary>The value of an attribute without arguments: a prolog, and no named arguments.</summary>
    private static readonly byte[] AttributeValueWithoutArguments = [0x01, 0x00, 0x00, 0x00];

    private readonly MetadataBuilder _metadata = metadata;
    private readonly CoreTypes _core = core;

    private readonly Dictionary<ReferenceAssembly, AssemblyReferenceHandle> _assemblies = [];
    private readonly Dictionary<MetadataTypeSymbol, TypeReferenceHandle> _types = [];
    private readonly Dictionary<DeclaredTypeSymbol, TypeDefinitionHandle> _definitions = [];
    private readonly Dictionary<BlobHandle, TypeSpecificationHandle> _typeSpecifications = [];
    private readonly Dictionary<(ReferenceAssembly Assembly, MethodDefinitionHandle Method), CallTarget> _methods = [];
    private readonly Dictionary<MetadataField, MemberReferenceHandle> _fields = [];
    private readonly Dictionary<TypeSymbol, (CallTarget GetDefault, CallTarget Compare)> _equalityComparers = [];
    private readonly Dictionary<TypeSymbol, CallTarget> _hashCodeAdditions = [];
    private readonly Dictionary<(NullableTypeSymbol Type, string Name), MemberReferenceHandle> _nullableMembers = [];
    private MemberReferenceHandle _addToHashCode;

    /// <summary>Adds a type of the module, so that signatures and instructions can refer to it.</summary>
    public void AddDefinition(DeclaredTypeSymbol type, TypeDefinitionHandle handle) => _definitions.Add(type, handle);

    public TypeReferenceHandle GetObject() => GetTypeReference(_core.Object);

    public CallTarget GetObjectConstructor()
        => new(GetMethodReference(_core.Object.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method, ParameterCount: 1, ReturnsValue: false);

    public CallTarget GetObjectGetType() => GetMethodReference(_core.Object.GetRequiredMethod("GetType", isStatic: false));

    public CallTarget GetNullReferenceConstructor()
        => GetMethodReference(_core.NullReferenceException.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false, TypeSymbol.String));

    public TypeSymbol ValueType => _core.ValueType;

    public TypeReferenceHandle GetString() => GetTypeReference(_core.String);

    public EntityHandle GetType(TypeSymbol type)
    {
        type = type.DotNetType;
        switch (type)
        {
            case MetadataTypeSymbol metadataType:
                return GetTypeReference(metadataType);
            case DeclaredTypeSymbol defined:
                return _definitions[defined];
            case PrimitiveTypeSymbol primitive:
                return GetTypeReference(_core.GetPrimitive(primitive));
            case ArrayTypeSymbol or NullableTypeSymbol:
                var signature = new BlobBuilder();
                Encode(new BlobEncoder(signature).TypeSpecificationSignature(), type);
                return GetTypeSpecification(signature);
            default:
                throw new ArgumentException($"Type '{type.Name}' is not one .NET type.", nameof(type));
        }
    }

    public CallTarget GetStringConcatOfArray()
        => GetStaticMethod(_core.String, "Concat", new ArrayTypeSymbol(TypeSymbol.String));

    public EntityHandle GetAssemblyMetadataConstructor()
        => GetMethodReference(_core.AssemblyMetadataAttribute.GetRequiredMethod(
            MetadataMethod.ConstructorName, isStatic: false, TypeSymbol.String, TypeSymbol.String)).Method;

    public void Mark(EntityHandle target, EntityHandle attribute)
        => _metadata.AddCustomAttribute(target, attribute, _metadata.GetOrAddBlob(AttributeValueWithoutArguments));

    /// <summary>
    /// Gives <paramref name="target"/> a <c>[Nullable]</c>, unless the closest <c>[NullableContext]</c>, whose value is
    /// <paramref name="context"/>, says the same.
    /// </summary>
    public void MarkNullable(EntityHandle target, ImmutableArray<byte> annotation, byte? context)
    {
        if (!NullabilityAnnotation.IsNeeded(annotation, context))
            return;

        // The constructor takes one value, or an array.
        if (annotation is [var value])
        {
            MarkWithByte(target, _core.NullableAttribute, value);
            return;
        }

        var blob = new BlobBuilder();
        blob.WriteUInt16(1);
        blob.WriteInt32(annotation.Length);
        blob.WriteBytes(annotation);
        blob.WriteUInt16(0);
        var constructor = _core.NullableAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false, new ArrayTypeSymbol(TypeSymbol.UInt8));
        _metadata.AddCustomAttribute(target, GetMethodReference(constructor).Method, _metadata.GetOrAddBlob(blob));
    }

    public void MarkNullableContext(EntityHandle target, byte value) => MarkWithByte(target, _core.NullableContextAttribute, value);

    private void MarkWithByte(EntityHandle target, MetadataTypeSymbol attribute, byte value)
        => _metadata.AddCustomAttribute(
            target,
            GetMethodReference(attribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false, TypeSymbol.UInt8)).Method,
            _metadata.GetOrAddBlob((byte[])[0x01, 0x00, value, 0x00, 0x00]));

    public EntityHandle GetCompilerGeneratedConstructor()
        => GetMethodReference(_core.CompilerGeneratedAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    public EntityHandle GetDoesNotReturnConstructor()
        => GetMethodReference(_core.DoesNotReturnAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    public EntityHandle GetIsReadOnlyConstructor()
        => GetMethodReference(_core.IsReadOnlyAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    public EntityHandle GetPreserveBaseOverridesConstructor()
        => GetMethodReference(_core.PreserveBaseOverridesAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    public EntityHandle GetRuntimeCompatibilityConstructor()
        => GetMethodReference(_core.RuntimeCompatibilityAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    public TypeReferenceHandle GetInAttribute() => GetTypeReference(_core.InAttribute);

    public CallTarget GetStringConcat(int count)
        => GetStaticMethod(_core.String, "Concat", [.. Enumerable.Repeat(TypeSymbol.String, count)]);

    public CallTarget GetOperatorMethod(OperatorMethod method)
        => GetStaticMethod(_core.GetPrimitive(method.DeclaringType), method.Name, method.Left, method.Right);

    /// <summary>
    /// Gets the methods of <c>EqualityComparer&lt;T&gt;</c> that get the default comparer and compare two values.
    /// </summary>
    public (CallTarget GetDefault, CallTarget Compare) GetEqualityComparer(TypeSymbol type)
    {
        if (!_equalityComparers.TryGetValue(type, out var comparer))
        {
            var definition = GetTypeReference(_core.EqualityComparer);
            var parent = GetConstructedType(definition, type);

            // The signatures are those of the definition, so T is its first type parameter.
            var getDefault = new BlobBuilder();
            new BlobEncoder(getDefault).MethodSignature().Parameters(
                0,
                returnType => returnType.Type().GenericInstantiation(definition, 1, isValueType: false).AddArgument().GenericTypeParameter(0),
                static _ => { });
            var equals = new BlobBuilder();
            new BlobEncoder(equals).MethodSignature(isInstanceMethod: true).Parameters(
                2,
                static returnType => returnType.Type().Boolean(),
                static parameters =>
                {
                    parameters.AddParameter().Type().GenericTypeParameter(0);
                    parameters.AddParameter().Type().GenericTypeParameter(0);
                });

            comparer = (
                new CallTarget(AddMember("get_Default", getDefault), 0, ReturnsValue: true),
                new CallTarget(AddMember("Equals", equals), 3, ReturnsValue: true));
            _equalityComparers.Add(type, comparer);

            MemberReferenceHandle AddMember(string name, BlobBuilder signature)
                => _metadata.AddMemberReference(parent, _metadata.GetOrAddString(name), _metadata.GetOrAddBlob(signature));
        }

        return comparer;
    }

    public EntityHandle GetEquatable(TypeSymbol type) => GetConstructedType(GetTypeReference(_core.Equatable), type);

    public TypeSymbol HashCodeType => _core.HashCode;

    public CallTarget GetHashCodeAdd(TypeSymbol type)
    {
        if (!_hashCodeAdditions.TryGetValue(type, out var add))
        {
            if (_addToHashCode.IsNil)
            {
                var signature = new BlobBuilder();
                new BlobEncoder(signature).MethodSignature(genericParameterCount: 1, isInstanceMethod: true).Parameters(
                    1,
                    static returnType => returnType.Void(),
                    static parameters => parameters.AddParameter().Type().GenericMethodTypeParameter(0));
                _addToHashCode = _metadata.AddMemberReference(
                    GetTypeReference(_core.HashCode), _metadata.GetOrAddString("Add"), _metadata.GetOrAddBlob(signature));
            }

            var instantiation = new BlobBuilder();
            Encode(new BlobEncoder(instantiation).MethodSpecificationSignature(1).AddArgument(), type);
            add = new CallTarget(_metadata.AddMethodSpecification(_addToHashCode, _metadata.GetOrAddBlob(instantiation)), 2, ReturnsValue: false);
            _hashCodeAdditions.Add(type, add);
        }

        return add;
    }

    public CallTarget GetHashCodeResult() => GetMethodReference(_core.HashCode.GetRequiredMethod("ToHashCode", isStatic: false));

    public CallTarget GetNullableConstructor(NullableTypeSymbol type)
        => new(GetNullableMember(type, MetadataMethod.ConstructorName, static signature => signature.Parameters(
            1,
            static returnType => returnType.Void(),
            static parameters => parameters.AddParameter().Type().GenericTypeParameter(0))), ParameterCount: 1, ReturnsValue: true);

    public CallTarget GetNullableHasValue(NullableTypeSymbol type)
        => new(GetNullableMember(type, "get_HasValue", static signature => signature.Parameters(
            0, static returnType => returnType.Type().Boolean(), static _ => { })), ParameterCount: 1, ReturnsValue: true);

    /// <summary>Gets the method that gets the value, or the zero value for null.</summary>
    public CallTarget GetNullableValue(NullableTypeSymbol type)
        => new(GetNullableMember(type, "GetValueOrDefault", static signature => signature.Parameters(
            0, static returnType => returnType.Type().GenericTypeParameter(0), static _ => { })), ParameterCount: 1, ReturnsValue: true);

    /// <summary>
    /// Gets a member of a nullable value type. Its signature is that of the definition, so <c>T</c> is its first type
    /// parameter.
    /// </summary>
    private MemberReferenceHandle GetNullableMember(NullableTypeSymbol type, string name, Action<MethodSignatureEncoder> encode)
    {
        if (!_nullableMembers.TryGetValue((type, name), out var handle))
        {
            var signature = new BlobBuilder();
            encode(new BlobEncoder(signature).MethodSignature(isInstanceMethod: true));
            handle = _metadata.AddMemberReference(GetType(type), _metadata.GetOrAddString(name), _metadata.GetOrAddBlob(signature));
            _nullableMembers.Add((type, name), handle);
        }

        return handle;
    }

    private TypeSpecificationHandle GetConstructedType(TypeReferenceHandle definition, TypeSymbol argument)
    {
        var signature = new BlobBuilder();
        Encode(new BlobEncoder(signature).TypeSpecificationSignature().GenericInstantiation(definition, 1, isValueType: false).AddArgument(), argument);
        return GetTypeSpecification(signature);
    }

    private CallTarget GetStaticMethod(MetadataTypeSymbol type, string name, params ReadOnlySpan<TypeSymbol> parameterTypes)
        => GetMethodReference(type.GetRequiredMethod(name, isStatic: true, parameterTypes));

    private AssemblyReferenceHandle GetAssemblyReference(ReferenceAssembly assembly)
    {
        if (!_assemblies.TryGetValue(assembly, out var handle))
        {
            var identity = assembly.Identity;
            handle = _metadata.AddAssemblyReference(
                name: _metadata.GetOrAddString(assembly.Name),
                version: identity.Version,
                culture: _metadata.GetOrAddString(identity.Culture),
                publicKeyOrToken: _metadata.GetOrAddBlob(identity.PublicKeyToken),
                flags: default,
                hashValue: default);
            _assemblies.Add(assembly, handle);
        }

        return handle;
    }

    /// <summary>
    /// Gets a type of another assembly. A nested one is found in the type around it, and has no namespace.
    /// </summary>
    private TypeReferenceHandle GetTypeReference(MetadataTypeSymbol type)
    {
        if (!_types.TryGetValue(type, out var handle))
        {
            handle = _metadata.AddTypeReference(
                resolutionScope: type.DeclaringType is { } declaringType ? GetTypeReference(declaringType) : GetAssemblyReference(type.Assembly),
                @namespace: type.DeclaringType is null ? _metadata.GetOrAddString(type.Namespace) : default,
                name: _metadata.GetOrAddString(type.MetadataName));
            _types.Add(type, handle);
        }

        return handle;
    }

    /// <summary>
    /// Gets the type that a signature describes. Types that differ only in what they say about null have the same one.
    /// </summary>
    private TypeSpecificationHandle GetTypeSpecification(BlobBuilder signature)
    {
        var blob = _metadata.GetOrAddBlob(signature);
        if (!_typeSpecifications.TryGetValue(blob, out var handle))
        {
            handle = _metadata.AddTypeSpecification(blob);
            _typeSpecifications.Add(blob, handle);
        }

        return handle;
    }

    public CallTarget GetMethodReference(MetadataMethod method)
    {
        var key = (method.DeclaringType.Assembly, method.Handle);
        if (!_methods.TryGetValue(key, out var target))
        {
            var handle = AddMemberReference(
                method.DeclaringType,
                method.MetadataName,
                reader => reader.GetMethodDefinition(method.Handle).Signature,
                SignatureCopier.CopyMethod);
            target = new CallTarget(
                handle,
                method.ParameterTypes.Length + (method.IsStatic || method.IsConstructor ? 0 : 1),
                TypeMapper.ReturnsValue(method.ReturnType));
            _methods.Add(key, target);
        }

        return target;
    }

    public MemberReferenceHandle GetFieldReference(MetadataField field)
    {
        if (!_fields.TryGetValue(field, out var handle))
        {
            handle = AddMemberReference(
                field.DeclaringType,
                field.Name,
                reader => reader.GetFieldDefinition(field.Handle).Signature,
                SignatureCopier.CopyField);
            _fields.Add(field, handle);
        }

        return handle;
    }

    private delegate BlobBuilder CopySignature(ref BlobReader source, Func<EntityHandle, EntityHandle> translate);

    /// <summary>
    /// Adds a member with its signature from the reference assembly. The runtime compares all of that to find the
    /// member, custom modifiers included.
    /// </summary>
    private MemberReferenceHandle AddMemberReference(
        MetadataTypeSymbol type, string name, Func<MetadataReader, BlobHandle> signatureOf, CopySignature copy)
    {
        var signature = type.Assembly.Read(reader =>
        {
            var source = reader.GetBlobReader(signatureOf(reader));
            return copy(ref source, handle => GetTypeReference(
                _core.References.ResolveType(type.Assembly, reader, handle)
                    ?? throw new UnreachableException("A member that a program can use has only types that are referenced.")));
        });

        return _metadata.AddMemberReference(GetTypeReference(type), _metadata.GetOrAddString(name), _metadata.GetOrAddBlob(signature));
    }

    public void Encode(SignatureTypeEncoder encoder, TypeSymbol type)
    {
        type = type.DotNetType;
        switch (type)
        {
            case MetadataTypeSymbol named:
                encoder.Type(GetTypeReference(named), named.IsValueType);
                break;
            case DeclaredTypeSymbol defined:
                encoder.Type(_definitions[defined], defined.IsValueType);
                break;
            case NullableTypeSymbol nullable:
                Encode(encoder.GenericInstantiation(GetTypeReference(_core.Nullable), 1, isValueType: true).AddArgument(), nullable.UnderlyingType);
                break;
            case ArrayTypeSymbol array:
                Encode(encoder.SZArray(), array.ElementType);
                break;
            default:
                TypeMapper.Encode(encoder, type);
                break;
        }
    }

    /// <summary>Encodes the type that a method returns, where <c>Unit</c> becomes <c>void</c>.</summary>
    public void EncodeReturn(ReturnTypeEncoder encoder, TypeSymbol type)
    {
        if (!TypeMapper.ReturnsValue(type))
            encoder.Void();
        else
            Encode(encoder.Type(), type);
    }
}
