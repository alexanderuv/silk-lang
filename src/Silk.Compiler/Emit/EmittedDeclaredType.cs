using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions that every kind of declared type has: constructors, and properties with their accessors and backing
/// fields.
/// </summary>
internal abstract class EmittedDeclaredType
{
    protected const MethodAttributes AccessorAttributes = EmittedProperties.AccessorAttributes;

    private const MethodAttributes ConstructorAttributes = AccessorAttributes | MethodAttributes.RTSpecialName;

    private readonly BoundDeclaredType _bound;
    private readonly ImmutableArray<DefinedConstructor> _constructors;
    private readonly EmittedProperties _properties;

    protected EmittedDeclaredType(BoundDeclaredType type)
    {
        _bound = type;
        _constructors = [.. type.Constructors.Select(constructor => DefineConstructor(constructor, type.Constructors))];
        _properties = new EmittedProperties([.. type.Symbol.AllProperties, .. (type.Symbol as ClassSymbol)?.LeftOutMembers.OfType<PropertySymbol>() ?? []]);
    }

    public DeclaredTypeSymbol Symbol => _bound.Symbol;

    public abstract EmittedType Type { get; }

    /// <param name="methods">
    /// The methods whose bodies are emitted with those of the functions: declared ones, the
    /// <see cref="GeneratedMethods"/>, and their stubs.
    /// </param>
    public static EmittedDeclaredType Create(BoundDeclaredType type, ImmutableArray<EmittedMethod> methods, MetadataReferences references)
        => type.Symbol switch
        {
            StructSymbol symbol => new EmittedStruct(symbol, type, methods, references.ValueType),
            ClassSymbol symbol => new EmittedClass(symbol, type, methods),
            InterfaceSymbol => new EmittedInterface(type, methods),
            _ => throw new UnreachableException($"Unexpected {type.Symbol.KindName}."),
        };

    /// <summary>
    /// Gets what a call of each constructor invokes, and of each method whose body is not emitted with those of the
    /// functions.
    /// </summary>
    public virtual IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetCallTargets(MetadataLayout layout)
        =>
        [
            .. _constructors.Select(constructor => KeyValuePair.Create<FunctionSymbol, CallTarget>(constructor.Bound.Symbol, layout.GetCreationTarget(constructor.Method))),
        ];

    public IEnumerable<(AccessorSymbol Symbol, EmittedMethod Method)> GetAccessors() => _properties.GetAccessors();

    public IEnumerable<KeyValuePair<BackingFieldSymbol, FieldDefinitionHandle>> GetBackingFields(MetadataLayout layout)
        => _properties.GetBackingFields(layout);

    /// <summary>Gets what computes the omitted arguments of each constructor with defaults.</summary>
    public IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetDefaultStubTargets(MetadataLayout layout)
    {
        foreach (var constructor in _constructors)
        {
            if (constructor.DefaultStub is { } stub)
                yield return new(constructor.Bound.Symbol, layout.GetCallTarget(stub));
        }
    }

    /// <summary>
    /// Emits the bodies that are not emitted with those of the functions, and returns the offset of each in the IL
    /// stream.
    /// </summary>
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
    /// Gets the fields and methods that the compiler generates, without the <see cref="GeneratedMethods"/>.
    /// </summary>
    public IEnumerable<EntityHandle> GetGeneratedMembers(MetadataLayout layout)
        =>
        [
            .. _properties.Fields.Select(layout.GetHandle),
            .. GetGeneratedMethods().Select(method => layout.GetHandle(method)),
        ];

    /// <summary>Gets the methods that the compiler generates, without the <see cref="GeneratedMethods"/>.</summary>
    protected virtual IEnumerable<EmittedMethod> GetGeneratedMethods() => [.. GetDefaultMethods(), .. GetGeneratedAccessorMethods()];

    /// <param name="constructors">The constructors that only this kind of type has.</param>
    /// <param name="methods">The methods after the accessors.</param>
    /// <param name="baseType">The base type, or <see langword="null"/> for an interface.</param>
    protected EmittedType DefineType(
        TypeAttributes attributes, IEnumerable<EmittedMethod> constructors, IEnumerable<EmittedMethod> methods, TypeSymbol? baseType)
        => new(
            // Only the type around a nested one has a namespace.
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

    protected IEnumerable<EmittedMethod> GetDefaultMethods() => _constructors.SelectMany(static constructor => constructor.GetDefaultMethods());

    protected IEnumerable<EmittedMethod> GetGeneratedAccessorMethods() => _properties.GeneratedAccessorMethods;

    private static DefinedConstructor DefineConstructor(BoundConstructor constructor, IReadOnlyList<BoundConstructor> all)
    {
        // In .NET, a primary constructor with a default for every parameter can also be called without arguments,
        // unless the type declares such a constructor.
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

    protected static EmittedMethod DefineConstructor(ImmutableArray<EmittedParameter> parameters, MethodAttributes accessibility)
        => new(MetadataMethod.ConstructorName, accessibility | ConstructorAttributes, parameters, TypeSymbol.Unit);

    /// <param name="DefaultStub">Computes the defaults that a call omits, if there are any.</param>
    /// <param name="Parameterless">
    /// The constructor without parameters that .NET sees beside this one, if there is one.
    /// </param>
    private sealed record DefinedConstructor(BoundConstructor Bound, EmittedMethod Method, EmittedMethod? DefaultStub, EmittedMethod? Parameterless)
    {
        public IEnumerable<EmittedMethod> GetDefaultMethods() => new[] { DefaultStub, Parameterless }.OfType<EmittedMethod>();
    }
}
