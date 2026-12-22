using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The references of an emitted module to assemblies, types and members of the reference set, and
/// to the structs it defines itself, whose handles <see cref="AddDefinition"/> gives.
/// Each AssemblyRef, TypeRef, TypeSpec and MemberRef row is added once, on first use, and the
/// same handle is returned after that, so each <c>Get</c> method may add rows and the module
/// references only the assemblies whose types it uses.
/// </summary>
/// <param name="metadata">The module's metadata.</param>
/// <param name="core">The .NET types the compiler itself needs.</param>
internal sealed class MetadataReferences(MetadataBuilder metadata, CoreTypes core)
{
    private readonly MetadataBuilder _metadata = metadata;
    private readonly CoreTypes _core = core;

    private readonly Dictionary<ReferenceAssembly, AssemblyReferenceHandle> _assemblies = [];
    private readonly Dictionary<MetadataTypeSymbol, TypeReferenceHandle> _types = [];
    private readonly Dictionary<StructSymbol, TypeDefinitionHandle> _definitions = [];
    private readonly Dictionary<BlobHandle, TypeSpecificationHandle> _typeSpecifications = [];
    private readonly Dictionary<(ReferenceAssembly Assembly, MethodDefinitionHandle Method), CallTarget> _methods = [];
    private readonly Dictionary<MetadataField, MemberReferenceHandle> _fields = [];
    private readonly Dictionary<TypeSymbol, (CallTarget GetDefault, CallTarget Compare)> _equalityComparers = [];

    /// <summary>
    /// Makes <paramref name="type"/>, which the module defines at <paramref name="handle"/>, one
    /// that signatures and instructions can refer to.
    /// </summary>
    public void AddDefinition(StructSymbol type, TypeDefinitionHandle handle) => _definitions.Add(type, handle);

    /// <summary>
    /// <c>System.Object</c>.
    /// </summary>
    public TypeReferenceHandle GetObject() => GetTypeReference(_core.Object);

    /// <summary>
    /// <c>System.ValueType</c>.
    /// </summary>
    public TypeReferenceHandle GetValueType() => GetTypeReference(_core.ValueType);

    /// <summary>
    /// <c>System.String</c>.
    /// </summary>
    public TypeReferenceHandle GetString() => GetTypeReference(_core.String);

    /// <summary>
    /// The .NET type of the values of <paramref name="type"/>, a primitive type, a .NET one, a
    /// struct of the module or an array, as the operand of an instruction.
    /// </summary>
    public EntityHandle GetType(TypeSymbol type)
    {
        switch (type)
        {
            case MetadataTypeSymbol metadataType:
                return GetTypeReference(metadataType);
            case StructSymbol defined:
                return _definitions[defined];
            case PrimitiveTypeSymbol primitive:
                return GetTypeReference(_core.GetPrimitive(primitive));
            case ArrayTypeSymbol:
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
    /// The constructor of <c>System.Runtime.CompilerServices.CompilerGeneratedAttribute</c>.
    /// </summary>
    public EntityHandle GetCompilerGeneratedConstructor()
        => GetMethodReference(_core.CompilerGeneratedAttribute.GetRequiredMethod(".ctor", isStatic: false)).Method;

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
            var constructedType = new BlobBuilder();
            Encode(new BlobEncoder(constructedType).TypeSpecificationSignature().GenericInstantiation(definition, 1, isValueType: false).AddArgument(), type);
            var parent = GetTypeSpecification(constructedType);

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
                method.Name,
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
        switch (type)
        {
            case MetadataTypeSymbol named:
                encoder.Type(GetTypeReference(named), named.IsValueType);
                break;
            case StructSymbol defined:
                encoder.Type(_definitions[defined], isValueType: true);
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
