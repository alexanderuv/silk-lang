using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Silk.Compiler.References;

/// <summary>
/// The metadata of one assembly a program is compiled against, with its public types indexed
/// by name. It is read as data and never loaded for execution.
/// </summary>
/// <remarks>
/// The metadata is copied into memory, so the file is closed again at once. The code of a method is
/// rarely needed, and is read from the file again (see <see cref="ReadBody"/>).
/// </remarks>
internal sealed class ReferenceAssembly
{
    /// <summary>
    /// What an error says about a file whose content is not that of a .NET assembly.
    /// </summary>
    private const string NotAnAssembly = "it is not a valid .NET assembly";

    // Owns the memory _reader reads, so it must live as long as this object.
    private readonly PEReader _image;
    private readonly MetadataReader _reader;

    // The public types declared here, and those forwarded to another assembly with its name.
    // Nested types are in neither.
    private readonly Dictionary<(string Namespace, string Name), TypeDefinitionHandle> _types = [];
    private readonly Dictionary<(string Namespace, string Name), string> _forwarders = [];

    // The namespaces that have one of _types in them or in a namespace inside them.
    private readonly HashSet<string> _namespaces = [];

    private ReferenceAssembly(string path, PEReader image)
    {
        Path = path;
        _image = image;
        _reader = image.GetMetadataReader();
        Identity = AssemblyIdentity.Read(_reader);
        var (assemblyAttributes, moduleAttributes) = (_reader.GetAssemblyDefinition().GetCustomAttributes(), _reader.GetCustomAttributes(EntityHandle.ModuleDefinition));
        RequiresUnknownFeature = MetadataAttributes.RequiresUnknownFeature(_reader, assemblyAttributes)
            || MetadataAttributes.RequiresUnknownFeature(_reader, moduleAttributes);
        UsageNotices = [.. MetadataAttributes.ReadUsageNotices(_reader, assemblyAttributes), .. MetadataAttributes.ReadUsageNotices(_reader, moduleAttributes)];
        IsSilk = MetadataAttributes.HasSilkVersion(_reader, assemblyAttributes);
        IndexNamespace(_reader.GetNamespaceDefinitionRoot(), "");
    }

    /// <summary>
    /// Gets the path the assembly was read from.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets the name, version, culture and public key token of the assembly.
    /// </summary>
    public AssemblyIdentity Identity { get; }

    /// <summary>
    /// Gets the simple name of the assembly, such as <c>System.Runtime</c>.
    /// </summary>
    public string Name => Identity.Name;

    /// <summary>
    /// Gets whether the assembly says that using anything in it requires a compiler feature
    /// that this compiler does not know.
    /// </summary>
    public bool RequiresUnknownFeature { get; }

    /// <summary>
    /// Gets whether Silk emitted the assembly, so that it marks every member of a struct that does
    /// not change it.
    /// </summary>
    public bool IsSilk { get; }

    /// <summary>
    /// Gets what a program that uses anything in the assembly is told.
    /// </summary>
    public ImmutableArray<UsageNotice> UsageNotices { get; }

    /// <summary>
    /// Reads the assembly at <paramref name="path"/> and indexes its types.
    /// </summary>
    /// <exception cref="UnreadableReferenceException">There is no such file, or it is not a .NET assembly.</exception>
    public static ReferenceAssembly Load(string path)
    {
        if (Directory.Exists(path))
            throw new UnreadableReferenceException(path, "it is a folder, not a file");
        if (!File.Exists(path))
            throw new UnreadableReferenceException(path, "the file does not exist");

        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > int.MaxValue)
                throw new UnreadableReferenceException(path, "it is larger than 2 GB");

            var image = new PEReader(stream, PEStreamOptions.LeaveOpen | PEStreamOptions.PrefetchMetadata);
            return image.HasMetadata && image.GetMetadataReader().IsAssembly
                ? new ReferenceAssembly(path, image)
                : throw new UnreadableReferenceException(path, NotAnAssembly);
        }
        catch (Exception exception) when (IsMalformedMetadata(exception))
        {
            throw new UnreadableReferenceException(path, NotAnAssembly, exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new UnreadableReferenceException(path, exception.Message, exception);
        }
    }

    /// <summary>
    /// Finds the public type that this assembly declares as <paramref name="name"/> in
    /// <paramref name="namespace"/>. A generic type's name ends with its arity, such as <c>List`1</c>.
    /// </summary>
    /// <returns><see langword="true"/> if the assembly declares the type itself; a forwarded type is not found.</returns>
    public bool TryGetType(string @namespace, string name, out TypeDefinitionHandle type)
        => _types.TryGetValue((@namespace, name), out type);

    /// <summary>
    /// Finds the type that is not public and that this assembly declares as <paramref name="name"/> in
    /// <paramref name="namespace"/>, as <see cref="TryGetType"/> does a public one. No program can use it.
    /// </summary>
    public bool TryGetInternalType(string @namespace, string name, out TypeDefinitionHandle type)
    {
        type = Read(reader => reader.TypeDefinitions.FirstOrDefault(handle => reader.GetTypeDefinition(handle) is var definition
            && (definition.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.NotPublic
            && reader.StringComparer.Equals(definition.Name, name)
            && reader.StringComparer.Equals(definition.Namespace, @namespace)));
        return !type.IsNil;
    }

    /// <summary>
    /// Gets whether this assembly declares a public type in <paramref name="namespace"/>, or in
    /// a namespace inside it.
    /// </summary>
    public bool HasNamespace(string @namespace) => _namespaces.Contains(@namespace);

    /// <summary>
    /// Gets the names, without arity, of the public types that this assembly declares in <paramref name="namespace"/>, and of the
    /// namespaces in it that have one.
    /// </summary>
    public IEnumerable<string> NamesIn(string @namespace)
        => _types.Keys.Where(type => type.Namespace == @namespace).Select(static type => MetadataTypeSymbol.WithoutArity(type.Name))
            .Concat(_namespaces.Select(inner => ReferenceSet.FindNameIn(@namespace, inner)).OfType<string>());

    /// <summary>
    /// Gets whether this assembly declares a type <paramref name="name"/>, written without its
    /// arity, in <paramref name="namespace"/> that is not public. It is looked for only to say
    /// why the name cannot be used.
    /// </summary>
    public bool HasInternalType(string @namespace, string name) => Read(reader => InternalTypes(reader)
        .Any(type => reader.StringComparer.Equals(type.Namespace, @namespace)
            && MetadataTypeSymbol.WithoutArity(reader.GetString(type.Name)) == name));

    /// <summary>
    /// Gets whether this assembly declares a type that is not public in <paramref name="namespace"/>,
    /// or in a namespace inside it. It is looked for only to say why a name cannot be used.
    /// </summary>
    public bool HasInternalNamespace(string @namespace) => Read(reader => InternalTypes(reader)
        .Any(type => reader.StringComparer.Equals(type.Namespace, @namespace)
            || reader.StringComparer.StartsWith(type.Namespace, $"{@namespace}.")));

    private static IEnumerable<TypeDefinition> InternalTypes(MetadataReader reader) => reader.TypeDefinitions
        .Select(reader.GetTypeDefinition)
        .Where(static type => (type.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.NotPublic);

    /// <summary>
    /// Gets the name of the assembly that this one forwards the type to, or
    /// <see langword="null"/> if it does not forward it.
    /// </summary>
    public string? GetForwardingTarget(string @namespace, string name)
        => _forwarders.GetValueOrDefault((@namespace, name));

    /// <summary>
    /// Returns what <paramref name="read"/> reads from the assembly's metadata. All reading
    /// goes through here, so malformed metadata is reported with the path of this assembly.
    /// </summary>
    /// <exception cref="UnreadableReferenceException">The metadata read is malformed.</exception>
    public T Read<T>(Func<MetadataReader, T> read)
    {
        try
        {
            return read(_reader);
        }
        catch (Exception exception) when (IsMalformedMetadata(exception))
        {
            throw new UnreadableReferenceException(Path, NotAnAssembly, exception);
        }
        finally
        {
            GC.KeepAlive(_image);
        }
    }

    /// <summary>
    /// Reads the instructions of <paramref name="method"/>, one of this assembly, from its file.
    /// </summary>
    /// <returns>The instructions, or none if the method has no body.</returns>
    /// <exception cref="UnreadableReferenceException">The file can no longer be read, or the body is malformed.</exception>
    public byte[] ReadBody(MethodDefinitionHandle method)
    {
        var address = Read(reader => reader.GetMethodDefinition(method).RelativeVirtualAddress);
        if (address == 0)
            return [];

        try
        {
            using var image = new PEReader(File.OpenRead(Path));
            return image.GetMethodBody(address).GetILBytes() ?? [];
        }
        catch (Exception exception) when (IsMalformedMetadata(exception))
        {
            throw new UnreadableReferenceException(Path, NotAnAssembly, exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new UnreadableReferenceException(Path, exception.Message, exception);
        }
    }

    /// <summary>
    /// Whether <paramref name="exception"/> is one the metadata reader throws for content that
    /// is not valid; it adds up some sizes without checking them first.
    /// </summary>
    private static bool IsMalformedMetadata(Exception exception) => exception is BadImageFormatException or OverflowException;

    /// <summary>
    /// Indexes the types of a namespace and of those inside it.
    /// </summary>
    /// <returns>Whether any of the types is public.</returns>
    private bool IndexNamespace(NamespaceDefinition definition, string name)
    {
        var hasPublicType = false;
        foreach (var handle in definition.TypeDefinitions)
        {
            var type = _reader.GetTypeDefinition(handle);
            if ((type.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public)
            {
                _types.TryAdd((name, _reader.GetString(type.Name)), handle);
                hasPublicType = true;
            }
        }

        // An exported type is forwarded, declared in another module, or nested in one of those.
        foreach (var handle in definition.ExportedTypes)
        {
            var type = _reader.GetExportedType(handle);
            if (type.Implementation.Kind == HandleKind.AssemblyReference)
            {
                var target = _reader.GetAssemblyReference((AssemblyReferenceHandle)type.Implementation);
                _forwarders.TryAdd((name, _reader.GetString(type.Name)), _reader.GetString(target.Name));
            }
        }

        foreach (var handle in definition.NamespaceDefinitions)
            hasPublicType |= IndexNamespace(_reader.GetNamespaceDefinition(handle), _reader.GetString(handle));

        if (hasPublicType)
            _namespaces.Add(name);
        return hasPublicType;
    }
}
