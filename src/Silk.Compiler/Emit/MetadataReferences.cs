using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The references of an emitted module to framework assemblies, types and members.
/// Each AssemblyRef, TypeRef and MemberRef row is added once, on first use, and the
/// same handle is returned after that.
/// </summary>
internal sealed class MetadataReferences
{
    /// <summary>
    /// The public key token of the framework assemblies (the ECMA key), which every target shares.
    /// </summary>
    private static readonly byte[] FrameworkPublicKeyToken = [0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a];

    private readonly MetadataBuilder _metadata;
    private readonly TargetFramework _target;

    // System.Runtime holds the built-in types; System.Console holds Console.
    private readonly AssemblyReferenceHandle _systemRuntime;
    private readonly AssemblyReferenceHandle _systemConsole;

    private readonly Dictionary<(AssemblyReferenceHandle Assembly, string Namespace, string Name), TypeReferenceHandle> _types = new();
    private readonly Dictionary<(TypeReferenceHandle Parent, string Name, BlobHandle Signature), MemberReferenceHandle> _members = new();

    /// <summary>
    /// Adds the references to the framework assemblies of <paramref name="target"/> to
    /// <paramref name="metadata"/>.
    /// </summary>
    public MetadataReferences(MetadataBuilder metadata, TargetFramework target)
    {
        _metadata = metadata;
        _target = target;
        _systemRuntime = AddFrameworkAssemblyReference("System.Runtime");
        _systemConsole = AddFrameworkAssemblyReference("System.Console");
    }

    /// <summary>
    /// <c>System.Object</c>.
    /// </summary>
    public TypeReferenceHandle Object => GetTypeReference(_systemRuntime, "System", "Object");

    /// <summary>
    /// <c>System.String</c>.
    /// </summary>
    public TypeReferenceHandle String => GetTypeReference(_systemRuntime, "System", "String");

    /// <summary>
    /// <c>Console.WriteLine(String)</c>.
    /// </summary>
    public CallTarget ConsoleWriteLine
        => GetMethodReference(GetTypeReference(_systemConsole, "System", "Console"), "WriteLine",
            returnType: null,
            static parameters => parameters.AddParameter().Type().String(),
            parameterCount: 1);

    /// <summary>
    /// <c>String.Concat(String[])</c>.
    /// </summary>
    public CallTarget StringConcatOfArray
        => GetMethodReference(String, "Concat",
            static type => type.String(),
            static parameters => parameters.AddParameter().Type().SZArray().String(),
            parameterCount: 1);

    /// <summary>
    /// <c>CultureInfo.InvariantCulture</c>'s getter.
    /// </summary>
    public CallTarget InvariantCulture
    {
        get
        {
            var cultureInfo = GetTypeReference(_systemRuntime, "System.Globalization", "CultureInfo");
            return GetMethodReference(cultureInfo, "get_InvariantCulture",
                returnType => returnType.Type(cultureInfo, isValueType: false),
                static _ => { },
                parameterCount: 0);
        }
    }

    /// <summary>
    /// The constructor of <c>System.Runtime.CompilerServices.CompilerGeneratedAttribute</c>.
    /// </summary>
    public MemberReferenceHandle CompilerGeneratedConstructor
    {
        get
        {
            var type = GetTypeReference(_systemRuntime, "System.Runtime.CompilerServices", "CompilerGeneratedAttribute");
            var signature = new BlobBuilder();
            new BlobEncoder(signature)
                .MethodSignature(isInstanceMethod: true)
                .Parameters(0, static returnType => returnType.Void(), static _ => { });
            return GetMemberReference(type, ".ctor", _metadata.GetOrAddBlob(signature));
        }
    }

    /// <summary>
    /// <c>String.Concat</c> of <paramref name="count"/> strings, each a separate argument.
    /// </summary>
    public CallTarget StringConcat(int count)
        => GetMethodReference(String, "Concat",
            static type => type.String(),
            parameters =>
            {
                for (var i = 0; i < count; i++)
                    parameters.AddParameter().Type().String();
            },
            parameterCount: count);

    /// <summary>
    /// <c>Convert.ToString(value, IFormatProvider)</c> for a value of <paramref name="type"/>.
    /// </summary>
    public CallTarget ConvertToString(TypeSymbol type)
    {
        var formatProvider = GetTypeReference(_systemRuntime, "System", "IFormatProvider");
        return GetMethodReference(GetTypeReference(_systemRuntime, "System", "Convert"), "ToString",
            static returnType => returnType.String(),
            parameters =>
            {
                TypeMapper.Encode(parameters.AddParameter().Type(), type);
                parameters.AddParameter().Type().Type(formatProvider, isValueType: false);
            },
            parameterCount: 2);
    }

    /// <summary>
    /// The static method an operator calls. Built-in types are declared in <c>System.Runtime</c>.
    /// </summary>
    public CallTarget OperatorMethod(OperatorMethod method)
    {
        var (@namespace, name) = TypeMapper.GetMetadataName(method.DeclaringType);
        return GetMethodReference(
            GetTypeReference(_systemRuntime, @namespace, name),
            method.Name,
            type => TypeMapper.Encode(type, method.Result),
            parameters =>
            {
                TypeMapper.Encode(parameters.AddParameter().Type(), method.Left);
                TypeMapper.Encode(parameters.AddParameter().Type(), method.Right);
            },
            parameterCount: 2);
    }

    /// <summary>
    /// Adds a reference to the framework assembly <paramref name="name"/> at the target's version.
    /// </summary>
    private AssemblyReferenceHandle AddFrameworkAssemblyReference(string name) =>
        _metadata.AddAssemblyReference(
            name: _metadata.GetOrAddString(name),
            version: _target.ReferenceAssemblyVersion,
            culture: default,
            publicKeyOrToken: _metadata.GetOrAddBlob(FrameworkPublicKeyToken),
            flags: default,
            hashValue: default);

    /// <summary>
    /// Returns the reference to an external type, adding the TypeRef row on first use.
    /// </summary>
    private TypeReferenceHandle GetTypeReference(AssemblyReferenceHandle assembly, string @namespace, string name)
    {
        var key = (assembly, @namespace, name);
        if (!_types.TryGetValue(key, out var handle))
        {
            handle = _metadata.AddTypeReference(
                resolutionScope: assembly,
                @namespace: _metadata.GetOrAddString(@namespace),
                name: _metadata.GetOrAddString(name));
            _types.Add(key, handle);
        }

        return handle;
    }

    /// <summary>
    /// Returns a call of a static method on an external type, adding the MemberRef row
    /// on first use. Overloads are told apart by their signature blob, which the
    /// metadata builder deduplicates. A null <paramref name="returnType"/> means the
    /// method returns <c>void</c>.
    /// </summary>
    private CallTarget GetMethodReference(
        TypeReferenceHandle parent,
        string name,
        Action<SignatureTypeEncoder>? returnType,
        Action<ParametersEncoder> parameters,
        int parameterCount)
    {
        var signature = new BlobBuilder();
        new BlobEncoder(signature)
            .MethodSignature()
            .Parameters(parameterCount,
                encoder =>
                {
                    if (returnType is null)
                        encoder.Void();
                    else
                        returnType(encoder.Type());
                },
                parameters);

        var handle = GetMemberReference(parent, name, _metadata.GetOrAddBlob(signature));
        return new CallTarget(handle, parameterCount, ReturnsValue: returnType is not null);
    }

    /// <summary>
    /// Returns the reference to a member of <paramref name="parent"/>, adding the
    /// MemberRef row on first use.
    /// </summary>
    private MemberReferenceHandle GetMemberReference(TypeReferenceHandle parent, string name, BlobHandle signature)
    {
        var key = (parent, name, signature);
        if (!_members.TryGetValue(key, out var handle))
        {
            handle = _metadata.AddMemberReference(parent, _metadata.GetOrAddString(name), signature);
            _members.Add(key, handle);
        }

        return handle;
    }
}
