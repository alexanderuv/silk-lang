using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Emits a lowered program as a .NET assembly: it lays out the program's definitions,
/// emits each method body, writes the definitions and serializes the image.
/// </summary>
/// <param name="program">The lowered program to emit.</param>
/// <param name="moduleName">The name of the assembly and its module.</param>
/// <param name="target">The target framework the assembly references and runs on.</param>
internal sealed class Emitter(LoweredProgram program, string moduleName, TargetFramework target)
{
    /// <summary>
    /// The attributes of every emitted function. A <c>$default</c> stub shares them, so
    /// it has the accessibility of its function.
    /// </summary>
    internal const MethodAttributes FunctionAttributes = MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig;

    /// <summary>
    /// The value blob of a custom attribute without arguments: the prolog and a count of
    /// zero named arguments.
    /// </summary>
    private static readonly byte[] AttributeValueWithoutArguments = [0x01, 0x00, 0x00, 0x00];

    private readonly LoweredProgram _program = program;
    private readonly string _moduleName = moduleName;
    private readonly TargetFramework _target = target;

    /// <summary>
    /// Emits the lowered program as a .NET assembly, without writing it anywhere.
    /// </summary>
    /// <remarks>
    /// A program without a <c>Main</c> function is emitted without an entry point.
    /// </remarks>
    /// <returns>The PE image of the assembly.</returns>
    public ImmutableArray<byte> Emit()
    {
        var metadata = new MetadataBuilder();
        var references = new MetadataReferences(metadata, _target);

        // Every function is a static method of Program, followed by its $default stub
        // when it has defaults.
        var methods = new Dictionary<FunctionSymbol, EmittedMethod>();
        var stubs = new Dictionary<FunctionSymbol, EmittedMethod>();
        var programMethods = ImmutableArray.CreateBuilder<EmittedMethod>();
        foreach (var function in _program.Functions)
        {
            programMethods.Add(methods[function.Symbol] = DefineMethod(function));
            if (function.Symbol.HasDefaults)
                programMethods.Add(stubs[function.Symbol] = DefaultStub.Define(function));
        }

        var programType = new EmittedType(
            @namespace: "",
            name: "Program",
            TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            fields: [],
            programMethods.DrainToImmutable(),
            references.GetObject());
        var layout = MetadataLayout.Create([programType]);

        // Bodies refer to methods by the handles the layout gave them.
        var context = new MethodBodyContext(
            metadata,
            new MethodBodyStreamEncoder(new BlobBuilder()),
            references,
            methods.ToDictionary(static pair => pair.Key, pair => layout.GetCallTarget(pair.Value)),
            stubs.ToDictionary(static pair => pair.Key, pair => layout.GetCallTarget(pair.Value)));

        var bodyOffsets = new Dictionary<EmittedMethod, int>();
        foreach (var function in _program.Functions)
        {
            bodyOffsets[methods[function.Symbol]] = MethodBodyEmitter.EmitFunction(context, function);
            if (stubs.TryGetValue(function.Symbol, out var stub))
            {
                bodyOffsets[stub] = MethodBodyEmitter.EmitDefaultStub(context, function);
                metadata.AddCustomAttribute(
                    layout.GetHandle(stub),
                    references.GetCompilerGeneratedConstructor(),
                    metadata.GetOrAddBlob(AttributeValueWithoutArguments));
            }
        }

        layout.Write(metadata, method => bodyOffsets[method]);

        // The MVID is a placeholder until the image is serialized; it is then
        // patched with an ID derived from the image's content.
        var mvid = DefineAssemblyAndModule(metadata);

        var entryPoint = _program.MainFunction is { } main ? layout.GetHandle(methods[main.Symbol]) : default;
        return PEImageWriter.Write(metadata, context.Bodies.Builder, mvid, entryPoint);
    }

    /// <summary>
    /// Adds the Assembly and Module rows, and reserves the module version ID.
    /// </summary>
    private ReservedBlob<GuidHandle> DefineAssemblyAndModule(MetadataBuilder metadata)
    {
        metadata.AddAssembly(
            metadata.GetOrAddString(_moduleName),
            version: new Version(1, 0, 0, 0),
            culture: default,
            publicKey: default,
            flags: default,
            hashAlgorithm: AssemblyHashAlgorithm.None);

        var mvid = metadata.ReserveGuid();
        metadata.AddModule(
            generation: 0,
            metadata.GetOrAddString(_moduleName + ".dll"),
            mvid.Handle,
            encId: default,
            encBaseId: default);
        return mvid;
    }

    /// <summary>
    /// The method of <paramref name="function"/>. A parameter whose default is a constant
    /// is optional in metadata and carries that constant, so C# callers can omit it.
    /// </summary>
    private static EmittedMethod DefineMethod(BoundFunction function)
        => new(
            function.Symbol.Name,
            FunctionAttributes,
            [.. function.Parameters.Select((parameter, i) => new EmittedParameter(parameter.Name, parameter.Type, function.DefaultConstants[i]))],
            function.Symbol.ReturnType);
}
