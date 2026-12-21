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
        MetadataTypeSymbol? declaringType,
        string @namespace,
        string metadataName,
        int arity)
        : base(@namespace, metadataName.Split('`')[0], arity)
    {
        _references = references;
        _handle = handle;
        Assembly = assembly;
        DeclaringType = declaringType;
        MetadataName = metadataName;
    }

    /// <summary>
    /// Gets the assembly that declares the type.
    /// </summary>
    public ReferenceAssembly Assembly { get; }

    /// <summary>
    /// Gets the type this one is nested in, or <see langword="null"/>. A nested type has the
    /// namespace of the type around it.
    /// </summary>
    public MetadataTypeSymbol? DeclaringType { get; }

    /// <summary>
    /// Gets the type's name in metadata, which for a generic type ends with its arity, such as <c>List`1</c>.
    /// </summary>
    public string MetadataName { get; }

    /// <summary>
    /// Gets the name the type has in Silk, such as <c>Int</c> for <c>System.Int32</c>.
    /// </summary>
    public string SilkName => CoreTypes.FindPrimitive(this)?.Name ?? Name;

    /// <summary>
    /// Gets whether the type is a struct or an enum.
    /// </summary>
    public bool IsValueType { get; private init; }

    /// <summary>
    /// Gets why no value of the type can be used, or <see langword="null"/> if it can.
    /// </summary>
    public MemberObstacle? Obstacle { get; private init; }

    /// <summary>
    /// Gets the obstacle of every member of the type, <see cref="MemberObstacle.UnknownFeature"/>
    /// when the type, a type around it, or its assembly requires a compiler feature that this
    /// compiler does not know, and otherwise <see langword="null"/>.
    /// </summary>
    public MemberObstacle? UnknownFeatureObstacle { get; private init; }

    /// <summary>
    /// Gets whether the type's members have been read from its assembly.
    /// </summary>
    public bool HasReadMembers => !_methods.IsDefault;

    /// <summary>
    /// Gets the type's public methods and constructors, in metadata order, including those that
    /// a program cannot use (see <see cref="MetadataMethod.Obstacle"/>).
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
    /// Gets the type this one derives from, or <see langword="null"/> if it derives from none,
    /// from a generic type, or from a type that is not referenced.
    /// </summary>
    public MetadataTypeSymbol? BaseType
        => Assembly.Read(reader => _references.ResolveType(Assembly, reader, reader.GetTypeDefinition(_handle).BaseType));

    /// <summary>
    /// Creates the symbol of a type. <see cref="ReferenceSet.GetSymbol"/> calls this once per type.
    /// </summary>
    public static MetadataTypeSymbol Create(ReferenceSet references, ReferenceAssembly assembly, TypeDefinitionHandle handle)
        => assembly.Read(reader =>
        {
            var definition = reader.GetTypeDefinition(handle);
            var declaringType = definition.IsNested ? references.GetSymbol(assembly, definition.GetDeclaringType()) : null;
            var @namespace = declaringType?.Namespace ?? reader.GetString(definition.Namespace);
            var name = reader.GetString(definition.Name);
            var arity = definition.GetGenericParameters().Count;
            var baseType = GetBaseTypeName(reader, definition);

            var attributes = definition.GetCustomAttributes();
            var unknownFeature = declaringType?.UnknownFeatureObstacle is not null
                || assembly.RequiresUnknownFeature
                || MetadataAttributes.RequiresUnknownFeature(reader, attributes)
                    ? MemberObstacle.UnknownFeature
                    : null;

            return new MetadataTypeSymbol(references, assembly, handle, declaringType, @namespace, name, arity)
            {
                // Only structs and enums derive from these, apart from System.Enum itself.
                IsValueType = baseType is ("System", "ValueType" or "Enum") && (@namespace, name) != ("System", "Enum"),
                UnknownFeatureObstacle = unknownFeature,
                Obstacle = unknownFeature ?? (@namespace, name) switch
                {
                    ("System", "Nullable`1") => MemberObstacle.NullableValues,
                    _ when MetadataAttributes.HasByRefLike(reader, attributes) => MemberObstacle.RefStructs,
                    _ when baseType is ("System", "MulticastDelegate") => MemberObstacle.Delegates,
                    _ => arity > 0 ? MemberObstacle.GenericTypes : null,
                },
            };
        });

    /// <summary>
    /// Finds the type <paramref name="name"/> declared inside this one, public or not. A
    /// generic type's name ends with its arity.
    /// </summary>
    public MetadataTypeSymbol? FindNestedType(string name) => Assembly.Read(reader =>
    {
        foreach (var handle in reader.GetTypeDefinition(_handle).GetNestedTypes())
        {
            if (reader.StringComparer.Equals(reader.GetTypeDefinition(handle).Name, name))
                return _references.GetSymbol(Assembly, handle);
        }

        return null;
    });

    /// <summary>
    /// Finds the member <paramref name="name"/> that this type declares and that
    /// <see cref="Methods"/> does not have: one that is not a method, or else a method that is
    /// not public. It is looked for only to say why the name cannot be used.
    /// </summary>
    public MetadataMember? FindOtherMember(string name) => Assembly.Read(reader =>
    {
        var definition = reader.GetTypeDefinition(_handle);
        foreach (var handle in definition.GetEvents())
        {
            var @event = reader.GetEventDefinition(handle);
            if (reader.StringComparer.Equals(@event.Name, name))
                return new MetadataMember(name, MetadataMemberKind.Event, VisibilityOf(@event.GetAccessors().Adder));
        }

        foreach (var handle in definition.GetProperties())
        {
            // A property is as visible as its more visible accessor.
            var property = reader.GetPropertyDefinition(handle);
            if (!reader.StringComparer.Equals(property.Name, name))
                continue;

            var accessors = property.GetAccessors();
            var getter = accessors.Getter.IsNil ? null : VisibilityOf(accessors.Getter);
            var setter = accessors.Setter.IsNil ? null : VisibilityOf(accessors.Setter);
            return new MetadataMember(
                name,
                MetadataMemberKind.PropertyOrField,
                setter is MetadataMember.PublicVisibility ? setter : getter ?? setter ?? "private");
        }

        foreach (var handle in definition.GetFields())
        {
            var field = reader.GetFieldDefinition(handle);
            if (reader.StringComparer.Equals(field.Name, name))
                return new MetadataMember(name, MetadataMemberKind.PropertyOrField, MetadataMember.VisibilityOf(field.Attributes));
        }

        foreach (var handle in definition.GetNestedTypes())
        {
            var nested = reader.GetTypeDefinition(handle);
            if ((nested.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.NestedPublic && reader.StringComparer.Equals(nested.Name, name))
                return new MetadataMember(name, MetadataMemberKind.NestedType, MetadataMember.PublicVisibility);
        }

        foreach (var handle in definition.GetMethods())
        {
            var method = reader.GetMethodDefinition(handle);
            if (!IsPublic(method) && !method.Attributes.HasFlag(MethodAttributes.SpecialName) && reader.StringComparer.Equals(method.Name, name))
                return new MetadataMember(name, MetadataMemberKind.Method, MetadataMember.VisibilityOf(method.Attributes));
        }

        return null;

        string VisibilityOf(MethodDefinitionHandle accessor) => MetadataMember.VisibilityOf(reader.GetMethodDefinition(accessor).Attributes);
    });

    /// <summary>
    /// Gets the method <paramref name="name"/> with exactly these parameter types, which the
    /// compiler itself needs, so every version of the target has it. It may have a
    /// <c>params</c> parameter, whose array the compiler passes.
    /// </summary>
    /// <exception cref="UnreadableReferenceException">The type has no such method.</exception>
    public MetadataMethod GetRequiredMethod(string name, bool isStatic, params ReadOnlySpan<TypeSymbol> parameterTypes)
    {
        foreach (var method in Methods)
        {
            if (method.Name == name
                && method.IsStatic == isStatic
                && (method.Obstacle is null || method.Obstacle == MemberObstacle.SeparateParamsArguments)
                && method.ParameterTypes.AsSpan().SequenceEqual(parameterTypes))
            {
                return method;
            }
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
            if (IsPublic(reader.GetMethodDefinition(handle)))
                methods.Add(MetadataMethod.Read(reader, handle, this, provider));
        }

        return methods.DrainToImmutable();
    }

    private static bool IsPublic(MethodDefinition method)
        => (method.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public;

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
