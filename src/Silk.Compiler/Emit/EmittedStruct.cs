using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of a struct that the program declares (runtime semantics, appendix A): its
/// primary constructor, with what fills in the defaults of its parameters, for each property a private
/// backing field and its accessors, its methods, and the generated members that compare it.
/// </summary>
internal sealed class EmittedStruct
{
    private const MethodAttributes AccessorAttributes = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName;

    private const MethodAttributes ConstructorAttributes = AccessorAttributes | MethodAttributes.RTSpecialName;
    private const MethodAttributes OverrideAttributes = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual;
    private const MethodAttributes OperatorAttributes = AccessorAttributes | MethodAttributes.Static;

    private readonly BoundConstructor _bound;
    private readonly EmittedMethod _constructor;

    // Computes the defaults that a call of the constructor omits, if it has any.
    private readonly EmittedMethod? _defaultStub;

    // The constructor without parameters that .NET sees when every parameter has a default (rule 10.5.3).
    private readonly EmittedMethod? _parameterlessConstructor;
    private readonly ImmutableArray<StoredProperty> _properties;
    private readonly EmittedMethod _equals;
    private readonly EmittedMethod _objectEquals;
    private readonly EmittedMethod _getHashCode;
    private readonly EmittedMethod _equalityOperator;
    private readonly EmittedMethod _inequalityOperator;

    // The five methods above, in definition order.
    private readonly ImmutableArray<EmittedMethod> _comparisonMethods;

    /// <summary>
    /// Creates the definitions of a struct.
    /// </summary>
    /// <param name="constructor">Its primary constructor.</param>
    /// <param name="methods">
    /// The methods that the program declares and their stubs, whose bodies are emitted with those of
    /// the functions.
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

        _properties = [.. symbol.Properties.Select(DefineProperty)];

        // It implements IEquatable<T>, by its name and signature.
        _equals = DefineGenerated(symbol.EqualsMethod, OverrideAttributes | MethodAttributes.NewSlot | MethodAttributes.Final);
        _objectEquals = DefineGenerated(symbol.ObjectEqualsMethod, OverrideAttributes);
        _getHashCode = DefineGenerated(symbol.GetHashCodeMethod, OverrideAttributes);
        ImmutableArray<EmittedParameter> operands = [new("left", symbol), new("right", symbol)];
        _equalityOperator = new EmittedMethod("op_Equality", OperatorAttributes, operands, TypeSymbol.Bool);
        _inequalityOperator = new EmittedMethod("op_Inequality", OperatorAttributes, operands, TypeSymbol.Bool);
        _comparisonMethods = [_equals, _objectEquals, _getHashCode, _equalityOperator, _inequalityOperator];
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
    /// Gets what a call of the constructor, of each accessor and of each generated method invokes.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetCallTargets(MetadataLayout layout)
        => GetAccessors()
            .Select(accessor => KeyValuePair.Create<FunctionSymbol, CallTarget>(accessor.Symbol, layout.GetCallTarget(accessor.Method)))
            .Append(new(Symbol.Constructor, layout.GetCreationTarget(_constructor)))
            .Append(new(Symbol.EqualsMethod, layout.GetCallTarget(_equals)))
            .Append(new(Symbol.ObjectEqualsMethod, layout.GetCallTarget(_objectEquals)))
            .Append(new(Symbol.GetHashCodeMethod, layout.GetCallTarget(_getHashCode)));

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
        yield return (_constructor, MethodBodyEmitter.EmitStoresToFields(
            context, [.. Symbol.Constructor.Properties.Select(property => property is null ? default : context.BackingFields[property.BackingField])]));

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
        yield return (_getHashCode, MethodBodyEmitter.EmitGetHashCode(context, properties));
        yield return (_equalityOperator, MethodBodyEmitter.EmitEqualityOperator(context, Symbol, isEqual: true));
        yield return (_inequalityOperator, MethodBodyEmitter.EmitEqualityOperator(context, Symbol, isEqual: false));
    }

    /// <summary>
    /// Gets the fields and methods that the compiler generates.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<EntityHandle> GetGeneratedMembers(MetadataLayout layout)
        =>
        [
            .. _properties.Select(property => layout.GetHandle(property.Field)),
            .. GetGeneratedConstructionMethods().Concat(GetAccessors().Select(static accessor => accessor.Method)).Concat(_comparisonMethods).Select(method => layout.GetHandle(method)),
        ];

    /// <summary>
    /// Gets what the compiler generates beside the constructor for its defaults, in definition order.
    /// </summary>
    private IEnumerable<EmittedMethod> GetGeneratedConstructionMethods()
    {
        if (_defaultStub is not null)
            yield return _defaultStub;
        if (_parameterlessConstructor is not null)
            yield return _parameterlessConstructor;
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

    private static EmittedMethod DefineConstructor(ImmutableArray<EmittedParameter> parameters)
        => new(MetadataMethod.ConstructorName, ConstructorAttributes, parameters, TypeSymbol.Unit);

    private static EmittedMethod DefineAccessor(AccessorSymbol accessor) => DefineGenerated(accessor, AccessorAttributes);

    private static EmittedMethod DefineGenerated(FunctionSymbol method, MethodAttributes attributes)
        => new(method.Name, attributes, DefineParameters(method), method.ReturnType);

    private static ImmutableArray<EmittedParameter> DefineParameters(FunctionSymbol function)
        => [.. function.Parameters.Select(static parameter => new EmittedParameter(parameter.Name, parameter.Type))];

    /// <summary>
    /// A property with its definitions.
    /// </summary>
    private sealed record StoredProperty(PropertySymbol Symbol, EmittedField Field, EmittedProperty Definition);
}
