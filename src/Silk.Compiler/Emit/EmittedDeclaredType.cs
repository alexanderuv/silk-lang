using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of a class or struct that the program declares (runtime semantics, appendix A). Those
/// that both have are here: the primary constructor, with what fills in the defaults of its
/// parameters, and for each property its accessors and, if it has one, its private backing field.
/// </summary>
internal abstract class EmittedDeclaredType
{
    /// <summary>The attributes of a public accessor.</summary>
    protected const MethodAttributes AccessorAttributes = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName;

    /// <summary>The attributes of a public constructor.</summary>
    protected const MethodAttributes ConstructorAttributes = AccessorAttributes | MethodAttributes.RTSpecialName;

    private readonly BoundConstructor _bound;
    private readonly EmittedMethod _constructor;

    // Computes the defaults that a call of the constructor omits, if it has any.
    private readonly EmittedMethod? _defaultStub;

    // The constructor without parameters that .NET sees when every parameter has a default (rule 10.5.3).
    private readonly EmittedMethod? _parameterlessConstructor;
    private readonly ImmutableArray<DefinedProperty> _properties;

    /// <summary>
    /// Creates the definitions that a class and a struct have.
    /// </summary>
    /// <param name="constructor">The primary constructor of the type.</param>
    protected EmittedDeclaredType(BoundConstructor constructor)
    {
        _bound = constructor;
        _constructor = DefineConstructor(EmittedParameter.Of(constructor));
        if (constructor.Symbol.HasDefaults)
        {
            _defaultStub = DefaultStub.Define(constructor.Symbol, MethodAttributes.Public);
            if (constructor.Parameters.All(static parameter => parameter.HasDefault))
                _parameterlessConstructor = DefineConstructor([]);
        }

        _properties = [.. constructor.Symbol.DeclaringType.Properties.Select(DefineProperty)];
    }

    /// <summary>Gets the class or struct.</summary>
    public DeclaredTypeSymbol Symbol => _bound.Symbol.DeclaringType;

    /// <summary>Gets the type that has the definitions.</summary>
    public abstract EmittedType Type { get; }

    /// <summary>
    /// Creates the definitions of a class or struct.
    /// </summary>
    /// <param name="constructor">Its primary constructor.</param>
    /// <param name="methods">
    /// The methods that the program declares, the <see cref="Lowering.GeneratedMethods"/>, and their
    /// stubs, whose bodies are emitted with those of the functions.
    /// </param>
    /// <param name="references">The module's references, to which its base type is added.</param>
    public static EmittedDeclaredType Create(BoundConstructor constructor, ImmutableArray<EmittedMethod> methods, MetadataReferences references)
        => constructor.Symbol.DeclaringType is StructSymbol type
            ? new EmittedStruct(type, constructor, methods, references.GetValueType())
            : new EmittedClass(constructor, methods, references.GetObject());

    /// <summary>
    /// Gets what a call of each constructor, of each generated accessor and of each method that is not
    /// one of the functions invokes.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public virtual IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetCallTargets(MetadataLayout layout)
        =>
        [
            new(_bound.Symbol, layout.GetCreationTarget(_constructor)),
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
    /// Gets what a call of the constructor that omits arguments invokes to compute them, if it has defaults.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetDefaultStubTargets(MetadataLayout layout)
        => _defaultStub is null ? [] : [new(_bound.Symbol, layout.GetCallTarget(_defaultStub))];

    /// <summary>
    /// Emits the bodies of the constructors, the generated accessors and the methods that are not among the functions.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    /// <returns>Each method with the offset of its body in the IL stream.</returns>
    public virtual IEnumerable<(EmittedMethod Method, int BodyOffset)> EmitBodies(MethodBodyContext context, MetadataLayout layout)
    {
        yield return (_constructor, MethodBodyEmitter.EmitConstructor(context, _bound));
        if (_defaultStub is not null)
            yield return (_defaultStub, MethodBodyEmitter.EmitConstructorDefaults(context, _bound));
        if (_parameterlessConstructor is not null)
            yield return (_parameterlessConstructor, MethodBodyEmitter.EmitParameterlessConstructor(context, _bound.Symbol, layout.GetCallTarget(_constructor)));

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
            attributes | (Symbol.DeclaringType is null ? TypeAttributes.Public : TypeAttributes.NestedPublic),
            [.. GetFields()],
            [_constructor, .. GetDefaultMethods(), .. constructors, .. GetAccessorMethods(), .. methods],
            [.. _properties.Select(static property => property.Definition)],
            baseType);

    /// <summary>
    /// Gets what the compiler generates beside the constructor for its defaults, in definition order.
    /// </summary>
    protected IEnumerable<EmittedMethod> GetDefaultMethods()
    {
        if (_defaultStub is not null)
            yield return _defaultStub;
        if (_parameterlessConstructor is not null)
            yield return _parameterlessConstructor;
    }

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

    private static DefinedProperty DefineProperty(PropertySymbol property)
    {
        var field = !property.HasBackingField ? null : new EmittedField(
            property.BackingField.Name,
            property.Type,
            property.BackingField.IsReadOnly ? FieldAttributes.Private | FieldAttributes.InitOnly : FieldAttributes.Private);
        var isInStruct = property.DeclaringType is StructSymbol;
        var definition = new EmittedProperty(
            property.Name,
            property.Type,
            DefineMember(property.Getter, AccessorAttributes, isInStruct),
            property.Setter is { } setter ? DefineMember(setter, AccessorAttributes, isInStruct) : null);
        return new DefinedProperty(property, field, definition);
    }

    /// <summary>
    /// The constructor with <paramref name="parameters"/>.
    /// </summary>
    protected static EmittedMethod DefineConstructor(ImmutableArray<EmittedParameter> parameters, MethodAttributes attributes = ConstructorAttributes)
        => new(MetadataMethod.ConstructorName, attributes, parameters, TypeSymbol.Unit);

    /// <summary>
    /// The method of <paramref name="method"/>, an accessor or a method that the compiler generates.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="attributes">Its attributes.</param>
    /// <param name="isInStruct">Whether it is one of a struct, where it says if it changes the struct.</param>
    protected static EmittedMethod DefineMember(FunctionSymbol method, MethodAttributes attributes, bool isInStruct)
        => new(method.Name, attributes, EmittedParameter.Of(method), method.ReturnType) { IsReadOnly = isInStruct && !method.IsMutating };

    /// <summary>
    /// A property with its definitions, of which a computed one has no field.
    /// </summary>
    private sealed record DefinedProperty(PropertySymbol Symbol, EmittedField? Field, EmittedProperty Definition);
}
