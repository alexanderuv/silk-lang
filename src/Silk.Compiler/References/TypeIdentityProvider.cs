using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Turns the types in the signatures of <paramref name="assembly"/> into texts that are equal
/// where the types are the same, also those that no program can use. This decides which member
/// overrides or hides another. The context is the type arguments of the type that declares the
/// member, or is empty where they are not known.
/// </summary>
/// <param name="references">The assemblies that have the types.</param>
/// <param name="assembly">The assembly whose signatures are read.</param>
/// <param name="keepsModifiers">
/// Whether the custom modifiers of a type count, as for the runtime. C# compares signatures without them.
/// </param>
internal sealed class TypeIdentityProvider(ReferenceSet references, ReferenceAssembly assembly, bool keepsModifiers = false)
    : ISignatureTypeProvider<string, ImmutableArray<string>>
{
    private readonly ReferenceSet _references = references;
    private readonly ReferenceAssembly _assembly = assembly;
    private readonly bool _keepsModifiers = keepsModifiers;

    /// <summary>
    /// Reads the type arguments of <paramref name="type"/>, which are in terms of the type that
    /// <paramref name="typeArguments"/> are the arguments of.
    /// </summary>
    /// <returns>The arguments, or none if the type is not a constructed one.</returns>
    public ImmutableArray<string> ReadTypeArguments(MetadataReader reader, EntityHandle type, ImmutableArray<string> typeArguments)
        => ReadTypeArguments(this, reader, type, typeArguments);

    /// <summary>
    /// Reads the type arguments of <paramref name="type"/>, a base type or an interface, as
    /// <paramref name="provider"/> gives them in <paramref name="context"/>.
    /// </summary>
    /// <returns>The arguments, or none if the type is not a constructed one.</returns>
    public static ImmutableArray<TType> ReadTypeArguments<TType, TContext>(
        ISignatureTypeProvider<TType, TContext> provider, MetadataReader reader, EntityHandle type, TContext context)
    {
        if (type.Kind != HandleKind.TypeSpecification)
            return [];

        // GENERICINST, CLASS or VALUETYPE, the generic type, and the arguments (ECMA-335 II.23.2.12)
        var signature = reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)type).Signature);
        if (signature.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
            throw new BadImageFormatException("A base type or an interface is constructed from a generic type.");
        _ = signature.ReadByte();
        _ = signature.ReadTypeHandle();

        var decoder = new SignatureDecoder<TType, TContext>(provider, reader, context);
        var arguments = ImmutableArray.CreateBuilder<TType>();
        for (var count = signature.ReadCompressedInteger(); count > 0; count--)
            arguments.Add(decoder.DecodeType(ref signature));
        return arguments.DrainToImmutable();
    }

    /// <inheritdoc/>
    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

    /// <inheritdoc/>
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        => IdentityOf(_references.GetSymbol(_assembly, handle));

    /// <inheritdoc/>
    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
    {
        if (_references.ResolveType(_assembly, reader, handle) is { } type)
            return IdentityOf(type);

        var missing = _references.DescribeMissing(reader, handle);
        return $"[{missing.Assembly}]{missing.Text}";
    }

    /// <inheritdoc/>
    public string GetSZArrayType(string elementType) => $"{elementType}[]";

    /// <inheritdoc/>
    public string GetArrayType(string elementType, ArrayShape shape) => string.Create(CultureInfo.InvariantCulture, $"{elementType}[{shape.Rank}]");

    /// <inheritdoc/>
    public string GetByReferenceType(string elementType) => $"{elementType}&";

    /// <inheritdoc/>
    public string GetPointerType(string elementType) => $"{elementType}*";

    /// <inheritdoc/>
    public string GetFunctionPointerType(MethodSignature<string> signature)
        => $"{signature.Header} {signature.ReturnType}({string.Join(',', signature.ParameterTypes)})";

    /// <inheritdoc/>
    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => $"{genericType}<{string.Join(',', typeArguments)}>";

    /// <inheritdoc/>
    public string GetGenericMethodParameter(ImmutableArray<string> genericContext, int index) => string.Create(CultureInfo.InvariantCulture, $"!!{index}");

    /// <inheritdoc/>
    public string GetGenericTypeParameter(ImmutableArray<string> genericContext, int index)
        => index < genericContext.Length ? genericContext[index] : string.Create(CultureInfo.InvariantCulture, $"!{index}");

    /// <inheritdoc/>
    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired)
        => _keepsModifiers ? $"{unmodifiedType} {(isRequired ? "modreq" : "modopt")}({modifier})" : unmodifiedType;

    /// <inheritdoc/>
    /// <remarks>Only a custom modifier can be a constructed type here, and C# writes none.</remarks>
    public string GetTypeFromSpecification(MetadataReader reader, ImmutableArray<string> genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        => "";

    /// <inheritdoc/>
    public string GetPinnedType(string elementType) => throw new BadImageFormatException("Only a local is pinned.");

    /// <summary>
    /// Gets the text for <paramref name="type"/>, a type in Silk code, or <see langword="null"/> if the program declares it, since it is
    /// not the type of a .NET member then, or if it has an error.
    /// </summary>
    public string? Identify(TypeSymbol type) => type.DotNetType switch
    {
        NullableTypeSymbol { UnderlyingType: var underlying } => Identify(underlying) is { } value ? GetGenericInstantiation(IdentityOf(Nullable), [value]) : null,
        ArrayTypeSymbol array => Identify(array.ElementType) is { } element ? GetSZArrayType(element) : null,
        PrimitiveTypeSymbol { HasValue: true } primitive => CoreTypes.GetMetadataName(primitive).Name,
        PrimitiveTypeSymbol => nameof(PrimitiveTypeCode.Void),
        MetadataTypeSymbol dotNet => IdentityOf(dotNet),
        _ => null,
    };

    private MetadataTypeSymbol Nullable => _references.FindType("System", "Nullable`1") ?? throw new UnreachableException("Every target has 'Nullable'.");

    /// <summary>
    /// Gets the text for <paramref name="type"/>, the same as for its short form in a signature if it has one, which is
    /// named like the type (see <see cref="GetPrimitiveType"/>).
    /// </summary>
    public static string IdentityOf(MetadataTypeSymbol type)
        => type switch
        {
            { SilkType: PrimitiveTypeSymbol } => type.MetadataName,
            { DeclaringType: { } outer } => $"{IdentityOf(outer)}+{type.MetadataName}",
            _ => $"[{type.Assembly.Name}]{type.Namespace}.{type.MetadataName}",
        };
}
