using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using ILVerify;

namespace Silk.Testing;

/// <summary>
/// Verifies emitted assemblies with ILVerify, resolving their references against the
/// reference assemblies of the runtime the tests run on, then the libraries of the tests, and
/// then the assemblies that a test references by their paths. <see cref="AssertVerifies(byte[], ImmutableArray{string})"/>
/// also checks that .NET can load their types.
/// </summary>
/// <remarks>
/// .NET runs IL without verifying it. Without this, wrong IL would fail only when the method is compiled, or misbehave silently.
/// </remarks>
internal static class IlVerifier
{
    private static readonly Lazy<string> ReferenceDirectory = new(FindReferenceDirectory);

    /// <summary>
    /// Verifies the assembly in <paramref name="assembly"/> and returns one message per
    /// verification error, each naming the method or type it was found in.
    /// </summary>
    public static IReadOnlyList<string> Verify(byte[] assembly, params ImmutableArray<string> referencePaths)
    {
        using var peReader = new PEReader(new MemoryStream(assembly));
        var metadata = peReader.GetMetadataReader();
        var name = metadata.GetString(metadata.GetAssemblyDefinition().Name);

        using var resolver = new ReferenceResolver(ReferenceDirectory.Value, referencePaths, name, peReader);
        var verifier = new Verifier(resolver, new VerifierOptions { SanityChecks = true });
        verifier.SetSystemModuleName(new AssemblyNameInfo("System.Runtime"));

        return [.. verifier.Verify(peReader).Select(result => Describe(metadata, result))];
    }

    /// <summary>
    /// Fails the test if the assembly in <paramref name="assembly"/> does not pass ILVerify, or
    /// has a type that .NET cannot load, which ILVerify does not always report.
    /// </summary>
    public static void AssertVerifies(byte[] assembly, params ImmutableArray<string> referencePaths)
    {
        var errors = Verify(assembly, referencePaths);
        Assert.True(errors.Count == 0, $"ILVerify reported errors:\n{string.Join("\n", errors)}");
        AssertTypesLoad(assembly, referencePaths);
    }

    /// <summary>
    /// Fails the test if the assembly at <paramref name="assemblyPath"/> does not pass the checks
    /// of <see cref="AssertVerifies(byte[], ImmutableArray{string})"/>.
    /// </summary>
    public static void AssertVerifies(string assemblyPath) => AssertVerifies(File.ReadAllBytes(assemblyPath));

    private static void AssertTypesLoad(byte[] assembly, ImmutableArray<string> referencePaths)
    {
        var context = new ProgramLoadContext(referencePaths);
        try
        {
            context.LoadImage(assembly).GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            Assert.Fail($"Types that .NET cannot load:\n{string.Join("\n", exception.LoaderExceptions.Select(static error => error?.Message))}");
        }
        finally
        {
            context.Unload();
        }
    }

    private static string Describe(MetadataReader metadata, VerificationResult result)
    {
        var location = !result.Method.IsNil
            ? MethodName(metadata, result.Method)
            : !result.Type.IsNil
                ? TypeName(metadata, result.Type)
                : "<module>";
        var arguments = result.ErrorArguments is { Length: > 0 } args
            ? $" ({string.Join(", ", args.Select(arg => $"{arg.Name}: {Format(arg.Value)}"))})"
            : "";
        return $"{location}: [{result.Code}] {result.Message}{arguments}";
    }

    private static string? Format(object? value) => value switch
    {
        int offset => $"0x{offset:X4}",
        _ => value?.ToString(),
    };

    private static string MethodName(MetadataReader metadata, MethodDefinitionHandle handle)
    {
        var method = metadata.GetMethodDefinition(handle);
        return $"{TypeName(metadata, method.GetDeclaringType())}.{metadata.GetString(method.Name)}";
    }

    private static string TypeName(MetadataReader metadata, TypeDefinitionHandle handle)
    {
        var type = metadata.GetTypeDefinition(handle);
        var ns = metadata.GetString(type.Namespace);
        var name = metadata.GetString(type.Name);
        return ns.Length == 0 ? name : $"{ns}.{name}";
    }

    /// <summary>
    /// Finds the <c>Microsoft.NETCore.App.Ref</c> pack of the running .NET installation for
    /// the running runtime's major and minor version, preferring its exact version.
    /// </summary>
    private static string FindReferenceDirectory()
    {
        // <dotnet root>/shared/Microsoft.NETCore.App/<version>/
        var runtimeDirectory = RuntimeEnvironment.GetRuntimeDirectory();
        var dotnetRoot = Path.GetFullPath(Path.Combine(runtimeDirectory, "..", "..", ".."));
        var packs = Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref");
        var runtime = Environment.Version;
        var tfm = $"net{runtime.Major}.{runtime.Minor}";

        var candidates = Directory.Exists(packs)
            ? Directory.GetDirectories(packs)
                .Select(dir => (Dir: dir, Version: Version.TryParse(Path.GetFileName(dir).Split('-')[0], out var v) ? v : null))
                .Where(c => c.Version is { } v && v.Major == runtime.Major && v.Minor == runtime.Minor)
                .Select(c => (Ref: Path.Combine(c.Dir, "ref", tfm), Version: c.Version))
                .Where(c => Directory.Exists(c.Ref))
                .OrderByDescending(c => c.Version == runtime)
                .ThenByDescending(c => c.Version)
                .ToList()
            : [];

        return candidates.Count > 0
            ? candidates[0].Ref
            : throw new DirectoryNotFoundException(
                $"No {tfm} reference assemblies found under '{packs}'; ILVerify needs them to resolve references.");
    }

    /// <summary>
    /// Resolves the verified assembly to itself and every other assembly to the reference pack
    /// or, if it is not there, to the folder of the running tests or one of the given paths.
    /// </summary>
    /// <remarks>
    /// ILVerify identifies a module by its <see cref="PEReader"/>, so each name resolves to the
    /// same reader for the life of the resolver; otherwise one assembly would load as two
    /// modules with distinct, incompatible types.
    /// </remarks>
    private sealed class ReferenceResolver(string referenceDirectory, ImmutableArray<string> referencePaths, string selfName, PEReader self) : IResolver, IDisposable
    {
        private static readonly ConcurrentDictionary<string, byte[]?> Images = new(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, PEReader?> _readers = new(StringComparer.OrdinalIgnoreCase);

        public PEReader? ResolveAssembly(AssemblyNameInfo assemblyName)
        {
            if (string.Equals(assemblyName.Name, selfName, StringComparison.OrdinalIgnoreCase))
                return self;

            if (_readers.TryGetValue(assemblyName.Name, out var reader))
                return reader;

            var image = ReadImage(referenceDirectory, assemblyName) ?? ReadImage(AppContext.BaseDirectory, assemblyName) ?? ReadReferencedImage(assemblyName);
            reader = image is null ? null : new PEReader(new MemoryStream(image));
            _readers.Add(assemblyName.Name, reader);
            return reader;
        }

        private static byte[]? ReadImage(string directory, AssemblyNameInfo assemblyName)
            => Images.GetOrAdd(Path.Combine(directory, $"{assemblyName.Name}.dll"), static path => File.Exists(path) ? File.ReadAllBytes(path) : null);

        private byte[]? ReadReferencedImage(AssemblyNameInfo assemblyName)
            => referencePaths.FirstOrDefault(path => string.Equals(Path.GetFileNameWithoutExtension(path), assemblyName.Name, StringComparison.OrdinalIgnoreCase)) is { } path
                ? File.ReadAllBytes(path)
                : null;

        public PEReader? ResolveModule(AssemblyNameInfo referencingAssembly, string fileName) => null;

        public void Dispose()
        {
            foreach (var reader in _readers.Values)
                reader?.Dispose();
        }
    }
}
