using System.Collections.Immutable;
using System.Globalization;
using System.Reflection.Metadata;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The assemblies a program is compiled against: the reference assemblies of the target
/// framework and those given in <see cref="CompilationOptions.ReferencePaths"/>. Every .NET
/// type the compiler knows comes from here, and none from the runtime it runs on: its types are in
/// <c>System.Private.CoreLib</c>, which the output must not refer to.
/// </summary>
/// <remarks>
/// A set belongs to one compilation. It makes each type's symbol when the type is first looked
/// up and returns that same symbol from then on, whichever way the type is found.
/// </remarks>
internal sealed class ReferenceSet
{
    // The most type parameters a type of .NET itself has, Func with 16 parameters and a result.
    private const int MaxArity = 17;

    // In lookup order: the target's assemblies by file name, then the extra ones as given.
    private readonly ImmutableArray<ReferenceAssembly> _assemblies;
    private readonly Dictionary<string, ReferenceAssembly> _assembliesByName;
    private readonly Dictionary<(ReferenceAssembly Assembly, TypeDefinitionHandle Handle), MetadataTypeSymbol> _symbols = [];

    // What was looked for by name, whether or not it was found. Most names of a program are
    // looked for as a type or namespace too, and only every assembly together can say no.
    private readonly Dictionary<(string Namespace, string Name), MetadataTypeSymbol?> _foundTypes = [];
    private readonly Dictionary<(string Namespace, string Name), MetadataTypeSymbol?> _foundGenericTypes = [];
    private readonly Dictionary<string, bool> _foundNamespaces = [];

    private ReferenceSet(ImmutableArray<ReferenceAssembly> assemblies)
    {
        _assemblies = assemblies;
        _assembliesByName = assemblies.ToDictionary(static assembly => assembly.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads the assemblies a compilation with <paramref name="options"/> references. Of
    /// several with the same name, the one with the highest version is used, and of those the first.
    /// </summary>
    /// <returns>
    /// The assemblies, or <see langword="null"/> if the target's reference pack is missing or
    /// an assembly cannot be read, which is reported to <paramref name="diagnostics"/>.
    /// </returns>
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
    /// Finds the public type <paramref name="name"/> declared in <paramref name="namespace"/>
    /// by any assembly of the set. A generic type's name ends with its arity, such as <c>List`1</c>.
    /// </summary>
    /// <returns>The type, or <see langword="null"/> if no assembly declares it.</returns>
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
    /// Gets whether any assembly of the set declares a public type in <paramref name="namespace"/>,
    /// or in a namespace inside it.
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
    /// Gets the names, without arity, of the public types in <paramref name="namespace"/>, and of the namespaces in it that have one.
    /// Nothing is kept, because only an error asks.
    /// </summary>
    public IEnumerable<string> NamesIn(string @namespace) => _assemblies.SelectMany(assembly => assembly.NamesIn(@namespace));

    /// <summary>
    /// Gets the name that the namespace <paramref name="inner"/>, or the one around it, has in <paramref name="namespace"/>, or
    /// <see langword="null"/> if it is not inside it.
    /// </summary>
    public static string? FindNameIn(string @namespace, string inner)
    {
        var prefix = @namespace.Length == 0 ? "" : $"{@namespace}.";
        return inner.Length > prefix.Length && inner.StartsWith(prefix, StringComparison.Ordinal) ? inner[prefix.Length..].Split('.')[0] : null;
    }

    /// <summary>
    /// Gets whether any assembly of the set declares a type <paramref name="name"/>, written
    /// without its arity, in <paramref name="namespace"/> that is not public.
    /// </summary>
    public bool HasInternalType(string @namespace, string name) => _assemblies.Any(assembly => assembly.HasInternalType(@namespace, name));

    /// <summary>
    /// Gets whether any assembly of the set declares a type that is not public in
    /// <paramref name="namespace"/>, or in a namespace inside it.
    /// </summary>
    public bool HasInternalNamespace(string @namespace) => _assemblies.Any(assembly => assembly.HasInternalNamespace(@namespace));

    /// <summary>
    /// Finds the public type <paramref name="name"/> that metadata refers to in the assembly
    /// <paramref name="assemblyName"/>. When that assembly forwards the type, the result is the
    /// type it is forwarded to.
    /// </summary>
    /// <returns>
    /// The type, or <see langword="null"/> if the assembly is not referenced or does not have it.
    /// </returns>
    public MetadataTypeSymbol? FindType(string assemblyName, string @namespace, string name)
        => FindType(assemblyName, @namespace, name, out _);

    /// <summary>
    /// Finds a type as <see cref="FindType(string, string, string)"/> does.
    /// </summary>
    /// <param name="assemblyName">The assembly metadata refers to.</param>
    /// <param name="namespace">The namespace of the type.</param>
    /// <param name="name">The name of the type.</param>
    /// <param name="lastAssembly">The assembly the search ended in, the last one a forwarder names.</param>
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
    /// Finds the type that <paramref name="type"/>, a handle in the metadata of
    /// <paramref name="assembly"/>, refers to.
    /// </summary>
    /// <param name="assembly">The assembly whose metadata holds the handle.</param>
    /// <param name="reader">The metadata of <paramref name="assembly"/>.</param>
    /// <param name="type">The handle. For a constructed type, the result is its generic definition.</param>
    /// <param name="includesInternal">
    /// Whether the result can be a type of another assembly that is not public, which no signature of a public member has. A class
    /// can still implement a member of such an interface.
    /// </param>
    /// <returns>The type, or <see langword="null"/> if the references do not have it.</returns>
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
    /// Describes a type for which <see cref="ResolveType"/> finds nothing: its assembly is not
    /// referenced, or the referenced version of the assembly does not have it.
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

    /// <summary>
    /// Gets the definition of, or reference to, the generic type that <paramref name="type"/>
    /// constructs, or <paramref name="type"/> itself if it is not constructed.
    /// </summary>
    private static EntityHandle DefinitionOf(MetadataReader reader, EntityHandle type)
    {
        if (type.Kind == HandleKind.TypeSpecification)
        {
            // GENERICINST, CLASS or VALUETYPE, and the generic type (ECMA-335 II.23.2.12)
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
    /// Gets the reference to the outermost type around <paramref name="type"/>, and the names of
    /// the types in it that lead to <paramref name="type"/>, from the outside in. A reference to a
    /// nested type is in the scope of one to the type around it.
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
    /// Finds a public generic type <paramref name="name"/>, written without its arity, declared
    /// in <paramref name="namespace"/>, whatever number of type parameters it has.
    /// </summary>
    /// <returns>The type with the fewest type parameters, or <see langword="null"/> if there is none.</returns>
    public MetadataTypeSymbol? FindGenericType(string @namespace, string name)
    {
        if (_foundGenericTypes.TryGetValue((@namespace, name), out var type))
            return type;

        for (var arity = 1; type is null && arity <= MaxArity; arity++)
            type = FindType(@namespace, string.Create(CultureInfo.InvariantCulture, $"{name}`{arity}"));

        _foundGenericTypes.Add((@namespace, name), type);
        return type;
    }

    /// <summary>
    /// Gets the one symbol of a type, by its definition in <paramref name="assembly"/>.
    /// </summary>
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
