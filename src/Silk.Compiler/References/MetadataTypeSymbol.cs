using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A type declared in a referenced assembly. Its members are read from metadata when they are
/// first asked for.
/// </summary>
internal sealed class MetadataTypeSymbol : NamedTypeSymbol
{
    private readonly ReferenceSet _references;
    private readonly TypeDefinitionHandle _handle;
    private ImmutableArray<MetadataMethod> _methods;

    private MetadataTypeSymbol(
        ReferenceSet references,
        ReferenceAssembly assembly,
        TypeDefinitionHandle handle,
        string @namespace,
        string metadataName,
        int arity,
        bool isValueType)
        : base(@namespace, metadataName.Split('`')[0], arity)
    {
        _references = references;
        _handle = handle;
        Assembly = assembly;
        MetadataName = metadataName;
        IsValueType = isValueType;
    }

    /// <summary>
    /// Gets the assembly that declares the type.
    /// </summary>
    public ReferenceAssembly Assembly { get; }

    /// <summary>
    /// Gets the type's name in metadata, which for a generic type ends with its arity, such as <c>List`1</c>.
    /// </summary>
    public string MetadataName { get; }

    /// <summary>
    /// Gets whether the type is a struct or an enum.
    /// </summary>
    public bool IsValueType { get; }

    /// <summary>
    /// Gets whether the type's members have been read from its assembly.
    /// </summary>
    public bool HasReadMembers => !_methods.IsDefault;

    /// <summary>
    /// Gets the type's public methods and constructors, in metadata order. Those whose
    /// signature uses a type that Silk cannot represent yet are left out (see <see cref="SignatureTypeProvider"/>).
    /// </summary>
    public ImmutableArray<MetadataMethod> Methods
    {
        get
        {
            if (_methods.IsDefault)
                _methods = Assembly.Read(ReadMethods);
            return _methods;
        }
    }

    /// <summary>
    /// Creates the symbol of a type that is not nested. <see cref="ReferenceSet.GetSymbol"/>
    /// calls this once per type.
    /// </summary>
    public static MetadataTypeSymbol Create(ReferenceSet references, ReferenceAssembly assembly, TypeDefinitionHandle handle)
        => assembly.Read(reader =>
        {
            var definition = reader.GetTypeDefinition(handle);
            var @namespace = reader.GetString(definition.Namespace);
            var name = reader.GetString(definition.Name);
            return new MetadataTypeSymbol(
                references,
                assembly,
                handle,
                @namespace,
                name,
                definition.GetGenericParameters().Count,
                IsValueTypeDefinition(reader, definition, @namespace, name));
        });

    /// <summary>
    /// Gets the method <paramref name="name"/> with exactly these parameter types, which the
    /// compiler itself needs, so every version of the target has it.
    /// </summary>
    /// <exception cref="UnreadableReferenceException">The type has no such method.</exception>
    public MetadataMethod GetRequiredMethod(string name, bool isStatic, params ReadOnlySpan<TypeSymbol> parameterTypes)
    {
        foreach (var method in Methods)
        {
            if (method.Name == name && method.IsStatic == isStatic && method.ParameterTypes.AsSpan().SequenceEqual(parameterTypes))
                return method;
        }

        throw new UnreadableReferenceException(
            Assembly.Path,
            $"'{Namespace}.{MetadataName}' has no method '{name}({string.Join(", ", parameterTypes.ToArray().Select(static type => type.Name))})'");
    }

    private ImmutableArray<MetadataMethod> ReadMethods(MetadataReader reader)
    {
        var provider = new SignatureTypeProvider(_references, Assembly);
        var methods = ImmutableArray.CreateBuilder<MetadataMethod>();
        foreach (var handle in reader.GetTypeDefinition(_handle).GetMethods())
        {
            var definition = reader.GetMethodDefinition(handle);
            if ((definition.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public)
                continue;

            var signature = definition.DecodeSignature(provider, genericContext: null);
            if (signature.Header is { IsGeneric: false, CallingConvention: SignatureCallingConvention.Default }
                && signature.ReturnType is { } returnType
                && !signature.ParameterTypes.Contains(null))
            {
                methods.Add(new MetadataMethod(
                    this,
                    reader.GetString(definition.Name),
                    isStatic: !signature.Header.IsInstance,
                    [.. signature.ParameterTypes.OfType<TypeSymbol>()],
                    returnType));
            }
        }

        return methods.DrainToImmutable();
    }

    /// <summary>
    /// Whether a type derives directly from <c>System.ValueType</c> or <c>System.Enum</c>,
    /// which only structs and enums do, apart from <c>System.Enum</c> itself.
    /// </summary>
    private static bool IsValueTypeDefinition(MetadataReader reader, TypeDefinition definition, string @namespace, string name)
        => GetBaseTypeName(reader, definition) is ("System", "ValueType" or "Enum") && (@namespace, name) != ("System", "Enum");

    /// <summary>
    /// The name of the type that <paramref name="definition"/> derives from, or empty strings
    /// if it derives from none or from a constructed generic type.
    /// </summary>
    private static (string Namespace, string Name) GetBaseTypeName(MetadataReader reader, TypeDefinition definition)
    {
        var baseType = definition.BaseType;
        if (baseType.IsNil)
            return ("", "");

        switch (baseType.Kind)
        {
            case HandleKind.TypeDefinition:
                var declared = reader.GetTypeDefinition((TypeDefinitionHandle)baseType);
                return (reader.GetString(declared.Namespace), reader.GetString(declared.Name));
            case HandleKind.TypeReference:
                var referenced = reader.GetTypeReference((TypeReferenceHandle)baseType);
                return (reader.GetString(referenced.Namespace), reader.GetString(referenced.Name));
            default:
                return ("", "");
        }
    }
}
