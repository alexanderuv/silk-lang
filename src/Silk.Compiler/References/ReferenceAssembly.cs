using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Silk.Compiler.References;

/// <summary>
/// The metadata of one assembly that a program is compiled against, with its public types indexed by name. It is copied
/// into memory, so the file is closed at once, and only <see cref="ReadBody"/> opens it again.
/// </summary>
internal sealed class ReferenceAssembly
{
    private const string NotAnAssembly = "it is not a valid .NET assembly";

    // Owns the memory _reader reads, so it must live as long as this object.
    private readonly PEReader _image;
    private readonly MetadataReader _reader;

    // The public types declared here, and those forwarded to another assembly with its name. Nested types are in
    // neither.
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

    public string Path { get; }

    public AssemblyIdentity Identity { get; }

    /// <summary>Gets the simple name of the assembly, such as <c>System.Runtime</c>.</summary>
    public string Name => Identity.Name;

    /// <summary>
    /// Gets whether the assembly says that everything in it requires a compiler feature that this compiler does not
    /// know.
    /// </summary>
    public bool RequiresUnknownFeature { get; }

    /// <summary>
    /// Gets whether Silk emitted the assembly, so that it marks every member of a struct that does not change it.
    /// </summary>
    public bool IsSilk { get; }

    /// <summary>Gets what a program that uses anything in the assembly is told.</summary>
    public ImmutableArray<UsageNotice> UsageNotices { get; }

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
    /// Finds a public type that this assembly itself declares, not one that it forwards. The name of a generic type
    /// ends with its arity, such as <c>List`1</c>.
    /// </summary>
    public bool TryGetType(string @namespace, string name, out TypeDefinitionHandle type)
        => _types.TryGetValue((@namespace, name), out type);

    /// <summary>
    /// Finds a type that is not public, so that no program can use it, by a name as in <see cref="TryGetType"/>.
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
    /// Gets whether this assembly declares a public type in the namespace, or in one inside it.
    /// </summary>
    public bool HasNamespace(string @namespace) => _namespaces.Contains(@namespace);

    /// <summary>
    /// Gets the names, without arity, of the public types in the namespace, and of the namespaces in it that have one.
    /// </summary>
    public IEnumerable<string> NamesIn(string @namespace)
        => _types.Keys.Where(type => type.Namespace == @namespace).Select(static type => MetadataTypeSymbol.WithoutArity(type.Name))
            .Concat(_namespaces.Select(inner => ReferenceSet.FindNameIn(@namespace, inner)).OfType<string>());

    /// <summary>
    /// Gets whether this assembly declares a type that is not public with the name, which is without arity. Only an
    /// error asks, to say why the name cannot be used.
    /// </summary>
    public bool HasInternalType(string @namespace, string name) => Read(reader => InternalTypes(reader)
        .Any(type => reader.StringComparer.Equals(type.Namespace, @namespace)
            && MetadataTypeSymbol.WithoutArity(reader.GetString(type.Name)) == name));

    /// <summary>
    /// Gets whether this assembly declares a type that is not public in the namespace, or in one inside it. Only an
    /// error asks, to say why a name cannot be used.
    /// </summary>
    public bool HasInternalNamespace(string @namespace) => Read(reader => InternalTypes(reader)
        .Any(type => reader.StringComparer.Equals(type.Namespace, @namespace)
            || reader.StringComparer.StartsWith(type.Namespace, $"{@namespace}.")));

    private static IEnumerable<TypeDefinition> InternalTypes(MetadataReader reader) => reader.TypeDefinitions
        .Select(reader.GetTypeDefinition)
        .Where(static type => (type.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.NotPublic);

    /// <summary>Gets the name of the assembly that this one forwards the type to, if it does.</summary>
    public string? GetForwardingTarget(string @namespace, string name)
        => _forwarders.GetValueOrDefault((@namespace, name));

    /// <summary>
    /// Returns what <paramref name="read"/> reads from the metadata. All reading goes through here, so that malformed
    /// metadata is reported with the path of this assembly.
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

    /// <summary>Reads the instructions of a method from the file, or none if it has no body.</summary>
    /// <exception cref="UnreadableReferenceException">
    /// The file can no longer be read, or the body is malformed.
    /// </exception>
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

    // The metadata reader adds up some sizes without checking them first, so invalid content can make them overflow.
    private static bool IsMalformedMetadata(Exception exception) => exception is BadImageFormatException or OverflowException;

    /// <summary>Indexes the types of a namespace and of those inside it.</summary>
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
