using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of a struct that the program declares (runtime semantics, appendix A): its
/// primary constructor, with what fills in the defaults of its parameters, the constructor that copies it,
/// for each property a private backing field and its accessors, its methods, and the generated members
/// that compare it.
/// </summary>
internal sealed class EmittedStruct
{
    private const MethodAttributes AccessorAttributes = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName;

    private const MethodAttributes ConstructorAttributes = AccessorAttributes | MethodAttributes.RTSpecialName;
    private const MethodAttributes PrivateConstructorAttributes = ConstructorAttributes & ~MethodAttributes.MemberAccessMask | MethodAttributes.Private;
    private const MethodAttributes OverrideAttributes = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual;
    private const MethodAttributes OperatorAttributes = AccessorAttributes | MethodAttributes.Static;

    private readonly BoundConstructor _bound;
    private readonly EmittedMethod _constructor;

    // Computes the defaults that a call of the constructor omits, if it has any.
    private readonly EmittedMethod? _defaultStub;

    // The constructor without parameters that .NET sees when every parameter has a default (rule 10.5.3).
    private readonly EmittedMethod? _parameterlessConstructor;

    // The constructor that Copy calls, if the struct has properties.
    private readonly EmittedMethod? _copyConstructor;
    private readonly ImmutableArray<StoredProperty> _properties;
    private readonly EmittedMethod _equals;
    private readonly EmittedMethod _objectEquals;

    // Not generated if the program declares it.
    private readonly EmittedMethod? _getHashCode;
    private readonly EmittedMethod _equalityOperator;
    private readonly EmittedMethod _inequalityOperator;

    // The methods above, in definition order.
    private readonly ImmutableArray<EmittedMethod> _comparisonMethods;

    /// <summary>
    /// Creates the definitions of a struct.
    /// </summary>
    /// <param name="constructor">Its primary constructor.</param>
    /// <param name="methods">
    /// The methods that the program declares, the <see cref="Lowering.GeneratedMethods"/>, and their
    /// stubs, whose bodies are emitted with those of the functions.
    /// </param>
    /// <param name="valueType"><c>System.ValueType</c>.</param>
    public EmittedStruct(BoundConstructor constructor, ImmutableArray<EmittedMethod> methods, EntityHandle valueType)
    {
        var symbol = constructor.Symbol.DeclaringType;
        Symbol = symbol;
        _bound = constructor;
        _constructor = DefineConstructor(EmittedParameter.Of(constructor));
        if (constructor.Symbol.HasDefaults)
        {
            _defaultStub = DefaultStub.Define(constructor.Symbol, MethodAttributes.Public);
            if (constructor.Parameters.All(static parameter => parameter.HasDefault))
                _parameterlessConstructor = DefineConstructor([]);
        }

        if (symbol.CopyConstructor is { } copyConstructor)
            _copyConstructor = DefineConstructor(EmittedParameter.Of(copyConstructor), PrivateConstructorAttributes);

        _properties = [.. symbol.Properties.Select(DefineProperty)];

        // It implements IEquatable<T>, by its name and signature.
        _equals = DefineGenerated(symbol.EqualsMethod, OverrideAttributes | MethodAttributes.NewSlot | MethodAttributes.Final);
        _objectEquals = DefineGenerated(symbol.ObjectEqualsMethod, OverrideAttributes);
        if (symbol.GetHashCodeMethod.IsGenerated)
            _getHashCode = DefineGenerated(symbol.GetHashCodeMethod, OverrideAttributes);
        ImmutableArray<EmittedParameter> operands = [new("left", symbol), new("right", symbol)];
        _equalityOperator = new EmittedMethod("op_Equality", OperatorAttributes, operands, TypeSymbol.Bool);
        _inequalityOperator = new EmittedMethod("op_Inequality", OperatorAttributes, operands, TypeSymbol.Bool);
        EmittedMethod?[] comparisonMethods = [_equals, _objectEquals, _getHashCode, _equalityOperator, _inequalityOperator];
        _comparisonMethods = [.. comparisonMethods.OfType<EmittedMethod>()];
        Type = new EmittedType(
            symbol.Namespace,
            symbol.Name,
            TypeAttributes.Public | TypeAttributes.SequentialLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            [.. _properties.Select(static property => property.Field)],
            [_constructor, .. GetGeneratedConstructionMethods(), .. GetAccessors().Select(static accessor => accessor.Method), .. methods, .. _comparisonMethods],
            [.. _properties.Select(static property => property.Definition)],
            valueType);
    }

    /// <summary>Gets the struct.</summary>
    public StructSymbol Symbol { get; }

    /// <summary>Gets the type that has the definitions.</summary>
    public EmittedType Type { get; }

    /// <summary>
    /// Gets what a call of each constructor, of each accessor and of each method that compares the
    /// struct invokes.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetCallTargets(MetadataLayout layout)
    {
        yield return new(Symbol.Constructor, layout.GetCreationTarget(_constructor));
        if (Symbol.CopyConstructor is { } copyConstructor && _copyConstructor is not null)
            yield return new(copyConstructor, layout.GetCreationTarget(_copyConstructor));

        foreach (var (symbol, method, _) in GetAccessors())
            yield return new(symbol, layout.GetCallTarget(method));

        yield return new(Symbol.EqualsMethod, layout.GetCallTarget(_equals));
        yield return new(Symbol.ObjectEqualsMethod, layout.GetCallTarget(_objectEquals));
        if (_getHashCode is not null)
            yield return new(Symbol.GetHashCodeMethod, layout.GetCallTarget(_getHashCode));
    }

    /// <summary>
    /// Gets the backing field of each property.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<KeyValuePair<BackingFieldSymbol, FieldDefinitionHandle>> GetBackingFields(MetadataLayout layout)
        => _properties.Select(property => KeyValuePair.Create(property.Symbol.BackingField, layout.GetHandle(property.Field)));

    /// <summary>
    /// Gets what a call of the constructor that omits arguments invokes to compute them, if it has defaults.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetDefaultStubTargets(MetadataLayout layout)
        => _defaultStub is null ? [] : [new(Symbol.Constructor, layout.GetCallTarget(_defaultStub))];

    /// <summary>
    /// Emits the bodies of the constructors, the accessors and the methods that compare the struct.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    /// <returns>Each method with the offset of its body in the IL stream.</returns>
    public IEnumerable<(EmittedMethod Method, int BodyOffset)> EmitBodies(MethodBodyContext context, MetadataLayout layout)
    {
        yield return (_constructor, MethodBodyEmitter.EmitStoresToFields(context, FieldsOf(Symbol.Constructor)));
        if (Symbol.CopyConstructor is { } copyConstructor && _copyConstructor is not null)
            yield return (_copyConstructor, MethodBodyEmitter.EmitStoresToFields(context, FieldsOf(copyConstructor), copied: Symbol));

        if (_defaultStub is not null)
            yield return (_defaultStub, MethodBodyEmitter.EmitConstructorDefaults(context, _bound));
        if (_parameterlessConstructor is not null)
            yield return (_parameterlessConstructor, MethodBodyEmitter.EmitParameterlessConstructor(context, _bound.Symbol, layout.GetCallTarget(_constructor)));

        foreach (var (symbol, method, field) in GetAccessors())
        {
            yield return (method, symbol == symbol.Property.Getter
                ? MethodBodyEmitter.EmitReturnOfField(context, symbol.ReturnType, layout.GetHandle(field))
                : MethodBodyEmitter.EmitStoresToFields(context, [layout.GetHandle(field)]));
        }

        (TypeSymbol Type, FieldDefinitionHandle Field)[] properties = [.. Symbol.Properties.Select(property => (property.Type, context.BackingFields[property.BackingField]))];
        yield return (_equals, MethodBodyEmitter.EmitEquals(context, properties));
        yield return (_objectEquals, MethodBodyEmitter.EmitEqualsWithObject(context, Symbol));
        if (_getHashCode is not null)
            yield return (_getHashCode, MethodBodyEmitter.EmitGetHashCode(context, properties));
        yield return (_equalityOperator, MethodBodyEmitter.EmitEqualityOperator(context, Symbol, isEqual: true));
        yield return (_inequalityOperator, MethodBodyEmitter.EmitEqualityOperator(context, Symbol, isEqual: false));

        FieldDefinitionHandle[] FieldsOf(ConstructorSymbol constructor)
            => [.. constructor.Properties.Select(property => property is null ? default : context.BackingFields[property.BackingField])];
    }

    /// <summary>
    /// Gets the fields and methods that the compiler generates, without the <see cref="Lowering.GeneratedMethods"/>.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<EntityHandle> GetGeneratedMembers(MetadataLayout layout)
        =>
        [
            .. _properties.Select(property => layout.GetHandle(property.Field)),
            .. GetGeneratedConstructionMethods().Concat(GetAccessors().Select(static accessor => accessor.Method)).Concat(_comparisonMethods).Select(method => layout.GetHandle(method)),
        ];

    /// <summary>
    /// Gets what the compiler generates beside the constructor, for its defaults and for copies, in
    /// definition order.
    /// </summary>
    private IEnumerable<EmittedMethod> GetGeneratedConstructionMethods()
    {
        if (_defaultStub is not null)
            yield return _defaultStub;
        if (_parameterlessConstructor is not null)
            yield return _parameterlessConstructor;
        if (_copyConstructor is not null)
            yield return _copyConstructor;
    }

    /// <summary>
    /// Gets the accessors of every property, in definition order, each with the field it uses.
    /// </summary>
    private IEnumerable<(AccessorSymbol Symbol, EmittedMethod Method, EmittedField Field)> GetAccessors()
    {
        foreach (var (symbol, field, definition) in _properties)
        {
            yield return (symbol.Getter, definition.Getter, field);
            if (symbol.Setter is { } setter && definition.Setter is { } method)
                yield return (setter, method, field);
        }
    }

    private static StoredProperty DefineProperty(PropertySymbol property)
    {
        var field = new EmittedField(
            property.BackingField.Name,
            property.Type,
            property.BackingField.IsReadOnly ? FieldAttributes.Private | FieldAttributes.InitOnly : FieldAttributes.Private);
        var definition = new EmittedProperty(
            property.Name, property.Type, DefineAccessor(property.Getter), property.Setter is { } setter ? DefineAccessor(setter) : null);
        return new StoredProperty(property, field, definition);
    }

    private static EmittedMethod DefineConstructor(ImmutableArray<EmittedParameter> parameters, MethodAttributes attributes = ConstructorAttributes)
        => new(MetadataMethod.ConstructorName, attributes, parameters, TypeSymbol.Unit);

    private static EmittedMethod DefineAccessor(AccessorSymbol accessor) => DefineGenerated(accessor, AccessorAttributes);

    private static EmittedMethod DefineGenerated(FunctionSymbol method, MethodAttributes attributes)
        => new(method.Name, attributes, EmittedParameter.Of(method), method.ReturnType);

    /// <summary>
    /// A property with its definitions.
    /// </summary>
    private sealed record StoredProperty(PropertySymbol Symbol, EmittedField Field, EmittedProperty Definition);
}
