using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

internal sealed class Emitter(LoweredProgram program, string moduleName, CoreTypes core)
{
    private const MethodAttributes FunctionAttributes = MethodAttributes.HideBySig;

    /// <summary>The version of what the metadata means. It also says that the assembly is one of Silk.</summary>
    private const string MetadataVersion = "1";

    private readonly LoweredProgram _program = program;
    private readonly string _moduleName = moduleName;
    private readonly CoreTypes _core = core;

    /// <summary>Emits the program and returns the PE image. Without a <c>Main</c>, it has no entry point.</summary>
    public ImmutableArray<byte> Emit()
    {
        var metadata = new MetadataBuilder();
        var references = new MetadataReferences(metadata, _core);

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
        foreach (var (accessor, method) in topLevel.Properties.GetAccessors().Concat(types.SelectMany(static type => type.GetAccessors())))
            methods.Add(accessor, method);
        var layout = MetadataLayout.Create([topLevel.Type, .. types.Select(static type => type.Type)]);

        var typeHandles = types.ToDictionary(static type => type.Symbol, type => layout.GetHandle(type.Type));
        foreach (var (type, handle) in typeHandles)
            references.AddDefinition(type, handle);
        var context = new MethodBodyContext(
            metadata,
            new MethodBodyStreamEncoder(new BlobBuilder()),
            references,
            methods
                .Select(pair => KeyValuePair.Create(pair.Key, layout.GetCallTarget(pair.Value)))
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
            if (function.Symbol is MethodSymbol { IsGenerated: true } or AccessorSymbol { Property.IsLeftOut: true })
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

        foreach (var method in types.Select(static type => type.Type).Prepend(topLevel.Type).SelectMany(static type => type.Methods))
        {
            if (method.NeverReturns)
                references.Mark(layout.GetHandle(method), references.GetDoesNotReturnConstructor());
        }

        var symbols = types.ToDictionary(static type => type.Type, static type => type.Symbol);
        layout.Write(
            metadata,
            references,
            interfaces: type => symbols.GetValueOrDefault(type) switch
            {
                null => [],
                StructSymbol symbol => InterfacesOf(symbol).Append((references.GetEquatable(symbol), false)),
                var symbol => InterfacesOf(symbol),
            },
            method => bodyOffsets[method]);

        // The table is sorted by the nested type, and so are the types.
        foreach (var symbol in types.Select(static type => type.Symbol))
        {
            if (symbol.DeclaringType is { } enclosing)
                metadata.AddNestedType(typeHandles[symbol], typeHandles[enclosing]);
        }

        // The table is sorted by the type.
        foreach (var type in types)
        {
            var ownMethods = functionsByType[type.Symbol].Select(static function => function.Symbol);
            foreach (var method in ownMethods.Concat(type.GetAccessors().Select(static accessor => accessor.Symbol)))
            {
                var definition = layout.GetHandle(methods[method]);
                if (method.ExplicitlyImplemented is [var implemented, ..])
                    metadata.AddMethodImplementation(typeHandles[type.Symbol], definition, HandleOf(implemented));
                if (method.OverriddenInDotNet is not { } overridden || !InheritanceAttributes.NeedsMethodImplementation(method))
                    continue;

                metadata.AddMethodImplementation(typeHandles[type.Symbol], definition, HandleOf(overridden));
                references.Mark(definition, references.GetPreserveBaseOverridesConstructor());
            }
        }

        // The ID of the module comes from the content of the image, so it is written once that is known.
        var mvid = DefineAssemblyAndModule(metadata, references);

        var entryPoint = _program.MainFunction is { } main ? layout.GetHandle(methods[main.Symbol]) : default;
        return PEImageWriter.Write(metadata, context.Bodies.Builder, mvid, entryPoint);

        ImmutableArray<EmittedMethod> DefineMethods(DeclaredTypeSymbol? declaringType)
        {
            var defined = ImmutableArray.CreateBuilder<EmittedMethod>();
            foreach (var function in functionsByType[declaringType])
            {
                if (!function.Symbol.CalledThrough.IsEmpty)
                {
                    defined.Add(methods[function.Symbol] = InheritanceAttributes.DefineOverrideInInterface(function.Symbol));
                    continue;
                }

                var declaration = (function.Symbol as MethodSymbol)?.DefaultsDeclaration ?? function.Symbol;
                var method = DefineMethod(
                    function,
                    declaration is MetadataMethod dotNet ? EmittedParameter.Of(function, dotNet) : EmittedParameter.Of(function, functions[declaration]));
                defined.Add(methods[function.Symbol] = method);
                if (declaration != function.Symbol || !declaration.HasDefaults)
                    continue;

                defined.Add(stubs[declaration] = declaration is MethodSymbol { CanBeOverridden: true } overridable
                    ? DefaultStub.Define(overridable, VisibilityAttributes.Of(overridable))
                    : DefaultStub.Define(method));
            }

            return defined.DrainToImmutable();
        }

        // Another Silk assembly reads the order of the source from the rows.
        IEnumerable<(EntityHandle Type, bool IsListed)> InterfacesOf(DeclaredTypeSymbol type)
        {
            // A constructed .NET interface has members that a program does not implement. It comes with the one that
            // extends it.
            HashSet<NamedTypeSymbol> implemented = [.. type.ReimplementedInterfaces.Where(static @interface => @interface.Arity == 0)];
            HashSet<NamedTypeSymbol> own = [.. type.OwnInterfaces];
            return type.AllInterfaces.Where(implemented.Contains).Union(implemented)
                .Select(@interface => (references.GetType(@interface), own.Contains(@interface)));
        }

        EntityHandle HandleOf(FunctionSymbol method)
            => method is MetadataMethod dotNet ? references.GetMethodReference(dotNet).Method : layout.GetHandle(methods[method]);

        void MarkAsGenerated(EntityHandle definition) => references.Mark(definition, references.GetCompilerGeneratedConstructor());

        void MarkAsReadOnly(EntityHandle definition) => references.Mark(definition, references.GetIsReadOnlyConstructor());
    }

    /// <summary>
    /// Adds the rows of the assembly and the module, and reserves the ID of the module. An attribute lets a
    /// <c>catch</c> get thrown objects that are no exceptions.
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

        var compatibility = new BlobBuilder();
        new BlobEncoder(compatibility).CustomAttributeSignature(
            static _ => { },
            static namedArguments => namedArguments.Count(1).AddArgument(
                isField: false,
                static type => type.ScalarType().Boolean(),
                static name => name.Name("WrapNonExceptionThrows"),
                static value => value.Scalar().Constant(true)));
        metadata.AddCustomAttribute(assembly, references.GetRuntimeCompatibilityConstructor(), metadata.GetOrAddBlob(compatibility));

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
    /// Creates the method of a function, whose parameters may have the defaults of the method that it overrides.
    /// </summary>
    private static EmittedMethod DefineMethod(BoundFunction function, ImmutableArray<EmittedParameter> parameters)
        => new(
            function.Symbol.MetadataName,
            VisibilityAttributes.Of(function.Symbol) | function.Symbol switch
            {
                MethodSymbol method => FunctionAttributes | InheritanceAttributes.Of(method),
                _ => FunctionAttributes | MethodAttributes.Static,
            },
            parameters,
            function.Symbol.MetadataReturnType)
        {
            IsReadOnly = function.Symbol is MethodSymbol { DeclaringType: StructSymbol, IsMutating: false },
        };
}
