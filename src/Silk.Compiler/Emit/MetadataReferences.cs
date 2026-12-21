using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The references of an emitted module to assemblies, types and members of the reference set.
/// Each AssemblyRef, TypeRef and MemberRef row is added once, on first use, and the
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
    private readonly Dictionary<MetadataMethod, CallTarget> _methods = [];

    /// <summary>
    /// <c>System.Object</c>.
    /// </summary>
    public TypeReferenceHandle GetObject() => GetTypeReference(_core.Object);

    /// <summary>
    /// <c>System.String</c>.
    /// </summary>
    public TypeReferenceHandle GetString() => GetTypeReference(_core.String);

    /// <summary>
    /// The .NET type of the values of <paramref name="type"/>, a primitive type or a .NET one,
    /// as the operand of an instruction.
    /// </summary>
    public TypeReferenceHandle GetType(TypeSymbol type) => GetTypeReference(type switch
    {
        MetadataTypeSymbol metadataType => metadataType,
        PrimitiveTypeSymbol primitive => _core.GetPrimitive(primitive),
        _ => throw new ArgumentException($"Type '{type.Name}' is not one .NET type.", nameof(type)),
    });

    /// <summary>
    /// <c>Console.WriteLine(String)</c>.
    /// </summary>
    public CallTarget GetConsoleWriteLine()
        => GetStaticMethod(_core.Console, "WriteLine", TypeSymbol.String);

    /// <summary>
    /// <c>String.Concat(String[])</c>.
    /// </summary>
    public CallTarget GetStringConcatOfArray()
        => GetStaticMethod(_core.String, "Concat", new ArrayTypeSymbol(TypeSymbol.String));

    /// <summary>
    /// <c>CultureInfo.InvariantCulture</c>'s getter.
    /// </summary>
    public CallTarget GetInvariantCulture()
        => GetStaticMethod(_core.CultureInfo, "get_InvariantCulture");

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
    /// <c>Convert.ToString(value, IFormatProvider)</c> for a value of <paramref name="type"/>.
    /// </summary>
    public CallTarget GetConvertToString(TypeSymbol type)
        => GetStaticMethod(_core.Convert, "ToString", type, _core.FormatProvider);

    /// <summary>
    /// The static method an operator calls.
    /// </summary>
    public CallTarget GetOperatorMethod(OperatorMethod method)
        => GetStaticMethod(_core.GetPrimitive(method.DeclaringType), method.Name, method.Left, method.Right);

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
    /// Returns a call of <paramref name="method"/>, adding the MemberRef row, with the
    /// signature read from the reference assembly, on first use.
    /// </summary>
    public CallTarget GetMethodReference(MetadataMethod method)
    {
        if (!_methods.TryGetValue(method, out var target))
        {
            // The signature is the one in the reference assembly, custom modifiers included,
            // since the runtime compares all of it to find the method.
            var assembly = method.DeclaringType.Assembly;
            var signature = assembly.Read(reader =>
            {
                var source = reader.GetBlobReader(reader.GetMethodDefinition(method.Handle).Signature);
                return SignatureCopier.CopyMethod(ref source, handle => GetTypeReference(
                    _core.References.ResolveType(assembly, reader, handle)
                        ?? throw new UnreachableException("A method that a program can use has only types that are referenced.")));
            });

            var handle = _metadata.AddMemberReference(
                GetTypeReference(method.DeclaringType),
                _metadata.GetOrAddString(method.Name),
                _metadata.GetOrAddBlob(signature));
            target = new CallTarget(
                handle,
                method.ParameterTypes.Length + (method.IsStatic || method.IsConstructor ? 0 : 1),
                TypeMapper.ReturnsValue(method.ReturnType));
            _methods.Add(method, target);
        }

        return target;
    }

    /// <summary>
    /// Encodes <paramref name="type"/> as a signature type (a parameter, local or field type),
    /// adding a reference to each .NET type in it.
    /// </summary>
    public void Encode(SignatureTypeEncoder encoder, TypeSymbol type)
    {
        switch (type)
        {
            case MetadataTypeSymbol when type == _core.Object:
                encoder.Object();
                break;
            case MetadataTypeSymbol named:
                encoder.Type(GetTypeReference(named), named.IsValueType);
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
