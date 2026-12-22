using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of a class or struct that the program declares (runtime semantics, appendix A). Those
/// that both have are here: the constructors, each with what fills in the defaults of its
/// parameters, and for each property its accessors and, if it has one, its private backing field.
/// </summary>
internal abstract class EmittedDeclaredType
{
    /// <summary>The attributes of an accessor, beside its accessibility.</summary>
    protected const MethodAttributes AccessorAttributes = MethodAttributes.HideBySig | MethodAttributes.SpecialName;

    /// <summary>The attributes of a constructor, beside its accessibility.</summary>
    private const MethodAttributes ConstructorAttributes = AccessorAttributes | MethodAttributes.RTSpecialName;

    private readonly BoundDeclaredType _bound;
    private readonly ImmutableArray<DefinedConstructor> _constructors;
    private readonly ImmutableArray<DefinedProperty> _properties;

    /// <summary>
    /// Creates the definitions that a class and a struct have.
    /// </summary>
    /// <param name="type">The type.</param>
    protected EmittedDeclaredType(BoundDeclaredType type)
    {
        _bound = type;
        _constructors = [.. type.Constructors.Select(constructor => DefineConstructor(constructor, type.Constructors))];
        var isReadOnly = type.Symbol is StructSymbol { IsReadOnly: true };
        _properties = [.. type.Symbol.Properties.Select(property => DefineProperty(property, isReadOnly))];
    }

    /// <summary>Gets the class or struct.</summary>
    public DeclaredTypeSymbol Symbol => _bound.Symbol;

    /// <summary>Gets the type that has the definitions.</summary>
    public abstract EmittedType Type { get; }

    /// <summary>
    /// Creates the definitions of a class or struct.
    /// </summary>
    /// <param name="type">The class or struct.</param>
    /// <param name="methods">
    /// The methods that the program declares, the <see cref="Lowering.GeneratedMethods"/>, and their
    /// stubs, whose bodies are emitted with those of the functions.
    /// </param>
    /// <param name="references">The module's references, to which its base type is added.</param>
    public static EmittedDeclaredType Create(BoundDeclaredType type, ImmutableArray<EmittedMethod> methods, MetadataReferences references)
        => type.Symbol is StructSymbol symbol
            ? new EmittedStruct(symbol, type, methods, references.GetValueType())
            : new EmittedClass(type, methods, references.GetObject());

    /// <summary>
    /// Gets what a call of each constructor, of each generated accessor and of each method that is not
    /// one of the functions invokes.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public virtual IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetCallTargets(MetadataLayout layout)
        =>
        [
            .. _constructors.Select(constructor => KeyValuePair.Create<FunctionSymbol, CallTarget>(constructor.Bound.Symbol, layout.GetCreationTarget(constructor.Method))),
            .. GetGeneratedAccessors().Select(accessor => KeyValuePair.Create<FunctionSymbol, CallTarget>(accessor.Symbol, layout.GetCallTarget(accessor.Method))),
        ];

    /// <summary>
    /// Gets the accessors that the program writes, whose bodies are emitted with those of the functions.
    /// </summary>
    public IEnumerable<KeyValuePair<FunctionSymbol, EmittedMethod>> GetCustomAccessors()
        => GetAccessors()
            .Where(static accessor => !accessor.Symbol.IsGenerated)
            .Select(static accessor => KeyValuePair.Create<FunctionSymbol, EmittedMethod>(accessor.Symbol, accessor.Method));

    /// <summary>
    /// Gets the backing field of each property that has one.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<KeyValuePair<BackingFieldSymbol, FieldDefinitionHandle>> GetBackingFields(MetadataLayout layout)
        => _properties
            .Where(static property => property.Symbol.HasBackingField)
            .Zip(GetFields(), (property, field) => KeyValuePair.Create(property.Symbol.BackingField, layout.GetHandle(field)));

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
            yield return (method, MethodBodyEmitter.EmitConstructor(context, bound, _bound.Initializers));
            if (stub is not null)
                yield return (stub, MethodBodyEmitter.EmitConstructorDefaults(context, bound));
            if (parameterless is not null)
                yield return (parameterless, MethodBodyEmitter.EmitParameterlessConstructor(context, bound.Symbol));
        }

        foreach (var (symbol, method) in GetGeneratedAccessors())
        {
            yield return (method, symbol == symbol.Property.Getter
                ? MethodBodyEmitter.EmitGetter(context, symbol.Property)
                : MethodBodyEmitter.EmitSetter(context, symbol.Property));
        }
    }

    /// <summary>
    /// Gets the fields and methods that the compiler generates, without the <see cref="Lowering.GeneratedMethods"/>.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<EntityHandle> GetGeneratedMembers(MetadataLayout layout)
        =>
        [
            .. GetFields().Select(layout.GetHandle),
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
    /// <param name="baseType">The type it derives from.</param>
    protected EmittedType DefineType(
        TypeAttributes attributes, IEnumerable<EmittedMethod> constructors, IEnumerable<EmittedMethod> methods, EntityHandle baseType)
        => new(
            // Only the type around a nested one has a namespace (II.22.37).
            Symbol.DeclaringType is null ? Symbol.Namespace : "",
            Symbol.Name,
            attributes | VisibilityAttributes.Of(Symbol),
            [.. GetFields()],
            [
                .. _constructors.SelectMany(static constructor => (IEnumerable<EmittedMethod>)[constructor.Method, .. constructor.GetDefaultMethods()]),
                .. constructors,
                .. GetAccessorMethods(),
                .. methods,
            ],
            [.. _properties.Select(static property => property.Definition)],
            baseType);

    /// <summary>
    /// Gets what the compiler generates beside each constructor for its defaults, in definition order.
    /// </summary>
    protected IEnumerable<EmittedMethod> GetDefaultMethods() => _constructors.SelectMany(static constructor => constructor.GetDefaultMethods());

    /// <summary>
    /// Gets the accessors of every property, in definition order.
    /// </summary>
    protected IEnumerable<EmittedMethod> GetAccessorMethods() => GetAccessors().Select(static accessor => accessor.Method);

    /// <summary>
    /// Gets the accessors that the compiler generates, in definition order.
    /// </summary>
    protected IEnumerable<EmittedMethod> GetGeneratedAccessorMethods() => GetGeneratedAccessors().Select(static accessor => accessor.Method);

    private IEnumerable<(AccessorSymbol Symbol, EmittedMethod Method)> GetGeneratedAccessors()
        => GetAccessors().Where(static accessor => accessor.Symbol.IsGenerated);

    private IEnumerable<EmittedField> GetFields() => _properties.Select(static property => property.Field).OfType<EmittedField>();

    private IEnumerable<(AccessorSymbol Symbol, EmittedMethod Method)> GetAccessors()
    {
        foreach (var (symbol, _, definition) in _properties)
        {
            yield return (symbol.Getter, definition.Getter);
            if (symbol.Setter is { } setter && definition.Setter is { } method)
                yield return (setter, method);
        }
    }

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
    /// The definitions of <paramref name="property"/>. Every field of a <c>readonly struct</c>, which its type
    /// is if <paramref name="isInReadOnlyStruct"/>, must be read-only, that of a <c>var</c> included.
    /// </summary>
    private static DefinedProperty DefineProperty(PropertySymbol property, bool isInReadOnlyStruct)
    {
        var field = !property.HasBackingField ? null : new EmittedField(
            property.BackingField.Name,
            property.Type,
            isInReadOnlyStruct || property.BackingField.IsReadOnly ? FieldAttributes.Private | FieldAttributes.InitOnly : FieldAttributes.Private);
        var isInStruct = property.DeclaringType is StructSymbol;
        var definition = new EmittedProperty(
            property.Name,
            property.Type,
            DefineMember(property.Getter, VisibilityAttributes.Of(property.Getter) | AccessorAttributes, isInStruct),
            property.Setter is { } setter ? DefineMember(setter, VisibilityAttributes.Of(setter) | AccessorAttributes, isInStruct) : null);
        return new DefinedProperty(property, field, definition);
    }

    /// <summary>
    /// The constructor with <paramref name="parameters"/>.
    /// </summary>
    protected static EmittedMethod DefineConstructor(ImmutableArray<EmittedParameter> parameters, MethodAttributes accessibility)
        => new(MetadataMethod.ConstructorName, accessibility | ConstructorAttributes, parameters, TypeSymbol.Unit);

    /// <summary>
    /// The method of <paramref name="method"/>, an accessor or a method that the compiler generates.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="attributes">Its attributes.</param>
    /// <param name="isInStruct">Whether it is one of a struct, where it says if it changes the struct.</param>
    protected static EmittedMethod DefineMember(FunctionSymbol method, MethodAttributes attributes, bool isInStruct)
        => new(method.Name, attributes, EmittedParameter.Of(method), method.ReturnType) { IsReadOnly = isInStruct && !method.IsMutating };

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

    /// <summary>
    /// A property with its definitions, of which a computed one has no field.
    /// </summary>
    private sealed record DefinedProperty(PropertySymbol Symbol, EmittedField? Field, EmittedProperty Definition);
}
