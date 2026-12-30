using System.Collections.Immutable;
using System.Globalization;
using System.Reflection.Metadata;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The assemblies that a program is compiled against. Every .NET type that the compiler knows comes from here, and none
/// from the runtime it runs on, whose types are in an assembly that the output must not refer to.
/// </summary>
internal sealed class ReferenceSet
{
    // That of Func with 16 parameters and a result, the most type parameters that a type of .NET itself has.
    private const int MaxArity = 17;

    // In lookup order: those of the target by file name, then the extra ones as given.
    private readonly ImmutableArray<ReferenceAssembly> _assemblies;
    private readonly Dictionary<string, ReferenceAssembly> _assembliesByName;
    private readonly Dictionary<(ReferenceAssembly Assembly, TypeDefinitionHandle Handle), MetadataTypeSymbol> _symbols = [];

    // What was looked for by name, found or not. Most names of a program are looked for as a type or namespace too, and
    // only all assemblies together can say no.
    private readonly Dictionary<(string Namespace, string Name), MetadataTypeSymbol?> _foundTypes = [];
    private readonly Dictionary<(string Namespace, string Name), MetadataTypeSymbol?> _foundGenericTypes = [];
    private readonly Dictionary<string, bool> _foundNamespaces = [];

    private ReferenceSet(ImmutableArray<ReferenceAssembly> assemblies)
    {
        _assemblies = assemblies;
        _assembliesByName = assemblies.ToDictionary(static assembly => assembly.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads the assemblies, or reports why it cannot and returns <see langword="null"/>. Of several with the same
    /// name, the one with the highest version is used, and of those the first.
    /// </summary>
    public static ReferenceSet? Load(CompilationOptions options, DiagnosticBag diagnostics)
    {
        var target = options.TargetFramework;
        var roots = options.DotNetRoots.IsDefault ? ReferencePack.GetInstalledRoots(Environment.GetEnvironmentVariable("DOTNET_ROOT")) : options.DotNetRoots;
        var frameworkPaths = ReferencePack.FindAssemblies(target, roots);
        if (frameworkPaths.IsEmpty)
        {
            var searched = string.Join(", ", roots.Select(root => ReferencePack.GetFolder(root, target)));
            diagnostics.Report(DiagnosticDescriptors.Binder.ReferenceAssembliesNotFound, default, target.Version.Major, searched);
            return null;
        }

        var assemblies = new OrderedDictionary<string, ReferenceAssembly>(StringComparer.OrdinalIgnoreCase);
        var allRead = true;
        foreach (var path in frameworkPaths.Concat(options.ReferencePaths))
        {
            try
            {
                var assembly = ReferenceAssembly.Load(path);
                if (!assemblies.TryAdd(assembly.Name, assembly) && assembly.Identity.Version > assemblies[assembly.Name].Identity.Version)
                    assemblies[assembly.Name] = assembly;
            }
            catch (UnreadableReferenceException exception)
            {
                exception.ReportTo(diagnostics);
                allRead = false;
            }
        }

        return allRead ? new ReferenceSet([.. assemblies.Values]) : null;
    }

    /// <summary>
    /// Finds a public type. The name of a generic one ends with its arity, such as <c>List`1</c>.
    /// </summary>
    public MetadataTypeSymbol? FindType(string @namespace, string name)
    {
        if (_foundTypes.TryGetValue((@namespace, name), out var type))
            return type;

        foreach (var assembly in _assemblies)
        {
            if (assembly.TryGetType(@namespace, name, out var handle))
            {
                type = GetSymbol(assembly, handle);
                break;
            }
        }

        _foundTypes.Add((@namespace, name), type);
        return type;
    }

    /// <summary>
    /// Gets whether any assembly declares a public type in the namespace, or in one inside it.
    /// </summary>
    public bool HasNamespace(string @namespace)
    {
        if (!_foundNamespaces.TryGetValue(@namespace, out var exists))
        {
            exists = _assemblies.Any(assembly => assembly.HasNamespace(@namespace));
            _foundNamespaces.Add(@namespace, exists);
        }

        return exists;
    }

    /// <summary>
    /// Gets the names, without arity, of the public types in the namespace, and of the namespaces in it that have one.
    /// Nothing is kept, because only an error asks.
    /// </summary>
    public IEnumerable<string> NamesIn(string @namespace) => _assemblies.SelectMany(assembly => assembly.NamesIn(@namespace));

    /// <summary>
    /// Gets the first part of the name of <paramref name="inner"/> after <paramref name="namespace"/>, if it is inside
    /// it: <c>IO</c> for <c>System.IO.Pipes</c> in <c>System</c>.
    /// </summary>
    public static string? FindNameIn(string @namespace, string inner)
    {
        var prefix = @namespace.Length == 0 ? "" : $"{@namespace}.";
        return inner.Length > prefix.Length && inner.StartsWith(prefix, StringComparison.Ordinal) ? inner[prefix.Length..].Split('.')[0] : null;
    }

    /// <summary>
    /// Gets whether any assembly declares a type that is not public with the name, which is without arity.
    /// </summary>
    public bool HasInternalType(string @namespace, string name) => _assemblies.Any(assembly => assembly.HasInternalType(@namespace, name));

    /// <summary>
    /// Gets whether any assembly declares a type that is not public in the namespace, or in one inside it.
    /// </summary>
    public bool HasInternalNamespace(string @namespace) => _assemblies.Any(assembly => assembly.HasInternalNamespace(@namespace));

    /// <summary>
    /// Finds the public type that metadata refers to in the assembly, or the one that the assembly forwards it to.
    /// </summary>
    public MetadataTypeSymbol? FindType(string assemblyName, string @namespace, string name)
        => FindType(assemblyName, @namespace, name, out _);

    /// <param name="lastAssembly">The assembly that the search ended in, the last one that a forwarder names.</param>
    private MetadataTypeSymbol? FindType(string assemblyName, string @namespace, string name, out string lastAssembly)
    {
        lastAssembly = assemblyName;

        // A chain of forwarders visits each assembly at most once, unless it is a cycle.
        for (var visited = 0; visited < _assemblies.Length; visited++)
        {
            if (!_assembliesByName.TryGetValue(lastAssembly, out var assembly))
                return null;

            if (assembly.TryGetType(@namespace, name, out var handle))
                return GetSymbol(assembly, handle);

            if (assembly.GetForwardingTarget(@namespace, name) is not { } next)
                return null;

            lastAssembly = next;
        }

        return null;
    }

    /// <summary>
    /// Finds the type that a handle in the metadata of an assembly refers to. For a constructed type, it is the generic
    /// definition.
    /// </summary>
    /// <param name="includesInternal">
    /// Whether the result can be a type of another assembly that is not public. No signature of a public member has
    /// one, but a class can implement a member of such an interface.
    /// </param>
    public MetadataTypeSymbol? ResolveType(ReferenceAssembly assembly, MetadataReader reader, EntityHandle type, bool includesInternal = false)
    {
        type = DefinitionOf(reader, type);
        if (type.Kind == HandleKind.TypeDefinition)
            return GetSymbol(assembly, (TypeDefinitionHandle)type);

        var (outermost, nestedNames) = Unnest(reader, (TypeReferenceHandle)type);
        if (outermost.ResolutionScope.Kind != HandleKind.AssemblyReference)
            return null;

        var scope = reader.GetAssemblyReference((AssemblyReferenceHandle)outermost.ResolutionScope);
        var (@namespace, outermostName) = (reader.GetString(outermost.Namespace), reader.GetString(outermost.Name));
        var symbol = FindType(reader.GetString(scope.Name), @namespace, outermostName, out var lastAssembly);
        if (symbol is null && includesInternal
            && _assembliesByName.TryGetValue(lastAssembly, out var declaring) && declaring.TryGetInternalType(@namespace, outermostName, out var handle))
        {
            symbol = GetSymbol(declaring, handle);
        }

        foreach (var name in nestedNames)
            symbol = symbol?.FindNestedType(name);
        return symbol;
    }

    /// <summary>
    /// Describes a type for which <see cref="ResolveType"/> finds nothing: its assembly is not referenced, or the
    /// referenced version does not have it.
    /// </summary>
    public MemberObstacle DescribeMissing(MetadataReader reader, EntityHandle type)
    {
        var (outermost, nestedNames) = Unnest(reader, (TypeReferenceHandle)DefinitionOf(reader, type));

        // A type of another module of the same assembly has no assembly of its own.
        if (outermost.ResolutionScope.Kind != HandleKind.AssemblyReference)
            return MemberObstacle.UnknownFeature;

        var (@namespace, name) = (reader.GetString(outermost.Namespace), reader.GetString(outermost.Name));
        var scope = reader.GetAssemblyReference((AssemblyReferenceHandle)outermost.ResolutionScope);
        _ = FindType(reader.GetString(scope.Name), @namespace, name, out var assembly);

        var fullName = string.Join('.', ((IEnumerable<string>)[@namespace, name, .. nestedNames])
            .Where(static part => part.Length > 0)
            .Select(MetadataTypeSymbol.WithoutArity));
        return _assembliesByName.ContainsKey(assembly)
            ? MemberObstacle.MissingFromReference(fullName, assembly)
            : MemberObstacle.MissingReference(fullName, assembly);
    }

    /// <summary>Gets the handle of the generic type that a type constructs, or its own if it constructs none.</summary>
    private static EntityHandle DefinitionOf(MetadataReader reader, EntityHandle type)
    {
        if (type.Kind == HandleKind.TypeSpecification)
        {
            // GENERICINST, CLASS or VALUETYPE, and the generic type
            var signature = reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)type).Signature);
            if (signature.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
                throw new BadImageFormatException("A base type is constructed from a generic type.");

            _ = signature.ReadByte();
            type = signature.ReadTypeHandle();
        }

        return type.Kind is HandleKind.TypeDefinition or HandleKind.TypeReference && !type.IsNil
            ? type
            : throw new BadImageFormatException("A type is a definition or a reference.");
    }

    /// <summary>
    /// Gets the reference to the outermost type around a type, and the names of the nested types that lead from it to
    /// the type, from the outside in.
    /// </summary>
    private static (TypeReference Outermost, Stack<string> NestedNames) Unnest(MetadataReader reader, TypeReferenceHandle type)
    {
        var reference = reader.GetTypeReference(type);
        var nestedNames = new Stack<string>();
        while (reference.ResolutionScope.Kind == HandleKind.TypeReference)
        {
            nestedNames.Push(reader.GetString(reference.Name));
            if (nestedNames.Count > reader.TypeReferences.Count)
                throw new BadImageFormatException("A type is nested in itself.");
            reference = reader.GetTypeReference((TypeReferenceHandle)reference.ResolutionScope);
        }

        return (reference, nestedNames);
    }

    /// <summary>
    /// Finds the public generic type with the name, which is without arity, that has the fewest type parameters.
    /// </summary>
    public MetadataTypeSymbol? FindGenericType(string @namespace, string name)
    {
        if (_foundGenericTypes.TryGetValue((@namespace, name), out var type))
            return type;

        for (var arity = 1; type is null && arity <= MaxArity; arity++)
            type = FindType(@namespace, string.Create(CultureInfo.InvariantCulture, $"{name}`{arity}"));

        _foundGenericTypes.Add((@namespace, name), type);
        return type;
    }

    /// <summary>Gets the symbol of a type, always the same one, whichever way the type is found.</summary>
    public MetadataTypeSymbol GetSymbol(ReferenceAssembly assembly, TypeDefinitionHandle handle)
    {
        if (!_symbols.TryGetValue((assembly, handle), out var symbol))
        {
            symbol = MetadataTypeSymbol.Create(this, assembly, handle);
            _symbols.Add((assembly, handle), symbol);
        }

        return symbol;
    }
}
