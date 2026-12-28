using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The references of an emitted module to assemblies, types and members of the reference set, and
/// to the types it defines itself, whose handles <see cref="AddDefinition"/> gives.
/// Each AssemblyRef, TypeRef, TypeSpec, MemberRef and MethodSpec row is added once, on first use, and the
/// same handle is returned after that, so each <c>Get</c> method may add rows and the module
/// references only the assemblies whose types it uses.
/// </summary>
/// <param name="metadata">The module's metadata.</param>
/// <param name="core">The .NET types the compiler itself needs.</param>
internal sealed class MetadataReferences(MetadataBuilder metadata, CoreTypes core)
{
    /// <summary>
    /// The value blob of a custom attribute without arguments: the prolog and a count of
    /// zero named arguments.
    /// </summary>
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

    /// <summary>
    /// Makes <paramref name="type"/>, which the module defines at <paramref name="handle"/>, one
    /// that signatures and instructions can refer to.
    /// </summary>
    public void AddDefinition(DeclaredTypeSymbol type, TypeDefinitionHandle handle) => _definitions.Add(type, handle);

    /// <summary>
    /// <c>System.Object</c>.
    /// </summary>
    public TypeReferenceHandle GetObject() => GetTypeReference(_core.Object);

    /// <summary>
    /// The constructor of <c>System.Object</c>, called on an object that is being created.
    /// </summary>
    public CallTarget GetObjectConstructor()
        => new(GetMethodReference(_core.Object.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method, ParameterCount: 1, ReturnsValue: false);

    /// <summary>
    /// The method <c>Object.GetType()</c>.
    /// </summary>
    public CallTarget GetObjectGetType() => GetMethodReference(_core.Object.GetRequiredMethod("GetType", isStatic: false));

    /// <summary>
    /// The constructor of <c>System.NullReferenceException</c> that takes a message.
    /// </summary>
    public CallTarget GetNullReferenceConstructor()
        => GetMethodReference(_core.NullReferenceException.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false, TypeSymbol.String));

    /// <summary>
    /// <c>ExceptionDispatchInfo.Throw(Exception)</c>, which keeps the stack trace of the exception.
    /// </summary>
    public CallTarget GetThrowKeepingStackTrace() => GetStaticMethod(_core.ExceptionDispatchInfo, "Throw", _core.Exception);

    /// <summary>
    /// <c>System.ValueType</c>, the base class of every struct.
    /// </summary>
    public TypeSymbol ValueType => _core.ValueType;

    /// <summary>
    /// <c>System.String</c>.
    /// </summary>
    public TypeReferenceHandle GetString() => GetTypeReference(_core.String);

    /// <summary>
    /// The .NET type of the values of <paramref name="type"/>, a primitive type, a .NET one, a
    /// type of the module, a nullable value type or an array, as the operand of an instruction.
    /// </summary>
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

    /// <summary>
    /// <c>String.Concat(String[])</c>.
    /// </summary>
    public CallTarget GetStringConcatOfArray()
        => GetStaticMethod(_core.String, "Concat", new ArrayTypeSymbol(TypeSymbol.String));

    /// <summary>
    /// The constructor of <c>System.Reflection.AssemblyMetadataAttribute</c>, which takes a key and a value.
    /// </summary>
    public EntityHandle GetAssemblyMetadataConstructor()
        => GetMethodReference(_core.AssemblyMetadataAttribute.GetRequiredMethod(
            MetadataMethod.ConstructorName, isStatic: false, TypeSymbol.String, TypeSymbol.String)).Method;

    /// <summary>
    /// Gives <paramref name="target"/> a custom attribute without arguments, whose constructor is <paramref name="attribute"/>.
    /// </summary>
    public void Mark(EntityHandle target, EntityHandle attribute)
        => _metadata.AddCustomAttribute(target, attribute, _metadata.GetOrAddBlob(AttributeValueWithoutArguments));

    /// <summary>
    /// Gives <paramref name="target"/> a <c>[Nullable]</c> with <paramref name="annotation"/>, unless
    /// <paramref name="context"/>, the value of the closest <c>[NullableContext]</c>, says the same.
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

    /// <summary>
    /// Gives <paramref name="target"/>, a type or method, a <c>[NullableContext]</c> with <paramref name="value"/>.
    /// </summary>
    public void MarkNullableContext(EntityHandle target, byte value) => MarkWithByte(target, _core.NullableContextAttribute, value);

    private void MarkWithByte(EntityHandle target, MetadataTypeSymbol attribute, byte value)
        => _metadata.AddCustomAttribute(
            target,
            GetMethodReference(attribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false, TypeSymbol.UInt8)).Method,
            _metadata.GetOrAddBlob((byte[])[0x01, 0x00, value, 0x00, 0x00]));

    /// <summary>
    /// The constructor of <c>System.Runtime.CompilerServices.CompilerGeneratedAttribute</c>.
    /// </summary>
    public EntityHandle GetCompilerGeneratedConstructor()
        => GetMethodReference(_core.CompilerGeneratedAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    /// <summary>
    /// The constructor of <c>System.Diagnostics.CodeAnalysis.DoesNotReturnAttribute</c>.
    /// </summary>
    public EntityHandle GetDoesNotReturnConstructor()
        => GetMethodReference(_core.DoesNotReturnAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    /// <summary>
    /// The constructor of <c>System.Runtime.CompilerServices.IsReadOnlyAttribute</c>.
    /// </summary>
    public EntityHandle GetIsReadOnlyConstructor()
        => GetMethodReference(_core.IsReadOnlyAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    /// <summary>
    /// The constructor of <c>System.Runtime.CompilerServices.PreserveBaseOverridesAttribute</c>.
    /// </summary>
    public EntityHandle GetPreserveBaseOverridesConstructor()
        => GetMethodReference(_core.PreserveBaseOverridesAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    /// <summary>
    /// The constructor of <c>System.Runtime.CompilerServices.RuntimeCompatibilityAttribute</c>, which takes no arguments.
    /// </summary>
    public EntityHandle GetRuntimeCompatibilityConstructor()
        => GetMethodReference(_core.RuntimeCompatibilityAttribute.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false)).Method;

    /// <summary>
    /// <c>System.Runtime.InteropServices.InAttribute</c>.
    /// </summary>
    public TypeReferenceHandle GetInAttribute() => GetTypeReference(_core.InAttribute);

    /// <summary>
    /// <c>String.Concat</c> of <paramref name="count"/> strings, each a separate argument.
    /// </summary>
    public CallTarget GetStringConcat(int count)
        => GetStaticMethod(_core.String, "Concat", [.. Enumerable.Repeat(TypeSymbol.String, count)]);

    /// <summary>
    /// The static method an operator calls.
    /// </summary>
    public CallTarget GetOperatorMethod(OperatorMethod method)
        => GetStaticMethod(_core.GetPrimitive(method.DeclaringType), method.Name, method.Left, method.Right);

    /// <summary>
    /// The getter of <c>EqualityComparer&lt;T&gt;.Default</c> and the method
    /// <c>EqualityComparer&lt;T&gt;.Equals(T, T)</c>, where <c>T</c> is <paramref name="type"/>.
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

    /// <summary>
    /// <c>System.IEquatable&lt;T&gt;</c>, where <c>T</c> is <paramref name="type"/>.
    /// </summary>
    public EntityHandle GetEquatable(TypeSymbol type) => GetConstructedType(GetTypeReference(_core.Equatable), type);

    /// <summary>
    /// <c>System.HashCode</c>, a struct whose zero value has no values yet.
    /// </summary>
    public TypeSymbol HashCodeType => _core.HashCode;

    /// <summary>
    /// The method <c>HashCode.Add&lt;T&gt;(T)</c>, where <c>T</c> is <paramref name="type"/>.
    /// </summary>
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

    /// <summary>
    /// The method <c>HashCode.ToHashCode()</c>.
    /// </summary>
    public CallTarget GetHashCodeResult() => GetMethodReference(_core.HashCode.GetRequiredMethod("ToHashCode", isStatic: false));

    /// <summary>
    /// The constructor of <paramref name="type"/>, a nullable value type <c>T?</c>, which takes the <c>T</c>.
    /// </summary>
    public CallTarget GetNullableConstructor(NullableTypeSymbol type)
        => new(GetNullableMember(type, MetadataMethod.ConstructorName, static signature => signature.Parameters(
            1,
            static returnType => returnType.Void(),
            static parameters => parameters.AddParameter().Type().GenericTypeParameter(0))), ParameterCount: 1, ReturnsValue: true);

    /// <summary>
    /// The method of <paramref name="type"/>, a nullable value type, that gets whether it holds a value.
    /// </summary>
    public CallTarget GetNullableHasValue(NullableTypeSymbol type)
        => new(GetNullableMember(type, "get_HasValue", static signature => signature.Parameters(
            0, static returnType => returnType.Type().Boolean(), static _ => { })), ParameterCount: 1, ReturnsValue: true);

    /// <summary>
    /// The method of <paramref name="type"/>, a nullable value type, that gets the value it holds, or the zero value for null.
    /// </summary>
    public CallTarget GetNullableValue(NullableTypeSymbol type)
        => new(GetNullableMember(type, "GetValueOrDefault", static signature => signature.Parameters(
            0, static returnType => returnType.Type().GenericTypeParameter(0), static _ => { })), ParameterCount: 1, ReturnsValue: true);

    /// <summary>
    /// Returns the reference to the member <paramref name="name"/> of <paramref name="type"/>. Its signature, which
    /// <paramref name="encode"/> writes, is that of the definition, so <c>T</c> is its first type parameter.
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

    /// <summary>
    /// The generic class or interface <paramref name="definition"/>, which has one type parameter,
    /// with <paramref name="argument"/> as its type argument.
    /// </summary>
    private TypeSpecificationHandle GetConstructedType(TypeReferenceHandle definition, TypeSymbol argument)
    {
        var signature = new BlobBuilder();
        Encode(new BlobEncoder(signature).TypeSpecificationSignature().GenericInstantiation(definition, 1, isValueType: false).AddArgument(), argument);
        return GetTypeSpecification(signature);
    }

    private CallTarget GetStaticMethod(MetadataTypeSymbol type, string name, params ReadOnlySpan<TypeSymbol> parameterTypes)
        => GetMethodReference(type.GetRequiredMethod(name, isStatic: true, parameterTypes));

    /// <summary>
    /// Returns the reference to <paramref name="assembly"/>, adding the AssemblyRef row, with
    /// the identity of the reference assembly, on first use.
    /// </summary>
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
    /// Returns the reference to <paramref name="type"/>, adding the TypeRef row on first use. The
    /// scope of a nested type is the type around it, and only that one has a namespace.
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
    /// Returns the type that <paramref name="signature"/> describes, adding the TypeSpec row on
    /// first use. Types that differ only in what they say about null have the same signature.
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

    /// <summary>
    /// Returns a call of <paramref name="method"/>, adding the MemberRef row, with the
    /// signature read from the reference assembly, on first use.
    /// </summary>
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

    /// <summary>
    /// Returns the reference to <paramref name="field"/>, adding the MemberRef row, with the
    /// signature read from the reference assembly, on first use.
    /// </summary>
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
    /// Adds a MemberRef row for the member <paramref name="name"/> of <paramref name="type"/>.
    /// Its signature is the one in the reference assembly, custom modifiers included, since the
    /// runtime compares all of it to find the member.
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

    /// <summary>
    /// Encodes <paramref name="type"/> as a signature type (a parameter, local or field type),
    /// adding a reference to each .NET type in it.
    /// </summary>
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

    /// <summary>
    /// Encodes <paramref name="type"/> as a method return type (<c>Unit</c> becomes <c>void</c>).
    /// </summary>
    public void EncodeReturn(ReturnTypeEncoder encoder, TypeSymbol type)
    {
        if (!TypeMapper.ReturnsValue(type))
            encoder.Void();
        else
            Encode(encoder.Type(), type);
    }
}
