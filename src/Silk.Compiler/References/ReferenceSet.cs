using System.Collections.Immutable;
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
        var roots = options.DotNetRoots.IsDefault ? ReferencePack.GetInstalledRoots() : options.DotNetRoots;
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
                diagnostics.Report(DiagnosticDescriptors.Binder.UnreadableReference, default, exception.Path, exception.Reason);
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
    /// Gets the one symbol of a type that is not nested, by its definition in <paramref name="assembly"/>.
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
