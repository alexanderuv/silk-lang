using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of a type that the program declares (runtime semantics, appendix A). Those
/// that every kind has are here: the constructors, each with what fills in the defaults of its
/// parameters, and for each property its accessors and, if it has one, its private backing field.
/// </summary>
internal abstract class EmittedDeclaredType
{
    /// <summary>The attributes of an accessor, beside its accessibility.</summary>
    protected const MethodAttributes AccessorAttributes = EmittedProperties.AccessorAttributes;

    /// <summary>The attributes of a constructor, beside its accessibility.</summary>
    private const MethodAttributes ConstructorAttributes = AccessorAttributes | MethodAttributes.RTSpecialName;

    private readonly BoundDeclaredType _bound;
    private readonly ImmutableArray<DefinedConstructor> _constructors;
    private readonly EmittedProperties _properties;

    /// <summary>
    /// Creates the definitions that every kind of type has.
    /// </summary>
    /// <param name="type">The type.</param>
    protected EmittedDeclaredType(BoundDeclaredType type)
    {
        _bound = type;
        _constructors = [.. type.Constructors.Select(constructor => DefineConstructor(constructor, type.Constructors))];
        _properties = new EmittedProperties([.. type.Symbol.AllProperties, .. (type.Symbol as ClassSymbol)?.LeftOutMembers.OfType<PropertySymbol>() ?? []]);
    }

    /// <summary>Gets the class, struct or interface.</summary>
    public DeclaredTypeSymbol Symbol => _bound.Symbol;

    /// <summary>Gets the type that has the definitions.</summary>
    public abstract EmittedType Type { get; }

    /// <summary>
    /// Creates the definitions of a class, struct or interface.
    /// </summary>
    /// <param name="type">The class, struct or interface.</param>
    /// <param name="methods">
    /// The methods that the program declares, the <see cref="Lowering.GeneratedMethods"/>, and their
    /// stubs, whose bodies are emitted with those of the functions.
    /// </param>
    /// <param name="references">The module's references.</param>
    public static EmittedDeclaredType Create(BoundDeclaredType type, ImmutableArray<EmittedMethod> methods, MetadataReferences references)
        => type.Symbol switch
        {
            StructSymbol symbol => new EmittedStruct(symbol, type, methods, references.ValueType),
            ClassSymbol symbol => new EmittedClass(symbol, type, methods),
            InterfaceSymbol => new EmittedInterface(type, methods),
            _ => throw new UnreachableException($"Unexpected {type.Symbol.KindName}."),
        };

    /// <summary>
    /// Gets what a call of each constructor, and of each method that is neither one of the functions nor an accessor,
    /// invokes.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public virtual IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetCallTargets(MetadataLayout layout)
        =>
        [
            .. _constructors.Select(constructor => KeyValuePair.Create<FunctionSymbol, CallTarget>(constructor.Bound.Symbol, layout.GetCreationTarget(constructor.Method))),
        ];

    /// <inheritdoc cref="EmittedProperties.GetAccessors"/>
    public IEnumerable<(AccessorSymbol Symbol, EmittedMethod Method)> GetAccessors() => _properties.GetAccessors();

    /// <inheritdoc cref="EmittedProperties.GetBackingFields"/>
    public IEnumerable<KeyValuePair<BackingFieldSymbol, FieldDefinitionHandle>> GetBackingFields(MetadataLayout layout)
        => _properties.GetBackingFields(layout);

    /// <summary>
    /// Gets what a call of each constructor with defaults invokes to compute the arguments that it omits.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetDefaultStubTargets(MetadataLayout layout)
    {
        foreach (var constructor in _constructors)
        {
            if (constructor.DefaultStub is { } stub)
                yield return new(constructor.Bound.Symbol, layout.GetCallTarget(stub));
        }
    }

    /// <summary>
    /// Emits the bodies of the constructors, the generated accessors and the methods that are not among the functions.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <returns>Each method with the offset of its body in the IL stream.</returns>
    public virtual IEnumerable<(EmittedMethod Method, int BodyOffset)> EmitBodies(MethodBodyContext context)
    {
        foreach (var (bound, method, stub, parameterless) in _constructors)
        {
            yield return (method, MethodBodyEmitter.EmitConstructor(context, bound, _bound));
            if (stub is not null)
                yield return (stub, MethodBodyEmitter.EmitDefaultsIntoReferences(context, bound, selfType: null));
            if (parameterless is not null)
                yield return (parameterless, MethodBodyEmitter.EmitParameterlessConstructor(context, bound.Symbol));
        }

        foreach (var body in _properties.EmitBodies(context))
            yield return body;
    }

    /// <summary>
    /// Gets the fields and methods that the compiler generates, without the <see cref="Lowering.GeneratedMethods"/>.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<EntityHandle> GetGeneratedMembers(MetadataLayout layout)
        =>
        [
            .. _properties.Fields.Select(layout.GetHandle),
            .. GetGeneratedMethods().Select(method => layout.GetHandle(method)),
        ];

    /// <summary>
    /// Gets the methods that the compiler generates, in definition order, without the <see cref="Lowering.GeneratedMethods"/>.
    /// </summary>
    protected virtual IEnumerable<EmittedMethod> GetGeneratedMethods() => [.. GetDefaultMethods(), .. GetGeneratedAccessorMethods()];

    /// <summary>
    /// Creates the type with the definitions, and with the ones that only its kind of type has.
    /// </summary>
    /// <param name="attributes">The type's attributes, without its visibility.</param>
    /// <param name="constructors">The generated constructors that only its kind of type has.</param>
    /// <param name="methods">The methods after the accessors.</param>
    /// <param name="baseType">The type it derives from, or <see langword="null"/> for an interface.</param>
    protected EmittedType DefineType(
        TypeAttributes attributes, IEnumerable<EmittedMethod> constructors, IEnumerable<EmittedMethod> methods, TypeSymbol? baseType)
        => new(
            // Only the type around a nested one has a namespace (II.22.37).
            Symbol.DeclaringType is null ? Symbol.Namespace : "",
            Symbol.Name,
            attributes | VisibilityAttributes.Of(Symbol),
            _properties.Fields,
            [
                .. _constructors.SelectMany(static constructor => (IEnumerable<EmittedMethod>)[constructor.Method, .. constructor.GetDefaultMethods()]),
                .. constructors,
                .. _properties.AccessorMethods,
                .. methods,
            ],
            _properties.Definitions,
            baseType);

    /// <summary>
    /// Gets what the compiler generates beside each constructor for its defaults, in definition order.
    /// </summary>
    protected IEnumerable<EmittedMethod> GetDefaultMethods() => _constructors.SelectMany(static constructor => constructor.GetDefaultMethods());

    /// <inheritdoc cref="EmittedProperties.GeneratedAccessorMethods"/>
    protected IEnumerable<EmittedMethod> GetGeneratedAccessorMethods() => _properties.GeneratedAccessorMethods;

    /// <summary>
    /// The definitions of <paramref name="constructor"/>, one of <paramref name="all"/> that the type has.
    /// </summary>
    private static DefinedConstructor DefineConstructor(BoundConstructor constructor, IReadOnlyList<BoundConstructor> all)
    {
        // A primary constructor with a default for every parameter can also be called without arguments
        // in .NET, unless the type declares a constructor that is (rule 10.5.3).
        var isParameterless = constructor.Symbol is { HasDefaults: true, Syntax: null }
            && constructor.Parameters.All(static parameter => parameter.HasDefault)
            && !all.Any(static other => other.Parameters.Count == 0);
        var accessibility = VisibilityAttributes.Of(constructor.Symbol);
        return new DefinedConstructor(
            constructor,
            DefineConstructor(EmittedParameter.Of(constructor), accessibility),
            constructor.Symbol.HasDefaults ? DefaultStub.Define(constructor.Symbol, accessibility) : null,
            isParameterless ? DefineConstructor([], accessibility) : null);
    }

    /// <summary>
    /// The constructor with <paramref name="parameters"/>.
    /// </summary>
    protected static EmittedMethod DefineConstructor(ImmutableArray<EmittedParameter> parameters, MethodAttributes accessibility)
        => new(MetadataMethod.ConstructorName, accessibility | ConstructorAttributes, parameters, TypeSymbol.Unit);

    /// <summary>
    /// A constructor with its definitions.
    /// </summary>
    /// <param name="Bound">The constructor.</param>
    /// <param name="Method">Its method.</param>
    /// <param name="DefaultStub">Computes the defaults that a call of the constructor omits, if it has any.</param>
    /// <param name="Parameterless">The constructor without parameters that .NET sees beside this one, if there is one.</param>
    private sealed record DefinedConstructor(BoundConstructor Bound, EmittedMethod Method, EmittedMethod? DefaultStub, EmittedMethod? Parameterless)
    {
        /// <summary>Gets what the compiler generates beside the constructor for its defaults, in definition order.</summary>
        public IEnumerable<EmittedMethod> GetDefaultMethods() => new[] { DefaultStub, Parameterless }.OfType<EmittedMethod>();
    }
}
