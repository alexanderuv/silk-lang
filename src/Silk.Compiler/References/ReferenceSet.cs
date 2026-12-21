using System.Collections.Immutable;
using System.Globalization;
using System.Reflection.Metadata;
using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.References;

/// <summary>
/// The assemblies a program is compiled against: the reference assemblies of the target
/// framework and those given in <see cref="CompilationOptions.ReferencePaths"/>. Every .NET
/// type the compiler knows comes from here, and none from the runtime it runs on.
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
        foreach (var assembly in _assemblies)
        {
            if (assembly.TryGetType(@namespace, name, out var handle))
                return GetSymbol(assembly, handle);
        }

        return null;
    }

    /// <summary>
    /// Finds the public type <paramref name="name"/> that metadata refers to in the assembly
    /// <paramref name="assemblyName"/>. When that assembly forwards the type, the result is the
    /// type it is forwarded to.
    /// </summary>
    /// <returns>
    /// The type, or <see langword="null"/> if the assembly is not referenced or does not have it.
    /// </returns>
    public MetadataTypeSymbol? FindType(string assemblyName, string @namespace, string name)
    {
        // A chain of forwarders visits each assembly at most once, unless it is a cycle.
        var next = assemblyName;
        for (var visited = 0; next is not null && visited < _assemblies.Length; visited++)
        {
            if (!_assembliesByName.TryGetValue(next, out var assembly))
                return null;

            if (assembly.TryGetType(@namespace, name, out var handle))
                return GetSymbol(assembly, handle);

            next = assembly.GetForwardingTarget(@namespace, name);
        }

        return null;
    }

    /// <summary>
    /// Finds the type that <paramref name="type"/>, a definition or reference in the metadata of
    /// <paramref name="assembly"/>, refers to.
    /// </summary>
    /// <param name="assembly">The assembly whose metadata holds the handle.</param>
    /// <param name="reader">The metadata of <paramref name="assembly"/>.</param>
    /// <param name="type">The handle, which may be nil.</param>
    /// <returns>
    /// The type, or <see langword="null"/> if the references do not have it, or the handle is
    /// nil or a constructed type.
    /// </returns>
    public MetadataTypeSymbol? ResolveType(ReferenceAssembly assembly, MetadataReader reader, EntityHandle type)
    {
        if (type.IsNil)
            return null;

        if (type.Kind == HandleKind.TypeDefinition)
            return GetSymbol(assembly, (TypeDefinitionHandle)type);

        if (type.Kind != HandleKind.TypeReference)
            return null;

        var reference = reader.GetTypeReference((TypeReferenceHandle)type);
        var name = reader.GetString(reference.Name);
        switch (reference.ResolutionScope.Kind)
        {
            case HandleKind.AssemblyReference:
                var scope = reader.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope);
                return FindType(reader.GetString(scope.Name), reader.GetString(reference.Namespace), name);
            // A reference to a nested type is in the scope of one to the type around it.
            case HandleKind.TypeReference:
                return ResolveType(assembly, reader, reference.ResolutionScope)?.FindNestedType(name);
            default:
                return null;
        }
    }

    /// <summary>
    /// Finds a public generic type <paramref name="name"/>, written without its arity, declared
    /// in <paramref name="namespace"/>, whatever number of type parameters it has.
    /// </summary>
    /// <returns>The type with the fewest type parameters, or <see langword="null"/> if there is none.</returns>
    public MetadataTypeSymbol? FindGenericType(string @namespace, string name)
    {
        for (var arity = 1; arity <= MaxArity; arity++)
        {
            if (FindType(@namespace, string.Create(CultureInfo.InvariantCulture, $"{name}`{arity}")) is { } type)
                return type;
        }

        return null;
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
