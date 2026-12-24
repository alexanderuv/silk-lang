using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Emits a lowered program as a .NET assembly: it lays out the program's definitions,
/// emits each method body, writes the definitions and serializes the image.
/// </summary>
/// <param name="program">The lowered program to emit.</param>
/// <param name="moduleName">The name of the assembly and its module.</param>
/// <param name="core">The .NET types the assembly refers to, from the target's reference assemblies.</param>
internal sealed class Emitter(LoweredProgram program, string moduleName, CoreTypes core)
{
    /// <summary>
    /// The attributes of every emitted function and method, beside its accessibility.
    /// </summary>
    private const MethodAttributes FunctionAttributes = MethodAttributes.HideBySig;

    /// <summary>
    /// The version of what the metadata of the assembly means, which says that it is one of Silk.
    /// </summary>
    private const string MetadataVersion = "1";

    /// <summary>
    /// The value blob of a custom attribute without arguments: the prolog and a count of
    /// zero named arguments.
    /// </summary>
    private static readonly byte[] AttributeValueWithoutArguments = [0x01, 0x00, 0x00, 0x00];

    private readonly LoweredProgram _program = BranchHoister.Rewrite(program);
    private readonly string _moduleName = moduleName;
    private readonly CoreTypes _core = core;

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
        var references = new MetadataReferences(metadata, _core);

        // Every function is a static method of Program, and every method of a class or struct one
        // of its type, followed by its $default stub when it declares defaults. The accessors that the
        // program writes are defined with their properties.
        var methods = new Dictionary<FunctionSymbol, EmittedMethod>();
        var stubs = new Dictionary<FunctionSymbol, EmittedMethod>();
        var functions = _program.Functions.ToDictionary(static function => function.Symbol);
        var functionsByType = _program.Functions
            .Where(static function => function.Symbol is not AccessorSymbol)
            .ToLookup(static function => function.Symbol.EnclosingType);

        // Every class derives from it, so its assembly is the first that the module refers to.
        _ = references.GetObject();
        var topLevel = new EmittedProgram(_program, DefineMethods(declaringType: null));
        ImmutableArray<EmittedDeclaredType> types =
        [
            .. _program.Types.Select(type => EmittedDeclaredType.Create(type, DefineMethods(type.Symbol), references)),
        ];
        foreach (var (accessor, method) in topLevel.Properties.GetCustomAccessors().Concat(types.SelectMany(static type => type.GetCustomAccessors())))
            methods.Add(accessor, method);
        var layout = MetadataLayout.Create([topLevel.Type, .. types.Select(static type => type.Type)]);

        // Signatures and bodies refer to types and methods by the handles the layout gave them.
        var typeHandles = types.ToDictionary(static type => type.Symbol, type => layout.GetHandle(type.Type));
        foreach (var (type, handle) in typeHandles)
            references.AddDefinition(type, handle);
        var context = new MethodBodyContext(
            metadata,
            new MethodBodyStreamEncoder(new BlobBuilder()),
            references,
            methods
                .Select(pair => KeyValuePair.Create(pair.Key, layout.GetCallTarget(pair.Value)))
                .Concat(topLevel.Properties.GetCallTargets(layout))
                .Concat(types.SelectMany(type => type.GetCallTargets(layout)))
                .ToDictionary(),
            stubs
                .Select(pair => KeyValuePair.Create(pair.Key, layout.GetCallTarget(pair.Value)))
                .Concat(types.SelectMany(type => type.GetDefaultStubTargets(layout)))
                .ToDictionary(),
            topLevel.Properties.GetBackingFields(layout).Concat(types.SelectMany(type => type.GetBackingFields(layout))).ToDictionary());

        var bodyOffsets = new Dictionary<EmittedMethod, int>();
        foreach (var function in _program.Functions)
        {
            var method = methods[function.Symbol];
            bodyOffsets[method] = MethodBodyEmitter.EmitFunction(context, function);
            if (function.Symbol is MethodSymbol { IsGenerated: true })
                MarkAsGenerated(layout.GetHandle(method));
            if (stubs.TryGetValue(function.Symbol, out var stub))
            {
                bodyOffsets[stub] = function.Symbol is MethodSymbol { CanBeOverridden: true } overridable
                    ? MethodBodyEmitter.EmitDefaultsIntoReferences(context, function, overridable.DeclaringType)
                    : MethodBodyEmitter.EmitDefaultStub(context, function);
                MarkAsGenerated(layout.GetHandle(stub));
            }
        }

        foreach (var (method, bodyOffset) in topLevel.EmitBodies(context))
            bodyOffsets[method] = bodyOffset;
        foreach (var member in topLevel.GetGeneratedMembers(layout))
            MarkAsGenerated(member);

        foreach (var type in types)
        {
            foreach (var (method, bodyOffset) in type.EmitBodies(context))
                bodyOffsets[method] = bodyOffset;
            foreach (var member in type.GetGeneratedMembers(layout))
                MarkAsGenerated(member);

            if (type.Symbol is StructSymbol { IsReadOnly: true })
                MarkAsReadOnly(layout.GetHandle(type.Type));
            foreach (var method in type.Type.Methods.Where(static method => method.IsReadOnly))
                MarkAsReadOnly(layout.GetHandle(method));
        }

        var structOfType = types.OfType<EmittedStruct>().ToDictionary(static type => type.Type, static type => type.Symbol);
        layout.Write(
            metadata,
            references,
            interfaces: type => structOfType.TryGetValue(type, out var symbol) ? [references.GetEquatable(symbol)] : [],
            method => bodyOffsets[method]);

        // The table is sorted by the nested type (II.22.32), and so are the types.
        foreach (var symbol in types.Select(static type => type.Symbol))
        {
            if (symbol.DeclaringType is { } enclosing)
                metadata.AddNestedType(typeHandles[symbol], typeHandles[enclosing]);
        }

        // The table is sorted by the type (II.22.27).
        foreach (var type in types)
        {
            foreach (var method in functionsByType[type.Symbol].Select(static function => function.Symbol).OfType<MethodSymbol>())
            {
                if (method is not { HasMoreSpecificReturnType: true, Overridden: MethodSymbol overridden })
                    continue;

                var definition = layout.GetHandle(methods[method]);
                metadata.AddMethodImplementation(typeHandles[type.Symbol], definition, layout.GetHandle(methods[overridden]));
                Mark(definition, references.GetPreserveBaseOverridesConstructor());
            }
        }

        // The MVID is a placeholder until the image is serialized; it is then
        // patched with an ID derived from the image's content.
        var mvid = DefineAssemblyAndModule(metadata, references);

        var entryPoint = _program.MainFunction is { } main ? layout.GetHandle(methods[main.Symbol]) : default;
        return PEImageWriter.Write(metadata, context.Bodies.Builder, mvid, entryPoint);

        ImmutableArray<EmittedMethod> DefineMethods(DeclaredTypeSymbol? declaringType)
        {
            var defined = ImmutableArray.CreateBuilder<EmittedMethod>();
            foreach (var function in functionsByType[declaringType])
            {
                var declaration = (function.Symbol as MethodSymbol)?.FirstDeclaration ?? function.Symbol;
                var method = DefineMethod(function, functions[declaration]);
                defined.Add(methods[function.Symbol] = method);
                if (declaration != function.Symbol || !declaration.HasDefaults)
                    continue;

                defined.Add(stubs[declaration] = declaration is MethodSymbol { CanBeOverridden: true } overridable
                    ? DefaultStub.Define(overridable, VisibilityAttributes.Of(overridable))
                    : DefaultStub.Define(method));
            }

            return defined.DrainToImmutable();
        }

        void MarkAsGenerated(EntityHandle definition) => Mark(definition, references.GetCompilerGeneratedConstructor());

        void MarkAsReadOnly(EntityHandle definition) => Mark(definition, references.GetIsReadOnlyConstructor());

        void Mark(EntityHandle definition, EntityHandle attribute)
            => metadata.AddCustomAttribute(definition, attribute, metadata.GetOrAddBlob(AttributeValueWithoutArguments));
    }

    /// <summary>
    /// Adds the Assembly row, with the mark that says that Silk emitted it (runtime semantics 11.4),
    /// and the Module row, and reserves the module version ID.
    /// </summary>
    private ReservedBlob<GuidHandle> DefineAssemblyAndModule(MetadataBuilder metadata, MetadataReferences references)
    {
        var assembly = metadata.AddAssembly(
            metadata.GetOrAddString(_moduleName),
            version: new Version(1, 0, 0, 0),
            culture: default,
            publicKey: default,
            flags: default,
            hashAlgorithm: AssemblyHashAlgorithm.None);

        var mark = new BlobBuilder();
        new BlobEncoder(mark).CustomAttributeSignature(
            static arguments =>
            {
                arguments.AddArgument().Scalar().Constant(MetadataAttributes.SilkVersionKey);
                arguments.AddArgument().Scalar().Constant(MetadataVersion);
            },
            static namedArguments => namedArguments.Count(0));
        metadata.AddCustomAttribute(assembly, references.GetAssemblyMetadataConstructor(), metadata.GetOrAddBlob(mark));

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
    /// The method of <paramref name="function"/>, whose default values are those of <paramref name="declaration"/>: the
    /// function itself, or the method that it overrides.
    /// </summary>
    private static EmittedMethod DefineMethod(BoundFunction function, BoundFunction declaration)
        => new(
            function.Symbol.Name,
            VisibilityAttributes.Of(function.Symbol) | function.Symbol switch
            {
                MethodSymbol method => FunctionAttributes | InheritanceAttributesOf(method),
                _ => FunctionAttributes | MethodAttributes.Static,
            },
            EmittedParameter.Of(function, declaration),
            function.Symbol.ReturnType)
        {
            IsReadOnly = function.Symbol is MethodSymbol { DeclaringType: StructSymbol, IsMutating: false },
        };

    /// <summary>
    /// Gets the attributes that say what <paramref name="method"/> overrides and which subclass can override it
    /// (runtime semantics 10.13).
    /// </summary>
    private static MethodAttributes InheritanceAttributesOf(MethodSymbol method)
    {
        if (method is { IsOpen: false, IsAbstract: false, IsOverride: false })
            return default;

        var attributes = MethodAttributes.Virtual;
        // The runtime finds what a method overrides by its whole signature, so one with another return type needs a
        // slot of its own, which a MethodImpl row connects.
        if (!method.IsOverride || method.HasMoreSpecificReturnType)
            attributes |= MethodAttributes.NewSlot;
        if (method.IsAbstract)
            attributes |= MethodAttributes.Abstract;
        if (method.IsFinal)
            attributes |= MethodAttributes.Final;
        else if (method.Visibility == Visibility.Internal)
            attributes |= MethodAttributes.CheckAccessOnOverride;
        return attributes;
    }
}
